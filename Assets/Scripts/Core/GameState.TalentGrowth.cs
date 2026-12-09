using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable]
    internal sealed class TalentGrowthCatalog
    {
        public int discipleMaxTalents = 5;
        public TalentLearnRule[] commonLearn;
        public TalentRareRule[] rareInsight;
        public TalentUpgradeRule[] upgrades;
        public TalentCleanseRule[] cleanseNegative;
    }

    [Serializable]
    internal sealed class TalentLearnRule
    {
        public string talentId, skillId, minRank, attrKey, activity, hint, quote;
        public int minAttr, minCount;
    }

    [Serializable]
    internal sealed class TalentRareRule
    {
        public string talentId, minCombatRank, quote;
        public int minWit, minLuk, chancePct;
    }

    [Serializable]
    internal sealed class TalentUpgradeRule
    {
        public string fromId, toId, skillId, minRank, attrKey, activity, hint, quote, heroSkillId, heroMinRank;
        public int minAttr, minCount;
    }

    [Serializable]
    internal sealed class TalentCleanseRule
    {
        public string flawId, skillId, minRank, attrKey, activity, hint, quote;
        public int minAttr, minCount, minReputation, minSilver;
    }

    internal sealed class TalentInsightEvent
    {
        public string memberId, memberName, portraitId, gender;
        public string kind; // "learn", "upgrade", "cleanse", "pending_replace"
        public string talentId, fromId, talentName, quote, summary;
    }

    public sealed partial class StoryProgress
    {
        public int heroTalentHighWater;
        public bool heroTalentRulesP;
    }

    public sealed partial class GameState
    {
        private static TalentGrowthCatalog talentGrowth;
        internal static TalentGrowthCatalog TalentGrowth => talentGrowth ??= M2Data.Load<TalentGrowthCatalog>("talent_growth");

        /// <summary>Transient queue of insight moments triggered this turn (shown with standee after month report).</summary>
        internal readonly List<TalentInsightEvent> RecentInsights = new();

        private static readonly int[] HeroTalentSlots = { 2, 3, 4, 5, 6, 7, 9, 10, 12 };
        private const int CreationTalentSlots = 8;
        private const string PendingPrefix = "tg_pending_";
        private const string SnoozePrefix = "tg_snooze_";
        private const int MentorOffer = 2;
        private const int MaxIndependentInsights = 4;
        private static readonly string[] MentorCandidates = { "patient_teacher", "chuandao", "p_teacher" };

        internal int HeroTalentCount => OwnedTalentsOf(HeroId).Count(id => !TalentRules.Innate.Contains(id));

        internal int HeroCombatTier => RankSystem.Index(RankSystem.Martial(Protagonist.lines ?? Array.Empty<SkillLine>()));

        internal int HeroTalentCap
        {
            get
            {
                int tier = HeroCombatTier;
                int cap = Math.Max(CreationTalentSlots, HeroTalentSlots[tier]);
                Story.heroTalentHighWater = Math.Max(Story.heroTalentHighWater,
                    Math.Max(cap, HeroTalentCount));
                return Story.heroTalentHighWater;
            }
        }

        internal string NextHeroTalentCap
        {
            get
            {
                int cap = HeroTalentCap;
                for (int tier = HeroCombatTier + 1; tier < HeroTalentSlots.Length; tier++)
                    if (HeroTalentSlots[tier] > cap)
                        return $"主角武學達 {RankSystem.At(tier)} 階可擴至 {HeroTalentSlots[tier]} 格";
                return "已達格數上限";
            }
        }

        internal string[] PendingHeroTalents => (Story.flags ?? Array.Empty<StoryValue>())
            .Where(f => f?.id != null && f.id.StartsWith(PendingPrefix, StringComparison.Ordinal))
            .Select(f => f.id.Substring(PendingPrefix.Length)).ToArray();

        internal string PendingHeroTalentId => PendingHeroTalents.FirstOrDefault();

        internal string[] UnseenPendingHeroTalents => PendingHeroTalents
            .Where(id => ValueOf(Story.flags, SnoozePrefix + id) == 0).ToArray();

        internal void SnoozePendingTalents(string specificId = null)
        {
            var targets = string.IsNullOrEmpty(specificId) ? PendingHeroTalents : new[] { specificId };
            foreach (string id in targets)
                if (!string.IsNullOrEmpty(id)) SetValue(ref Story.flags, SnoozePrefix + id, 1, false);
        }

        private bool IsMentorOffer(string id) => ValueOf(Story.flags, PendingPrefix + id) == MentorOffer;

        internal bool IsPendingMentorTalent(string id) => IsMentorOffer(id);

        internal void ResolveHeroTalentOffer(string talentId, bool entireMentorOffer = true)
        {
            bool mentor = IsMentorOffer(talentId);
            Story.flags = (Story.flags ?? Array.Empty<StoryValue>()).Where(f =>
                f?.id != PendingPrefix + talentId &&
                f?.id != SnoozePrefix + talentId &&
                (!mentor || !entireMentorOffer || f?.id == null || !f.id.StartsWith(PendingPrefix, StringComparison.Ordinal) || f.value != MentorOffer)).ToArray();
        }

        private bool QueueHeroTalent(string id, bool mentor = false)
        {
            if (!CanOfferHeroTalent(id) || PendingHeroTalents.Contains(id)) return false;
            // Four independent insights plus one mentor choice (up to three alternatives).
            if (!mentor && PendingHeroTalents.Count(t => !IsMentorOffer(t)) >= MaxIndependentInsights) return false;
            SetValue(ref Story.flags, PendingPrefix + id, mentor ? MentorOffer : 1, false);
            SetValue(ref Story.flags, SnoozePrefix + id, 0, false);
            return true;
        }

        internal bool HeroTalentUnlocked(CreationOption option)
        {
            if (option == null || option.legendClass == "creationOnly" || TalentRules.Innate.Contains(option.id))
                return false;
            if (!string.IsNullOrEmpty(option.unlockSource) && ValueOf(Story.flags, $"tg_source_{option.unlockSource}") == 0 &&
                (option.unlockSource != "mentor" || Protagonist.breakthroughs?.Contains("mentor_master_return") != true))
                return false;
            return string.IsNullOrEmpty(option.unlockRank) ||
                MemberSkillRank(HeroId, string.IsNullOrEmpty(option.unlockSkill) ? "any_combat" : option.unlockSkill)
                    >= RankSystem.Index(option.unlockRank);
        }

        internal string UpgradePredecessorOf(string targetId)
        {
            if (string.IsNullOrEmpty(targetId) || HasTalent(HeroId, targetId)) return null;
            return (TalentGrowth?.upgrades ?? Array.Empty<TalentUpgradeRule>())
                .FirstOrDefault(rule => rule.toId == targetId && HasOwnedTalent(HeroId, rule.fromId))?.fromId;
        }

        private bool CanOfferHeroTalent(string id)
        {
            if (HasTalent(HeroId, id)) return false;
            string pred = UpgradePredecessorOf(id);
            if (pred != null && CanSlotHeroTalent(id, pred)) return true;
            return (HeroTalentCount < HeroTalentCap && CanSlotHeroTalent(id, null)) ||
                OwnedTalentsOf(HeroId).Any(old => CanSlotHeroTalent(id, old));
        }

        internal static bool StrictlyWorse(CreationOption candidate, CreationOption previous)
        {
            if (candidate == null || previous == null || previous.cost < 0) return false;
            var newValues = ComparableTalentEffects(candidate);
            var oldValues = ComparableTalentEffects(previous);
            var keys = newValues.Keys.Union(oldValues.Keys).ToArray();
            return keys.All(key => newValues.GetValueOrDefault(key) <= oldValues.GetValueOrDefault(key))
                && keys.Any(key => newValues.GetValueOrDefault(key) < oldValues.GetValueOrDefault(key));
        }

        private static Dictionary<(string key, string line), float> ComparableTalentEffects(CreationOption t) =>
            (t.effects ?? Array.Empty<GameEffect>()).Where(IsLastingTalentEffect)
                .Concat(t.modifiers ?? Array.Empty<GameEffect>())
                .GroupBy(e => (e.key, e.@ref ?? ""))
                .ToDictionary(g => g.Key, g => g.Sum(e => e.key.EndsWith("CostPct", StringComparison.Ordinal) ? -e.value : e.value));

        private bool CanSlotHeroTalent(string id, string oldId)
        {
            var option = TalentRules.Option(id);
            if (option == null || option.legendClass == "creationOnly" || HasTalent(HeroId, id)) return false;
            if (oldId != null && (!CanForgetHeroTalent(oldId) || StrictlyWorse(option, TalentRules.Option(oldId))))
                return false;
            return TalentRules.Compatible(id, TalentsOf(HeroId).Where(other => other != oldId), oneLegend: false);
        }

        internal bool CanAcceptHeroTalent(string id, string oldId = null)
        {
            if (!PendingHeroTalents.Contains(id)) return false;
            if (oldId == null && UpgradePredecessorOf(id) is string pred)
                return CanSlotHeroTalent(id, pred);
            return (oldId != null || HeroTalentCount < HeroTalentCap) && CanSlotHeroTalent(id, oldId);
        }

        internal bool AcceptHeroTalent(string id, string oldId = null)
        {
            if (!CanAcceptHeroTalent(id, oldId)) return false;
            if (oldId == null && UpgradePredecessorOf(id) is string pred)
            {
                if (!HeroReplaceTalent(pred, id)) return false;
            }
            else if (oldId == null)
            {
                Protagonist.talents = OwnedTalentsOf(HeroId).Append(id).ToArray();
                GainHeroTalentEffects(id);
            }
            else if (!HeroReplaceTalent(oldId, id)) return false;
            ResolveHeroTalentOffer(id);
            return true;
        }

        internal bool CanForgetHeroTalent(string id)
        {
            if (!HasOwnedTalent(HeroId, id) || TalentRules.Innate.Contains(id)) return false;
            var flaw = TalentGrowth?.cleanseNegative?.FirstOrDefault(rule => rule.flawId == id);
            return flaw == null || MeetsCleanseRule(flaw);
        }

        internal bool HeroForgetTalent(string id) => CanForgetHeroTalent(id) && HeroCleanseTalent(id);

        internal static string ActivityBucket(string action) => action switch
        {
            "commerce" or "teahouse_trade" or "recruit" or "host" => "commerce",
            "build" or "build_plot" or "construction" or "gather_materials" => "construction",
            "forge_gear" or "forging" => "forging",
            "farming" or "feast" => "farming",
            "teaching" or "council" or "decree" or "spar" => "teaching",
            "diplomacy" or "patronage" or "poach" => "diplomacy",
            "medicine" or "alchemy" => "medicine",
            "explore" or "secret_realm" or "march" or "gather_rumors" => "travel",
            "train" or "study" or "battle" or "combat" or "raid" => "combat",
            // v1129 T: 問敘、安頓 and other chores are no 歷練 (they used to count as 實戰).
            _ => null
        };

        internal void RecordTalentActivity(string memberId, string action)
        {
            if (string.IsNullOrEmpty(memberId) || string.IsNullOrEmpty(action)) return;
            string bucket = ActivityBucket(action);
            if (bucket == null) return;
            string key = $"tg_{memberId}_{bucket}";
            SetValue(ref Story.flags, key, 1, true);
        }

        /// <summary>v1129 T: one 歷練 for each member of a party (the generic commits pass no action).</summary>
        internal void RecordTalentActivity(IEnumerable<string> memberIds, string action)
        {
            foreach (string id in (memberIds ?? Array.Empty<string>()).Distinct()) RecordTalentActivity(id, action);
        }

        internal int TalentActivityCount(string memberId, string bucket)
        {
            if (string.IsNullOrEmpty(memberId) || string.IsNullOrEmpty(bucket)) return 0;
            return ValueOf(Story.flags, $"tg_{memberId}_{bucket}");
        }

        private int MemberSkillRank(string memberId, string skillId)
        {
            var lines = MemberLines(memberId) ?? Array.Empty<SkillLine>();
            if (skillId == "any_combat")
                return lines.Where(l => l != null && RankSystem.IsCombat(l.id)).Select(l => RankSystem.Index(l.rank)).DefaultIfEmpty(-1).Max();
            var line = Array.Find(lines, l => l != null && l.id == skillId);
            return line == null ? -1 : RankSystem.Index(line.rank);
        }

        internal bool MeetsLearnRule(string memberId, TalentLearnRule rule)
        {
            if (rule == null || string.IsNullOrEmpty(rule.talentId)) return false;
            if (HasTalent(memberId, rule.talentId)) return false;
            // v1129 T: exclusive groups hold for learned talents too (相鐵 holders grow into 爐火純青 by upgrading).
            if (memberId == HeroId ? !CanOfferHeroTalent(rule.talentId)
                : !TalentRules.Compatible(rule.talentId, TalentsOf(memberId), hero: false)) return false;
            if (!string.IsNullOrEmpty(rule.skillId) && !string.IsNullOrEmpty(rule.minRank))
                if (MemberSkillRank(memberId, rule.skillId) < RankSystem.Index(rule.minRank)) return false;
            if (!string.IsNullOrEmpty(rule.attrKey) && rule.minAttr > 0)
                if (AssignmentSystem.Attribute(this, memberId, rule.attrKey) < rule.minAttr) return false;
            if (!string.IsNullOrEmpty(rule.activity) && rule.minCount > 0)
                if (TalentActivityCount(memberId, rule.activity) < rule.minCount) return false;
            return true;
        }

        internal bool MeetsUpgradeRule(string memberId, TalentUpgradeRule rule)
        {
            if (rule == null || string.IsNullOrEmpty(rule.fromId) || string.IsNullOrEmpty(rule.toId)) return false;
            if (!HasOwnedTalent(memberId, rule.fromId) || HasTalent(memberId, rule.toId)) return false;
            if (memberId == HeroId && !CanSlotHeroTalent(rule.toId, rule.fromId)) return false;
            if (memberId != HeroId && TalentRules.Option(rule.toId)?.legendClass == "laterOnly") return false;
            string skill = memberId == HeroId ? rule.heroSkillId ?? rule.skillId : rule.skillId;
            string rank = memberId == HeroId ? rule.heroMinRank ?? rule.minRank : rule.minRank;
            if (!string.IsNullOrEmpty(skill) && !string.IsNullOrEmpty(rank) &&
                MemberSkillRank(memberId, skill) < RankSystem.Index(rank)) return false;
            if (memberId == HeroId) return true;
            if (!string.IsNullOrEmpty(rule.attrKey) && rule.minAttr > 0)
                if (AssignmentSystem.Attribute(this, memberId, rule.attrKey) < rule.minAttr) return false;
            if (!string.IsNullOrEmpty(rule.activity) && rule.minCount > 0)
                if (TalentActivityCount(memberId, rule.activity) < rule.minCount) return false;
            return true;
        }

        internal bool MeetsCleanseRule(TalentCleanseRule rule)
        {
            if (rule == null || !HasOwnedTalent(HeroId, rule.flawId)) return false;
            if (rule.flawId == "choujia")
                return Reputation >= rule.minReputation || RelationShift("taihang") >= 0;
            if (rule.flawId == "jiatu")
                return Silver >= rule.minSilver;
            if (!string.IsNullOrEmpty(rule.skillId) && !string.IsNullOrEmpty(rule.minRank))
                if (MemberSkillRank(HeroId, rule.skillId) < RankSystem.Index(rule.minRank)) return false;
            if (!string.IsNullOrEmpty(rule.attrKey) && rule.minAttr > 0)
                if (AssignmentSystem.Attribute(this, HeroId, rule.attrKey) < rule.minAttr) return false;
            if (!string.IsNullOrEmpty(rule.activity) && rule.minCount > 0)
                if (TalentActivityCount(HeroId, rule.activity) < rule.minCount) return false;
            return true;
        }

        internal bool HasTalent(string memberId, string talentId) =>
            TalentsOf(memberId).Contains(talentId);

        internal bool HasOwnedTalent(string memberId, string talentId)
        {
            if (memberId == HeroId) return (Protagonist.talents ?? Array.Empty<string>()).Contains(talentId);
            return (Disciples.Find(d => d.id == memberId)?.talents ?? Array.Empty<string>()).Contains(talentId);
        }

        internal string[] OwnedTalentsOf(string memberId)
        {
            if (memberId == HeroId) return Protagonist.talents ?? Array.Empty<string>();
            return Disciples.Find(d => d.id == memberId)?.talents ?? Array.Empty<string>();
        }

        private void SetOwnedTalents(string memberId, string[] ids)
        {
            if (memberId == HeroId) Protagonist.talents = ids;
            else
            {
                var d = Disciples.Find(m => m.id == memberId);
                if (d != null) d.talents = ids;
            }
        }

        internal bool HeroUpgradeTalent(string fromId, string toId)
        {
            var rule = TalentGrowth?.upgrades?.FirstOrDefault(u => u.fromId == fromId && u.toId == toId);
            if (!MeetsUpgradeRule(HeroId, rule) || !HeroReplaceTalent(fromId, toId)) return false;
            if (PendingHeroTalents.Contains(toId)) ResolveHeroTalentOffer(toId);
            return true;
        }

        internal bool HeroReplaceTalent(string oldId, string newId)
        {
            if (oldId == null || !CanSlotHeroTalent(newId, oldId)) return false;
            var cur = OwnedTalentsOf(HeroId).ToList();
            cur[cur.IndexOf(oldId)] = newId;
            int previousAp = ActionPoints;
            int previousMax = ApMax;
            Protagonist.talents = cur.ToArray();
            DropHeroTalentEffects(oldId);
            GainHeroTalentEffects(newId);
            ActionPoints = Math.Min(ApMax, previousAp + Math.Max(0, ApMax - previousMax));
            return true;
        }

        internal bool HeroCleanseTalent(string flawId)
        {
            var cur = (Protagonist.talents ?? Array.Empty<string>()).ToList();
            if (!cur.Remove(flawId)) return false;
            Protagonist.talents = cur.ToArray();
            DropHeroTalentEffects(flawId);
            return true;
        }

        // v1129 T: talents with "effects" (the creation list: 屬性、修習速度、行動力、上限…) change the protagonist once,
        // through ApplyEffects, when picked. Swapping ids alone left those changes behind: 進階 (劍心初萌→劍癡) never
        // granted the new talent's effects, and 洗除／散功易悟 never removed the old talent's penalty or bonus.
        // Lasting modifiers are now applied / reverted; one-off grants (銀兩、糧食、聲望、關係、階位) are kept as they were.
        // Cap changes are tracked on the actual line that received them. Older saves have no attribution.
        private static readonly HashSet<string> LastingTalentKeys = new()
        {
            "str", "agi", "con", "qi", "wit", "cha", "luk", "studyPct", "apMax", "trainBonusPct", "insightChance",
            "recruitPoolSize", "recruitCostPct", "buildCostPct", "loyaltyAll", "noGraveInjury"
        };

        internal static bool IsLastingTalentEffect(GameEffect effect) =>
            effect != null && (LastingTalentKeys.Contains(effect.key) || effect.key == "cap");

        internal void ApplyCreationTalent(string id)
        {
            Story.heroTalentRulesP = true;
            ApplyHeroTalent(id, creation: true);
        }

        private void MigrateHeroTalentEffects()
        {
            if (Story.heroTalentRulesP) return;
            Story.heroTalentRulesP = true;
            if (HasOwnedTalent(HeroId, "lixian"))
            {
                Story.recruitPoolSize -= 1;
                Story.recruitCostPct -= 5;
            }
            var formerStudy = new Dictionary<string, (string line, int bonus)>
            {
                ["jianchi"] = ("sword", 15), ["daohun"] = ("blade", 15), ["tiezhang"] = ("fist", 15),
                ["bawang"] = ("polearm", 15), ["feizhen"] = ("hidden", 15), ["lingxu"] = ("qinggong", 15),
                ["lingtai"] = ("neigong", 20)
            };
            foreach (string id in OwnedTalentsOf(HeroId))
                if (id != null && formerStudy.TryGetValue(id, out var former))
                    SetValue(ref Protagonist.study, former.line, 30 - former.bonus, true, clamp: false);
        }

        internal void GainHeroTalentEffects(string id) => ApplyHeroTalent(id, creation: false);

        private void ApplyHeroTalent(string id, bool creation)
        {
            foreach (var effect in TalentRules.Option(id)?.effects ?? Array.Empty<GameEffect>())
            {
                if (effect == null) continue;
                if (effect.key != "cap")
                {
                    ApplyEffects(new[] { effect });
                    continue;
                }
                var line = effect.@ref == "martial" ? RankSystem.Major(Protagonist.lines, Protagonist.major)
                    : Array.Find(Protagonist.lines ?? Array.Empty<SkillLine>(), entry => entry?.id == effect.@ref);
                if (line == null) continue;
                int ceiling = RankSystem.Index(creation ? RankSystem.CreationMaxCap : RankSystem.NormalMaxCap);
                int before = RankSystem.Index(line.cap);
                int amount = Mathf.RoundToInt(effect.value);
                int granted = Mathf.Clamp(ceiling - before, 0, amount);
                if (granted > 0)
                    SetValue(ref Story.flags, $"tg_cap_{id}:{line.id}", granted, true);
                if (creation || granted > 0)
                    RankSystem.Raise(line, 0, creation ? amount : granted);
            }
        }

        private void RemoveTalentCap(string id)
        {
            string prefix = $"tg_cap_{id}:";
            foreach (var line in Protagonist.lines ?? Array.Empty<SkillLine>())
            {
                int amount = ValueOf(Story.flags, prefix + line.id);
                // Never remove an earned rank or the sect's SSS inheritance unlock.
                if (amount > 0 && line.cap != RankSystem.Top)
                    line.cap = RankSystem.At(Math.Max(RankSystem.Index(line.rank), RankSystem.Index(line.cap) - amount));
            }
            Story.flags = (Story.flags ?? Array.Empty<StoryValue>())
                .Where(f => f?.id == null || !f.id.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        }

        internal void DropHeroTalentEffects(string talentId)
        {
            RemoveTalentCap(talentId);
            foreach (var effect in TalentRules.Option(talentId)?.effects ?? Array.Empty<GameEffect>())
            {
                if (effect == null || !LastingTalentKeys.Contains(effect.key)) continue;
                switch (effect.key)
                {
                    // New recruits stop getting the bonus; disciples already in the sect keep their loyalty.
                    case "loyaltyAll": Story.loyaltyBonus -= Mathf.RoundToInt(effect.value); break;
                    case "noGraveInjury":
                        Protagonist.noGraveInjury = TalentsOf(HeroId).Where(id => id != talentId).Any(id =>
                            (TalentRules.Option(id)?.effects ?? Array.Empty<GameEffect>()).Any(e => e?.key == "noGraveInjury" && e.value > 0));
                        break;
                    default:
                        ApplyEffects(new[] { new GameEffect { key = effect.key, @ref = effect.@ref, value = -effect.value } });
                        break;
                }
            }
        }

        /// <summary>Checks flaw cleansing, hero insight offers, and automatic disciple growth each 旬.</summary>
        internal void EvaluateTalentGrowth(MonthlyReport report)
        {
            var cfg = TalentGrowth;
            if (cfg == null) return;
            RecentInsights.Clear();
            _ = HeroTalentCap;

            // Existing automatic flaw cleansing remains tied to the authored conditions.
            foreach (var flaw in cfg.cleanseNegative ?? Array.Empty<TalentCleanseRule>())
            {
                if (!MeetsCleanseRule(flaw)) continue;
                string flawName = TalentTips.Name(flaw.flawId);
                if (HeroCleanseTalent(flaw.flawId))
                {
                    string line = $"◆ 歷練有成！{Protagonist.name}克服【{flawName}】，此缺陷已徹底洗除。";
                    report?.Lines.Add(line);
                    RecentInsights.Add(MakeInsight(HeroId, "cleanse", flaw.flawId, null, flawName, flaw.quote, line));
                    break;
                }
            }

            float MonthlyChance(string id)
            {
                int wit = AssignmentSystem.Attribute(this, id, "wit");
                int luk = AssignmentSystem.Attribute(this, id, "luk");
                return Mathf.Clamp(0.24f + (wit - 10) * 0.015f + (luk - 10) * 0.008f, 0.14f, 0.55f);
            }

            if (PendingHeroTalents.Count(t => !IsMentorOffer(t)) < MaxIndependentInsights &&
                UnityEngine.Random.value < XunChance(MonthlyChance(HeroId)))
            {
                var candidate = DrawHeroInsight(cfg);
                if (QueueHeroTalent(candidate.id))
                {
                    string name = TalentTips.Name(candidate.id);
                    string text = $"◆ 歷練頓悟！【{name}】新悟待定，可至【天賦修行】抉擇。";
                    report?.Lines.Add(text);
                    RecentInsights.Add(MakeInsight(HeroId, "pending_replace", candidate.id, null, name, candidate.quote, text));
                }
            }

            // Disciples still learn or upgrade automatically, up to their existing five owned slots.
            foreach (var disciple in Disciples)
            {
                string id = disciple.id;
                float monthly = MonthlyChance(id);
                var owned = OwnedTalentsOf(id).ToList();
                var upgrade = (cfg.upgrades ?? Array.Empty<TalentUpgradeRule>()).FirstOrDefault(u => MeetsUpgradeRule(id, u));
                if (upgrade != null && UnityEngine.Random.value < XunChance(monthly + 0.10f))
                {
                    owned[owned.IndexOf(upgrade.fromId)] = upgrade.toId;
                    SetOwnedTalents(id, owned.ToArray());
                    string name = TalentTips.Name(upgrade.toId);
                    string text = $"◆ 天賦進階！{SparName(id)}將【{TalentTips.Name(upgrade.fromId)}】進階為【{name}】！";
                    report?.Lines.Add(text);
                    RecentInsights.Add(MakeInsight(id, "upgrade", upgrade.toId, upgrade.fromId, name, upgrade.quote, text));
                    continue;
                }

                var eligible = (cfg.commonLearn ?? Array.Empty<TalentLearnRule>()).Where(r => MeetsLearnRule(id, r)).ToArray();
                if (eligible.Length == 0 || UnityEngine.Random.value >= XunChance(monthly)) continue;
                var picked = eligible[UnityEngine.Random.Range(0, eligible.Length)];
                if (owned.Count >= cfg.discipleMaxTalents) continue;
                owned.Add(picked.talentId);
                SetOwnedTalents(id, owned.ToArray());
                string learned = TalentTips.Name(picked.talentId);
                string summary = $"◆ 歷練頓悟！{SparName(id)}於本旬領悟通用天賦【{learned}】！";
                report?.Lines.Add(summary);
                RecentInsights.Add(MakeInsight(id, "learn", picked.talentId, null, learned, picked.quote, summary));
            }
        }

        private (string id, string quote, int chance) DrawHeroInsight(TalentGrowthCatalog cfg, int rewardTier = 1)
        {
            var pending = PendingHeroTalents;
            if (pending.Count(t => !IsMentorOffer(t)) >= MaxIndependentInsights) return default;
            int combat = HeroCombatTier;
            int wit = AssignmentSystem.Attribute(this, HeroId, "wit");
            int luk = AssignmentSystem.Attribute(this, HeroId, "luk");
            int tier = Mathf.Clamp(rewardTier, 1, 3);
            int rareUnlockRank = tier >= 2 ? RankSystem.Index("C") : RankSystem.Index("B");
            int legendUnlockRank = tier >= 3 ? RankSystem.Index("A") : RankSystem.Index("S");

            var common = (cfg.commonLearn ?? Array.Empty<TalentLearnRule>())
                .Where(rule => MeetsLearnRule(HeroId, rule))
                .Select(rule => (id: rule.talentId, quote: rule.quote, chance: 18));
            var rare = (cfg.rareInsight ?? Array.Empty<TalentRareRule>())
                .Where(rule =>
                {
                    var opt = TalentRules.Option(rule.talentId);
                    if (opt == null || opt.legendClass == "creationOnly" || !CanOfferHeroTalent(rule.talentId)) return false;
                    if (!string.IsNullOrEmpty(opt.unlockSource) && ValueOf(Story.flags, $"tg_source_{opt.unlockSource}") == 0 &&
                        (opt.unlockSource != "mentor" || Protagonist.breakthroughs?.Contains("mentor_master_return") != true))
                        return false;
                    int reqRank = Math.Max(RankSystem.Index(rule.minCombatRank),
                        opt.rarity == "legendary" ? legendUnlockRank : rareUnlockRank);
                    if (tier >= 3 && opt.rarity == "legendary") reqRank = Math.Min(reqRank, RankSystem.Index("A+"));
                    int minWit = Math.Max(8, rule.minWit - (tier - 1));
                    int minLuk = Math.Max(8, rule.minLuk - (tier - 1));
                    return wit >= minWit && luk >= minLuk && combat >= reqRank;
                })
                .Select(rule => (id: rule.talentId, quote: rule.quote, chance: rule.chancePct));

            int Weight(string id)
            {
                var opt = TalentRules.Option(id);
                int baseW = opt?.rarity switch
                {
                    "legendary" => tier == 3 ? 55 : tier == 2 ? 17 : (combat >= RankSystem.Index("S") ? 4 : 0),
                    "rare" => tier == 3 ? 45 : tier == 2 ? 68 : 32,
                    _ => tier == 3 ? 0 : tier == 2 ? 15 : 65
                };
                if (baseW > 0 && UpgradePredecessorOf(id) != null) baseW += 12;
                return baseW;
            }
            var candidates = common.Concat(rare).GroupBy(c => c.id).Select(g => g.First())
                .Where(c => !pending.Contains(c.id))
                .Select(c => (candidate: c, weight: Weight(c.id))).Where(c => c.weight > 0).ToArray();
            if (candidates.Length == 0 && tier >= 3)
            {
                // Fallback to tier 2 pool if hero hasn't reached rank for any legendary yet.
                return DrawHeroInsight(cfg, 2);
            }
            if (candidates.Length == 0) return default;
            int roll = UnityEngine.Random.Range(0, candidates.Sum(c => c.weight));
            foreach (var (candidate, weight) in candidates)
            {
                if (roll < weight) return candidate;
                roll -= weight;
            }
            return default;
        }

        internal string TryRareInsight(string memberId, string source, string sourceId = null, int rewardTier = 1)
        {
            if (TalentGrowth == null) return "";
            int tier = Mathf.Clamp(rewardTier, 1, 3);
            if (memberId != HeroId)
            {
                var pupil = Disciples.Find(d => d.id == memberId);
                if (pupil == null) return "";
                int dLuk = AssignmentSystem.Attribute(this, memberId, "luk");
                int dChance = Mathf.Clamp((tier == 3 ? 65 : tier == 2 ? 45 : 25) + Mathf.RoundToInt((dLuk - 10) * 1.5f), 15, 90);
                if (UnityEngine.Random.Range(0, 100) >= dChance) return "";
                var owned = OwnedTalentsOf(memberId).ToList();
                var upg = (TalentGrowth.upgrades ?? Array.Empty<TalentUpgradeRule>()).FirstOrDefault(u => MeetsUpgradeRule(memberId, u));
                if (upg != null)
                {
                    owned[owned.IndexOf(upg.fromId)] = upg.toId;
                    SetOwnedTalents(memberId, owned.ToArray());
                    return $"【同門進階】{pupil.name}於{source}將【{TalentTips.Name(upg.fromId)}】進階為【{TalentTips.Name(upg.toId)}】！";
                }
                if (owned.Count >= TalentGrowth.discipleMaxTalents) return "";
                var pool = (TalentGrowth.commonLearn ?? Array.Empty<TalentLearnRule>())
                    .Where(r => MeetsLearnRule(memberId, r))
                    .Select(r => r.talentId)
                    .Concat(tier >= 2 ? (TalentGrowth.rareInsight ?? Array.Empty<TalentRareRule>())
                        .Select(r => r.talentId)
                        .Where(tid => TalentRules.Option(tid)?.rarity == "rare" &&
                            TalentRules.Option(tid)?.legendClass != "creationOnly" &&
                            !HasTalent(memberId, tid) &&
                            TalentRules.Compatible(tid, TalentsOf(memberId), oneLegend: false, hero: false)) : Array.Empty<string>())
                    .Distinct().ToArray();
                if (pool.Length == 0) return "";
                string gained = pool[UnityEngine.Random.Range(0, pool.Length)];
                owned.Add(gained);
                SetOwnedTalents(memberId, owned.ToArray());
                return $"【同門頓悟】{pupil.name}於{source}領悟天賦【{TalentTips.Name(gained)}】！";
            }

            if (sourceId != null)
                SetValue(ref Story.flags, $"tg_source_{sourceId}", 1, false);

            if (sourceId == "mentor")
            {
                // The return is a unique story event. Its fixed choices share one offer.
                bool offered = false;
                foreach (string id in MentorCandidates)
                    offered |= QueueHeroTalent(id, mentor: true);
                return offered ? "【師門指點】可至【天賦修行】擇一領悟。" : "";
            }

            int luk = AssignmentSystem.Attribute(this, HeroId, "luk");
            int triggerPct = Mathf.Clamp((tier == 3 ? 85 : tier == 2 ? 60 : 35) + Mathf.RoundToInt((luk - 10) * 1.5f), 20, 95);
            var pick = DrawHeroInsight(TalentGrowth, tier);
            if (pick.id == null || UnityEngine.Random.Range(0, 100) >= triggerPct || !QueueHeroTalent(pick.id))
                return "";
            var opt = TalentRules.Option(pick.id);
            string rarityTag = opt?.rarity == "legendary" ? "傳奇" : opt?.rarity == "rare" ? "稀有" : "通用";
            string tierPrefix = tier == 3 ? "高階奇遇頓悟" : tier == 2 ? "奇遇頓悟" : "歷練頓悟";
            string pred = UpgradePredecessorOf(pick.id);
            string note = pred != null ? $"（可原地進階【{TalentTips.Name(pred)}】）"
                : HeroTalentCount >= HeroTalentCap ? "（天賦格已滿，須至天賦修行取捨）" : "";
            return $"【{tierPrefix}】於{source}領悟{rarityTag}天賦【{TalentTips.Name(pick.id)}】{note}，可至【天賦修行】抉擇！";
        }

        internal string ProgressText(string memberId, string skillId, string minRank, string attrKey, int minAttr, string activity, int minCount)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(skillId) && !string.IsNullOrEmpty(minRank))
            {
                int cur = MemberSkillRank(memberId, skillId);
                string curStr = cur >= 0 ? RankSystem.At(cur) : "未習";
                string sName = skillId == "any_combat" ? "任一武學" : EffectText.LineName(skillId);
                parts.Add($"{sName} {curStr}/{minRank}");
            }
            if (!string.IsNullOrEmpty(attrKey) && minAttr > 0)
            {
                int cur = AssignmentSystem.Attribute(this, memberId, attrKey);
                string aName = attrKey switch
                {
                    "str" => "武力", "agi" => "身法", "con" => "根骨",
                    "qi" => "內息", "wit" => "悟性", "cha" => "魅力", "luk" => "福緣", _ => attrKey
                };
                parts.Add($"{aName} {cur}/{minAttr}");
            }
            if (!string.IsNullOrEmpty(activity) && minCount > 0)
            {
                int cur = TalentActivityCount(memberId, activity);
                parts.Add($"歷練 {cur}/{minCount}");
            }
            return string.Join("・", parts);
        }

        private TalentInsightEvent MakeInsight(string id, string kind, string talentId, string fromId, string talentName, string quote, string summary)
        {
            if (id == HeroId)
                return new TalentInsightEvent
                {
                    memberId = HeroId, memberName = Protagonist.name,
                    portraitId = PortraitService.IdOrDefault(Protagonist.portrait, Protagonist.lookId),
                    gender = Protagonist.gender, kind = kind, talentId = talentId, fromId = fromId,
                    talentName = talentName, quote = quote, summary = summary
                };
            var d = Disciples.Find(m => m.id == id);
            return new TalentInsightEvent
            {
                memberId = id, memberName = d?.name ?? id,
                portraitId = d?.portrait ?? id, gender = d?.gender ?? "男",
                kind = kind, talentId = talentId, fromId = fromId,
                talentName = talentName, quote = quote, summary = summary
            };
        }
    }
}
