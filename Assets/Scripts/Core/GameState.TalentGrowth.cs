using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable]
    internal sealed class TalentGrowthCatalog
    {
        public int heroMaxTalents = 8;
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
        public string fromId, toId, skillId, minRank, attrKey, activity, hint, quote;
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

    public sealed partial class GameState
    {
        private static TalentGrowthCatalog talentGrowth;
        internal static TalentGrowthCatalog TalentGrowth => talentGrowth ??= M2Data.Load<TalentGrowthCatalog>("talent_growth");

        /// <summary>Transient queue of insight moments triggered this turn (shown with standee after month report).</summary>
        internal readonly List<TalentInsightEvent> RecentInsights = new();

        /// <summary>When hero is at 8/8 talents and enlightens a new one, keep it pending so player can replace an old one.</summary>
        internal string PendingHeroTalentId
        {
            get => Story?.flags?.FirstOrDefault(f => f.id != null && f.id.StartsWith("tg_pending_", StringComparison.Ordinal))?.id.Substring("tg_pending_".Length);
        }

        internal void SetPendingHeroTalent(string talentId)
        {
            Story.flags = (Story.flags ?? Array.Empty<StoryValue>())
                .Where(f => f == null || string.IsNullOrEmpty(f.id) || !f.id.StartsWith("tg_pending_", StringComparison.Ordinal))
                .ToArray();
            if (!string.IsNullOrEmpty(talentId))
                SetValue(ref Story.flags, "tg_pending_" + talentId, 1, false);
        }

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
            if (!TalentRules.Compatible(rule.talentId, TalentsOf(memberId))) return false;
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
            if (!string.IsNullOrEmpty(rule.skillId) && !string.IsNullOrEmpty(rule.minRank))
                if (MemberSkillRank(memberId, rule.skillId) < RankSystem.Index(rule.minRank)) return false;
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
            var cur = (Protagonist.talents ?? Array.Empty<string>()).ToList();
            int idx = cur.IndexOf(fromId);
            if (idx < 0 || cur.Contains(toId)) return false;
            cur[idx] = toId;
            Protagonist.talents = cur.ToArray();
            GainHeroTalentEffects(toId);
            return true;
        }

        internal bool HeroReplaceTalent(string oldId, string newId)
        {
            if (string.IsNullOrEmpty(oldId) || string.IsNullOrEmpty(newId)) return false;
            var cur = (Protagonist.talents ?? Array.Empty<string>()).ToList();
            int idx = cur.IndexOf(oldId);
            if (idx < 0 || cur.Contains(newId)) return false;
            if (!TalentRules.Compatible(newId, TalentsOf(HeroId).Where(id => id != oldId))) return false;
            cur[idx] = newId;
            Protagonist.talents = cur.ToArray();
            DropHeroTalentEffects(oldId);
            GainHeroTalentEffects(newId);
            if (PendingHeroTalentId == newId) SetPendingHeroTalent(null);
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
        // An upgrade keeps what the old talent already gave (the new one builds on it).
        private static readonly HashSet<string> LastingTalentKeys = new()
        {
            "str", "agi", "con", "qi", "wit", "cha", "luk", "studyPct", "apMax", "trainBonusPct", "insightChance",
            "recruitPoolSize", "recruitCostPct", "buildCostPct", "loyaltyAll", "noGraveInjury"
        };

        internal void GainHeroTalentEffects(string talentId)
        {
            foreach (var effect in TalentRules.Option(talentId)?.effects ?? Array.Empty<GameEffect>())
            {
                if (effect == null) continue;
                if (effect.key == "cap")
                {
                    // After creation a cap bonus still stops at the normal ceiling (SS; only 門派傳承 opens SSS).
                    var line = effect.@ref == "martial" ? RankSystem.Major(Protagonist.lines, Protagonist.major)
                        : Array.Find(Protagonist.lines ?? Array.Empty<SkillLine>(), entry => entry?.id == effect.@ref);
                    int room = RankSystem.Index(RankSystem.NormalMaxCap) - RankSystem.Index(line?.cap);
                    if (line != null && room > 0) RankSystem.Raise(line, 0, Mathf.Min(room, Mathf.RoundToInt(effect.value)));
                    continue;
                }
                ApplyEffects(new[] { effect });
            }
        }

        internal void DropHeroTalentEffects(string talentId)
        {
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

        /// <summary>Called each 旬 during EndMonth(): checks flaw cleansing, in-place upgrades, and organic common talent insights.</summary>
        internal void EvaluateTalentGrowth(MonthlyReport report)
        {
            var cfg = TalentGrowth;
            if (cfg == null) return;
            RecentInsights.Clear();

            // 1. Protagonist negative flaw cleansing (automatic once overcome!)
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

            // 2. Check hero & disciples (max 1 upgrade or common learn per person per 旬)
            var members = new List<string> { HeroId };
            members.AddRange(Disciples.Select(d => d.id));

            foreach (string id in members)
            {
                bool isHero = id == HeroId;
                int wit = AssignmentSystem.Attribute(this, id, "wit");
                int luk = AssignmentSystem.Attribute(this, id, "luk");
                // Monthly-design chance; v1129 X: rolled every 旬, so convert to the per-旬 chance with the same monthly odds.
                float monthly = Mathf.Clamp(0.24f + (wit - 10) * 0.015f + (luk - 10) * 0.008f, 0.14f, 0.55f);
                float chance = XunChance(monthly);

                // 2a. Try in-place upgrade first (higher priority, does not take a new slot)
                var readyUpgrade = (cfg.upgrades ?? Array.Empty<TalentUpgradeRule>()).FirstOrDefault(u => MeetsUpgradeRule(id, u));
                if (readyUpgrade != null && UnityEngine.Random.value < XunChance(monthly + 0.10f))
                {
                    var owned = OwnedTalentsOf(id).ToList();
                    int idx = owned.IndexOf(readyUpgrade.fromId);
                    if (idx >= 0)
                    {
                        owned[idx] = readyUpgrade.toId;
                        SetOwnedTalents(id, owned.ToArray());
                        if (isHero) GainHeroTalentEffects(readyUpgrade.toId);
                        string fromName = TalentTips.Name(readyUpgrade.fromId);
                        string toName = TalentTips.Name(readyUpgrade.toId);
                        string line = $"◆ 天賦進階！{SparName(id)}將【{fromName}】修至化境，進階為【{toName}】！";
                        report?.Lines.Add(line);
                        RecentInsights.Add(MakeInsight(id, "upgrade", readyUpgrade.toId, readyUpgrade.fromId, toName, readyUpgrade.quote, line));
                        continue;
                    }
                }

                // 2b. Try organic common talent enlightenment
                var eligible = (cfg.commonLearn ?? Array.Empty<TalentLearnRule>()).Where(r => MeetsLearnRule(id, r)).ToArray();
                if (eligible.Length == 0) continue;
                if (UnityEngine.Random.value >= chance) continue;

                var picked = eligible[UnityEngine.Random.Range(0, eligible.Length)];
                var currentOwned = OwnedTalentsOf(id).ToList();
                int cap = isHero ? cfg.heroMaxTalents : cfg.discipleMaxTalents;
                string tName = TalentTips.Name(picked.talentId);

                if (currentOwned.Count < cap)
                {
                    currentOwned.Add(picked.talentId);
                    SetOwnedTalents(id, currentOwned.ToArray());
                    string line = $"◆ 歷練頓悟！{SparName(id)}於本旬領悟通用天賦【{tName}】！";
                    report?.Lines.Add(line);
                    RecentInsights.Add(MakeInsight(id, "learn", picked.talentId, null, tName, picked.quote, line));
                }
                else if (isHero && string.IsNullOrEmpty(PendingHeroTalentId))
                {
                    SetPendingHeroTalent(picked.talentId);
                    string line = $"◆ 靈光乍現！{Protagonist.name}領悟【{tName}】，因天賦已滿 8 格，可至主角頁【天賦修行】選擇「散功易悟」替換舊天賦。";
                    report?.Lines.Add(line);
                    RecentInsights.Add(MakeInsight(HeroId, "pending_replace", picked.talentId, null, tName, picked.quote, line));
                }
            }
        }

        /// <summary>Rare/top-tier insight hook for secret realms, breakthroughs, and rare events (low chance, high wit/luk).</summary>
        internal string TryRareInsight(string memberId, string source)
        {
            var cfg = TalentGrowth;
            if (cfg?.rareInsight == null) return "";
            int wit = AssignmentSystem.Attribute(this, memberId, "wit");
            int luk = AssignmentSystem.Attribute(this, memberId, "luk");
            int bestCombat = MemberSkillRank(memberId, "any_combat");

            var candidates = cfg.rareInsight.Where(r =>
                !HasTalent(memberId, r.talentId) && TalentRules.Compatible(r.talentId, TalentsOf(memberId)) &&
                wit >= r.minWit && luk >= r.minLuk &&
                (string.IsNullOrEmpty(r.minCombatRank) || bestCombat >= RankSystem.Index(r.minCombatRank))).ToArray();
            if (candidates.Length == 0) return "";

            var pick = candidates[UnityEngine.Random.Range(0, candidates.Length)];
            if (UnityEngine.Random.Range(0, 100) >= pick.chancePct) return "";

            var owned = OwnedTalentsOf(memberId).ToList();
            bool isHero = memberId == HeroId;
            int cap = isHero ? cfg.heroMaxTalents : cfg.discipleMaxTalents;
            string tName = TalentTips.Name(pick.talentId);

            if (owned.Count < cap)
            {
                owned.Add(pick.talentId);
                SetOwnedTalents(memberId, owned.ToArray());
                return $"【機緣頓悟】{SparName(memberId)}於{source}中靈光大盛，竟領悟稀有天賦【{tName}】！";
            }
            if (isHero)
            {
                SetPendingHeroTalent(pick.talentId);
                return $"【機緣頓悟】{Protagonist.name}於{source}中觸及稀有天賦【{tName}】！可至主角頁【天賦修行】替換舊天賦。";
            }
            return "";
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
