using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    internal static class AssignmentSystem
    {
        internal readonly struct Rank
        {
            internal readonly string Name;
            internal readonly int Contribution, Monthly, Ability;
            internal readonly int MonthlyStipend, TrainingPct, TeachingPct;

            internal Rank(string name, int contribution, int monthly, int ability, int monthlyStipend, int trainingPct, int teachingPct)
            {
                Name = name;
                Contribution = contribution;
                Monthly = monthly;
                Ability = ability;
                MonthlyStipend = monthlyStipend;
                TrainingPct = trainingPct;
                TeachingPct = teachingPct;
            }
        }

        internal static readonly Rank[] Ladder =
        {
            // v1129 X: contribution is credited per assignment and charges refill every 旬 (3× a month), so the
            // promotion thresholds are ×3 (was 0/4/12/24/42) to keep the monthly-era promotion pace.
            new("記名弟子", 0, 1, 0, monthlyStipend: 0, trainingPct: -20, teachingPct: 0),
            new("外門", 12, 1, 0, monthlyStipend: 0, trainingPct: 0, teachingPct: 0),
            new("內門", 36, 1, 1, monthlyStipend: 1, trainingPct: 20, teachingPct: 0),
            new("親傳", 72, 1, 2, monthlyStipend: 3, trainingPct: 20, teachingPct: 20),
            new("長老", 126, 1, 3, monthlyStipend: 5, trainingPct: 30, teachingPct: 30)
        };

        internal static readonly Rank Head = new("代掌門", 0, 1, 0, monthlyStipend: 0, trainingPct: 0, teachingPct: 0);
        internal static int Grade(GameState state, string id) => id == GameState.HeroId ? Ladder.Length :
            id == state.FriendId ? Ladder.Length - 1 :
            Mathf.Clamp(Record(state, id)?.rank ?? (state.IsNamedDisciple(id) ? 2 : 0), 0, Ladder.Length - 1);
        internal static Rank RankOf(GameState state, string id) => id == GameState.HeroId ? Head : Ladder[Grade(state, id)];
        internal static int Contribution(GameState state, string id) => Record(state, id)?.contribution ?? 0;

        private static AssignmentRecord Record(GameState state, string id) =>
            state.Story.assignments?.FirstOrDefault(entry => entry?.id == id);

        private static AssignmentRecord GetRecord(GameState state, string id)
        {
            var record = Record(state, id);
            if (record != null) return record;
            record = new AssignmentRecord { id = id, rank = Grade(state, id) };
            state.Story.assignments = (state.Story.assignments ?? Array.Empty<AssignmentRecord>()).Append(record).ToArray();
            return record;
        }

        private static int Month(GameState state) => (state.Year * 12 + state.Month) * 3 + state.XunIndex;

        internal static int Limit(GameState state, string id) => 1 + (int)state.TalentValue(id, "assignmentExtra", 1);

        internal static bool IsConstruction(string action, int apCost) =>
            apCost == 0 && action is ("build" or "build_plot");

        internal static int Remaining(GameState state, string id, string action = null, int apCost = 0)
        {
            var record = Record(state, id);
            int used = record?.month == Month(state) ? (IsConstruction(action, apCost) ? record.constructionUsed : record.used) : 0;
            return Mathf.Max(0, Limit(state, id) - used);
        }

        /// <summary>v1129 T44B: the 指派駐守 picker's action id (no 旬 action is spent; see GameState.AssignGarrison).</summary>
        internal const string GarrisonAction = "garrison";

        internal static string Block(GameState state, string id, string action = null, int apCost = 0)
        {
            if (state.IsDispatched(id)) return "正在外派";
            if (id == GameState.HeroId)
            {
                if (state.Protagonist.injury >= 3) return "傷勢未癒";
            }
            else
            {
                var member = state.Disciples.FirstOrDefault(d => d?.id == id);
                if (member == null) return "未在門中";
                if (state.GarrisonBlock(id) is string garrison) return garrison;
                if (member.injury >= 3) return "傷勢未癒";
                if (id == state.Story.delegateId) return "正專責門務";
            }
            if (action == GarrisonAction) return null; // 指派駐守 spends no 旬 action
            return Remaining(state, id, action, apCost) > 0 ? null :
                IsConstruction(action, apCost) ? "本旬建設已用完" : "本旬行動已用完";
        }

        internal static bool Commit(GameState state, IEnumerable<string> ids, string action = null, int apCost = 0, bool recordWork = true)
        {
            var party = ids.Distinct().ToArray();
            if (party.Length == 0 || party.Any(id => Block(state, id, action, apCost) != null)) return false;
            foreach (string id in party)
            {
                var record = GetRecord(state, id);
                if (record.month != Month(state))
                {
                    record.month = Month(state);
                    record.used = 0;
                    record.constructionUsed = 0;
                }
                if (IsConstruction(action, apCost)) record.constructionUsed++;
                else record.used++;
                if (recordWork && action != null)
                {
                    if (action is "combat" or "campaign" or "build" or "build_plot" or "farming" or "gather_materials")
                        state.StrainRecruit(id);
                    state.PracticeWork(id, Relevance(action).Skill);
                    state.RecordTalentActivity(id, action);
                }
            }
            return true;
        }

        internal static void Credit(GameState state, string id, int amount)
        {
            if (!string.IsNullOrEmpty(id) && id != GameState.HeroId) GetRecord(state, id).contribution += amount;
        }

        internal static bool CanPromote(GameState state, string id)
        {
            return PromotionBlock(state, id) == null;
        }

        private static readonly int[,] Seats =
        {
            { 7, 5, 2, 1 },
            { 10, 7, 3, 2 },
            { 13, 9, 4, 3 },
            { 17, 11, 6, 4 }
        };

        internal static int SeatLimit(GameState state, int grade) => Seats[state.SectScale, grade - 1];
        internal static int RankedCount(GameState state) => state.Disciples.Count(d => Grade(state, d.id) > 0);

        internal static string PromotionBlock(GameState state, string id)
        {
            int rank = Grade(state, id);
            int next = rank + 1;
            return RankCapacityBlock(state, next) ??
                (Contribution(state, id) < Ladder[next].Contribution ? "貢獻不足" : null);
        }

        private static string RankCapacityBlock(GameState state, int next)
        {
            if (next >= Ladder.Length) return "已達最高位階";
            if (state.Disciples.Count(d => Grade(state, d.id) == next) >= SeatLimit(state, next))
                return Ladder[next].Name + "名額已滿";
            return next == 1 && RankedCount(state) >= state.Beds ? "外門以上床位已滿" : null;
        }

        internal static (DiscipleData Member, int Cap, int Rank, int Constitution, int Insight)[] ElevationCandidates(GameState state)
        {
            var novices = state.Disciples.Where(d => d != null && Grade(state, d.id) == 0).Select(d =>
            {
                var lines = d.lines?.Length > 0 ? d.lines :
                    RankSystem.Seed(null, d.rank, d.cap, RankSystem.BaseCap, RankSystem.BaseRank);
                var attributes = state.DiscipleAttributes(d);
                return (Member: d, Cap: RankSystem.Index(RankSystem.Martial(lines, true)),
                    Rank: RankSystem.Index(RankSystem.Martial(lines)), Constitution: AttributeSystem.Value(attributes, "con"),
                    Insight: AttributeSystem.Value(attributes, "wit"));
            }).ToArray();

            if (novices.Length == 0) return novices;

            int cap = Threshold(n => n.Cap, RankSystem.Index("B"), 1);
            int rank = Threshold(n => n.Rank, RankSystem.Index("C"), 1);
            int constitution = Threshold(n => n.Constitution, 12, 2);
            int insight = Threshold(n => n.Insight, 12, 2);
            return novices.Select(d => (Candidate: d, Distinctions: (d.Cap >= cap ? 1 : 0) + (d.Rank >= rank ? 1 : 0)
                    + (d.Constitution >= constitution ? 1 : 0) + (d.Insight >= insight ? 1 : 0)))
                .Where(d => d.Distinctions >= 2).OrderByDescending(d => d.Distinctions)
                .ThenByDescending(d => d.Candidate.Cap).ThenByDescending(d => d.Candidate.Rank)
                .ThenByDescending(d => d.Candidate.Constitution + d.Candidate.Insight)
                .ThenBy(d => d.Candidate.Member.id, StringComparer.Ordinal).Select(d => d.Candidate).ToArray();

            // Beating this peer value by the required margin means beating a majority of the other novices.
            int Threshold(Func<(DiscipleData Member, int Cap, int Rank, int Constitution, int Insight), int> value,
                int floor, int margin) => novices.Length == 1 ? floor :
                Math.Max(floor, novices.Select(value).OrderBy(v => v).ElementAt((novices.Length - 1) / 2) + margin);
        }

        internal static string ElevationCapacityBlock(GameState state) => RankCapacityBlock(state, 1);

        internal static string TryElevate(GameState state, string id)
        {
            var block = ElevationCapacityBlock(state);
            if (block != null) return block;
            var member = ElevationCandidates(state).FirstOrDefault(d => d.Member.id == id).Member;
            if (member == null) return "此人目前不符合拔擢條件";

            GetRecord(state, id).rank = 1;
            if (member.title == Ladder[0].Name) member.title = Ladder[1].Name + "弟子";
            return null;
        }

        internal static void SetInitialGrade(GameState state, string id, int grade)
        {
            GetRecord(state, id).rank = grade;
        }

        internal static void StartAsNovice(GameState state, string id)
        {
            SetInitialGrade(state, id, 0);
        }

        internal static void Promote(GameState state, string id)
        {
            if (CanPromote(state, id)) GetRecord(state, id).rank++;
        }

        internal static int Skill(GameState state, string id, string key)
        {
            var lines = id == GameState.HeroId ? state.Protagonist.lines : state.Disciples.FirstOrDefault(d => d.id == id)?.lines;
            return RankSystem.Index(lines?.FirstOrDefault(line => line?.id == key)?.rank);
        }

        internal static int Attribute(GameState state, string id, string key) => id == GameState.HeroId
            ? AttributeSystem.Value(state.HeroAttributes, key)
            : AttributeSystem.Value(state.DiscipleAttributes(state.Disciples.FirstOrDefault(d => d.id == id)), key);

        internal static int Eloquence(GameState state, string id) =>
            Attribute(state, id, "cha") + Attribute(state, id, "wit") / 2;

        internal static (string Skill, string Attribute) Relevance(string actionId) => actionId switch
            {
                "forge" or "forge_gear" => ("forging", "str"),
                "alchemy" => ("alchemy", "wit"),
                "treat" or "medicine" => ("medicine", "wit"),
                "farming" or "feast" => ("farming", "con"),
                "build" or "build_plot" or "gather_materials" => ("construction", "wit"),
                "commerce" or "teahouse_trade" or "recruit" or "host" or "diplomacy" or "patronage" => ("commerce", "cha"),
                "train" or "lecture" or "study" => ("teaching", "wit"),
                "seclusion" => ("neigong", "qi"),
                "gather_rumors" => ("commerce", "cha"),
                "explore" or "secret_realm" => ("qinggong", "luk"),
                "council" or "decree" => ("commerce", "cha"),
                "lodge" => ("construction", "wit"),
                "campaign" => (null, "cha"),
                _ => (null, "wit")
            };

        internal readonly struct QualityBreakdown
        {
            internal readonly string SkillId, SkillLabel, AttrName, TalentKey;
            internal readonly int SkillRank, AttrValue, AttrBasis;
            internal readonly float BaseQuality, SkillBonus, AttrBonus, Unclamped, ClampedBase, TalentPct, TalentDelta, TotalQuality;

            internal QualityBreakdown(string skillId, string skillLabel, int skillRank, string attrName, int attrValue, int attrBasis,
                float baseQuality, float skillBonus, float attrBonus, float unclamped, float clampedBase,
                string talentKey, float talentPct, float talentDelta, float totalQuality)
            {
                SkillId = skillId;
                SkillLabel = skillLabel;
                SkillRank = skillRank;
                AttrName = attrName;
                AttrValue = attrValue;
                AttrBasis = attrBasis;
                BaseQuality = baseQuality;
                SkillBonus = skillBonus;
                AttrBonus = attrBonus;
                Unclamped = unclamped;
                ClampedBase = clampedBase;
                TalentKey = talentKey;
                TalentPct = talentPct;
                TalentDelta = talentDelta;
                TotalQuality = totalQuality;
            }
        }

        internal static string TalentKeyFor(string actionId, string skill) =>
            actionId is "diplomacy" or "patronage" ? "diplomacy" : skill == "forging" ? "forge" : skill;

        internal static QualityBreakdown PredictBreakdown(GameState state, string actionId, string id)
        {
            var (skill, attribute) = Relevance(actionId);
            int rank = skill == null ? RankSystem.Index("D") : Skill(state, id, skill);
            int value = attribute == "cha" ? Eloquence(state, id) : Attribute(state, id, attribute);
            int basis = attribute == "cha" ? 15 : 10;
            float baseQ = 0.85f;
            float skillBonus = 0.09f * rank;
            float attrBonus = (value - basis) * AttributeSystem.CraftPerPoint;
            float unclamped = baseQ + skillBonus + attrBonus;
            float clamped = AttributeSystem.WorkQuality(rank, value, basis);
            string talentKey = TalentKeyFor(actionId, skill);
            float talentPct = talentKey == null ? 0f : state.TalentValue(id, talentKey, 20);
            float withTalent = clamped * (1f + talentPct / 100f);
            float total = withTalent * state.LoyaltyFactor(id);
            string skillLabel = skill == null ? $"基礎（{RankSystem.At(rank)}）" : $"{EffectText.LineName(skill)} {RankSystem.At(rank)}";
            int attrIdx = AttributeSystem.Index(attribute);
            string attrName = attribute == "cha" ? "口才" : attrIdx >= 0 ? AttributeSystem.Names[attrIdx] : attribute;
            return new QualityBreakdown(skill, skillLabel, rank, attrName, value, basis,
                baseQ, skillBonus, attrBonus, unclamped, clamped, talentKey, talentPct, withTalent - clamped, total);
        }

        internal static (float Success, float Quality, string Detail) Predict(GameState state, string actionId, string id)
        {
            var (skill, attribute) = Relevance(actionId);
            int rank = skill == null ? RankSystem.Index("D") : Skill(state, id, skill);
            int value = attribute == "cha" ? Eloquence(state, id) : Attribute(state, id, attribute);
            int basis = attribute == "cha" ? 15 : 10;
            float quality = AttributeSystem.WorkQuality(rank, value, basis);
            string talentKey = TalentKeyFor(actionId, skill);
            quality *= 1 + (talentKey == null ? 0 : state.TalentValue(id, talentKey, 20)) / 100f;
            quality *= state.LoyaltyFactor(id);
            float success = actionId switch
            {
                "explore" => state.PatrolChance(id),
                "gather_rumors" => state.RumorDiscoveryChance(id),
                _ => 1
            };
            string detail = $"{EffectText.LineName(skill)} {RankSystem.At(rank)}・{(attribute == "cha" ? "口才" : AttributeSystem.Names[AttributeSystem.Index(attribute)])} {value}";
            return (success, quality, detail);
        }
    }
}
