using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable] public sealed class ConstructionPb
    {
        public int slot, quality, builtMonth;
        public string building;
        /// <summary>v1129: remaining construction turns in 旬 (10 days each; 0 = completed).</summary>
        public int monthsLeft, totalMonths;
        public string builderId;
        public string specialistId;
    }

    [Serializable] public sealed class SpecialistPost
    {
        public string skillId;
        public string memberId;
    }

    public sealed partial class StoryProgress
    {
        public ConstructionPb[] constructionPb = Array.Empty<ConstructionPb>();
        /// <summary>v1129: 6 unified sect-wide specialist posts (farming/commerce/forging/medicine/construction/teaching).</summary>
        public SpecialistPost[] specialistPosts = Array.Empty<SpecialistPost>();
    }

    public sealed partial class GameState
    {
        private const int ServiceInterval = 18;
        private int ConstructionMonth => (Year - 1) * 12 + Month;

        internal static readonly (string skillId, string roleName, string scopeDesc, string icon)[] SpecialistCatalog =
        {
            ("farming",      "農耕總管", "統籌全部田地、菜圃與伙房之耕作與糧食產出", "skill_farming"),
            ("commerce",     "商務總管", "統籌全部作坊、總務房與茶寮之商貿與銀兩收入", "skill_commerce"),
            ("forging",      "鍛造總管", "統籌兵器坊之日常鑄造與兵甲產出", "skill_forging"),
            ("medicine",     "醫藥總管", "統籌藥廬之煎藥、療傷與藥草產出", "skill_medicine"),
            ("construction", "營造總管", "統籌伐木場、礦場採辦與山門營建工事", "skill_construction"),
            ("teaching",     "講武教頭", "統籌演武場、祖師殿與掌門閣之教導與聲望事務", "skill_teaching")
        };

        internal static int ConstructionQuality(float raw) => Mathf.Clamp(Mathf.RoundToInt(raw * 100),
            BalanceV1126c.BuildQuality.minQualityPct, BalanceV1126c.BuildQuality.maxQualityPct);

        /// <summary>v1129: base build duration in 旬 (10 days per 旬) by building complexity — never instant.</summary>
        internal static int BaseBuildMonths(BuildingData building)
        {
            if (building == null) return 4;
            return building.id switch
            {
                "vegetable" or "field" or "logging" or "mine" or "workshop" or "quarters" or "kitchen" => 4, // 40 天
                "yard" or "infirmary" or "smithy" or "teahouse" or "watchtower" or "council" => 8,           // 80 天
                _ => 12 // library, hall, wall, spy_lodge, steward_office, master_pavilion (120 天)
            };
        }

        /// <summary>v1129: builder's construction skill & wit shorten build duration (in 旬, 10 days each; min 2 旬 = 20 天).</summary>
        internal int CalcBuildMonths(BuildingData building, string worker)
        {
            int baseXun = BaseBuildMonths(building);
            float speed = AssignmentSystem.Predict(this, "build", worker).Quality; // ~0.75 to 1.65
            int minXun = baseXun <= 4 ? 2 : baseXun <= 8 ? 4 : 6;
            return Mathf.Max(minXun, Mathf.RoundToInt(baseXun / Mathf.Max(0.7f, speed)));
        }

        internal static string FormatDuration(int xun) => $"{xun} 旬（{xun * 10} 天）";

        internal static string BuildingSkillId(BuildingData building)
        {
            if (building == null) return null;
            return building.id switch
            {
                "field" or "vegetable" or "kitchen" => "farming",
                "workshop" or "steward_office" or "teahouse" => "commerce",
                "smithy" => "forging",
                "infirmary" => "medicine",
                "logging" or "mine" => "construction",
                "hall" or "master_pavilion" or "yard" => "teaching",
                _ => null
            };
        }

        internal static string SpecialistRoleName(string skillId) =>
            SpecialistCatalog.FirstOrDefault(e => e.skillId == skillId).roleName ?? "專責管事";

        internal static string SpecialistRoleName(BuildingData building) =>
            SpecialistRoleName(BuildingSkillId(building));

        internal string SpecialistForSkill(string skillId)
        {
            if (string.IsNullOrEmpty(skillId)) return null;
            var post = (Story.specialistPosts ?? Array.Empty<SpecialistPost>())
                .FirstOrDefault(p => p != null && p.skillId == skillId);
            if (post == null || string.IsNullOrEmpty(post.memberId)) return null;
            if (post.memberId != HeroId && Disciples.All(d => d.id != post.memberId)) return null;
            return post.memberId;
        }

        internal void AssignSpecialistForSkill(string skillId, string memberId)
        {
            if (string.IsNullOrEmpty(skillId)) return;
            var list = (Story.specialistPosts ?? Array.Empty<SpecialistPost>()).Where(p => p != null).ToList();
            // One member holds one unified specialist post at a time so players spread roles cleanly.
            if (!string.IsNullOrEmpty(memberId))
                foreach (var other in list)
                    if (other.skillId != skillId && other.memberId == memberId)
                        other.memberId = null;
            var existing = list.FirstOrDefault(p => p.skillId == skillId);
            if (existing == null) list.Add(new SpecialistPost { skillId = skillId, memberId = string.IsNullOrEmpty(memberId) ? null : memberId });
            else existing.memberId = string.IsNullOrEmpty(memberId) ? null : memberId;
            Story.specialistPosts = list.ToArray();
        }

        internal string SpecialistRoleOfMember(string memberId)
        {
            if (string.IsNullOrEmpty(memberId)) return null;
            var post = (Story.specialistPosts ?? Array.Empty<SpecialistPost>())
                .FirstOrDefault(p => p != null && p.memberId == memberId);
            return post == null ? null : SpecialistRoleName(post.skillId);
        }

        internal int UnassignedSpecialistCount()
        {
            int missing = 0;
            foreach (var post in SpecialistCatalog)
            {
                bool hasBuilding = Buildings.Where((b, slot) => b != null && !IsUnderConstruction(slot) && BuildingSkillId(b) == post.skillId).Any();
                if (hasBuilding && string.IsNullOrEmpty(SpecialistForSkill(post.skillId)))
                    missing++;
            }
            return missing;
        }

        internal void RecordConstruction(int slot, BuildingData building, int quality) =>
            RecordConstruction(slot, building, 0, null);

        internal void RecordConstruction(int slot, BuildingData building, int buildXun, string builderId)
        {
            var records = (Story.constructionPb ?? Array.Empty<ConstructionPb>()).Where(entry => entry?.slot != slot);
            Story.constructionPb = records.Append(new ConstructionPb
            {
                slot = slot,
                building = building.id,
                quality = 100,
                builtMonth = ConstructionMonth,
                monthsLeft = Mathf.Max(0, buildXun),
                totalMonths = Mathf.Max(1, buildXun),
                builderId = builderId
            }).ToArray();
        }

        internal ConstructionPb ConstructionRecord(int slot, BuildingData building) => Story.constructionPb?
            .FirstOrDefault(entry => entry?.slot == slot && (building == null || entry.building == building.id));

        internal bool IsUnderConstruction(int slot)
        {
            var r = ConstructionRecord(slot, slot >= 0 && slot < Buildings.Length ? Buildings[slot] : null);
            return r != null && r.monthsLeft > 0;
        }

        internal void AssignBuildingSpecialist(int slot, BuildingData building, string memberId) =>
            AssignSpecialistForSkill(BuildingSkillId(building), memberId);

        internal string BuildingSpecialist(int slot, BuildingData building) =>
            SpecialistForSkill(BuildingSkillId(building));

        internal void TickConstruction(MonthlyReport report)
        {
            foreach (var rec in Story.constructionPb ?? Array.Empty<ConstructionPb>())
            {
                if (rec == null) continue;
                var b = rec.slot >= 0 && rec.slot < Buildings.Length ? Buildings[rec.slot] : null;
                if (b == null || b.id != rec.building) continue;
                if (rec.monthsLeft > 0)
                {
                    rec.monthsLeft--;
                    if (rec.monthsLeft == 0)
                    {
                        string who = string.IsNullOrEmpty(rec.builderId) ? "" : $"{SparName(rec.builderId)}稟報：";
                        report?.Lines.Add($"【工程落成】{who}{b.name}已完工啟用！");
                    }
                    else
                    {
                        report?.Lines.Add($"【施工進度】{b.name}持續趕工中（尚餘 {FormatDuration(rec.monthsLeft)}）。");
                    }
                }
            }

            // Each active unified specialist earns steady per-旬 experience in their post's skill.
            foreach (var def in SpecialistCatalog)
            {
                string memberId = SpecialistForSkill(def.skillId);
                if (string.IsNullOrEmpty(memberId) || IsDispatched(memberId)) continue;
                bool hasCompleted = false;
                for (int i = 0; i < Buildings.Length; i++)
                    if (Buildings[i] != null && BuildingSkillId(Buildings[i]) == def.skillId && !IsUnderConstruction(i))
                    { hasCompleted = true; break; }
                if (!hasCompleted) continue;

                var line = Array.Find(MemberLines(memberId) ?? Array.Empty<SkillLine>(), l => l?.id == def.skillId);
                if (line != null && RankSystem.Index(line.rank) < RankSystem.Index(line.cap))
                {
                    float gain = 5f * AttributeSystem.StudyFactor(AssignmentSystem.Attribute(this, memberId, "wit"));
                    int need = BalanceV1126c.ProgressMaxFor(RankSystem.Index(line.rank));
                    line.progress += gain;
                    if (line.progress >= need)
                    {
                        line.progress = 0f;
                        RankSystem.Shift(line, 1, false);
                        report?.Lines.Add($"【專責精進】{SparName(memberId)}出任{def.roleName}有成，{EffectText.LineName(def.skillId)}晉升至 {line.rank}！");
                    }
                }
            }
        }

        internal (float Silver, float Food, float Reputation, float Materials, float Upkeep, int Service) BuildingMonthAt(
            int slot, BuildingData building, float? commerceRate = null, float? commerceMultiplier = null)
        {
            var record = ConstructionRecord(slot, building);
            if (record != null && record.monthsLeft > 0)
                return (0, 0, 0, 0, 0, 0);

            float output = 1.0f;
            string skillId = BuildingSkillId(building);
            string specialist = SpecialistForSkill(skillId);
            if (!string.IsNullOrEmpty(specialist) && !IsDispatched(specialist) && !string.IsNullOrEmpty(skillId))
            {
                float extra = skillId == "farming" ? FarmingManualQuality(specialist) : 0f;
                output = Mathf.Clamp(AssignmentSystem.Predict(this, skillId, specialist, extra).Quality * 1.15f, 0.9f, 1.85f);
                output *= 1f + WorkerProductionBonus(specialist, skillId);
            }
            float levelMult = 1f + Mathf.Max(0, BuildingLevel(building.id) - 1) * 0.25f;
            output *= levelMult;
            float upkeep = building.upkeep;
            int age = ConstructionMonth - (record?.builtMonth ?? 1) + 1;
            int service = age > 0 && age % ServiceInterval == 0 ? Mathf.RoundToInt(upkeep) : 0;
            float extraRep = building.id == "library" ? Mathf.Max(0, BuildingLevel("library") - 1) * 3f
                : (building.id == "hall" && BuildingLevel("hall") >= 2 ? 1f : 0f);
            float tradeRate = skillId == "commerce" ? commerceRate ?? CommerceManualRate() : 0f;
            // Output already includes staff quality, staff mastery and building level.
            // The legacy silver multiplier also includes the sect commerce multiplier (with its own mastery).
            float silver = building.income.silver * output;
            if (tradeRate > 0f)
                silver = silver * (commerceMultiplier ?? ProductionMultiplier("commerce")) * (1f + tradeRate);
            return (silver, building.income.food * output,
                building.income.reputation * output + extraRep,
                building.income.materials * output, upkeep, service);
        }

        internal (int Silver, int Food, int Reputation, int Materials, int Upkeep, int Service) BuildingMonth()
        {
            float silver = 0, manualSilver = 0, food = 0, reputation = 0, materials = 0, upkeep = 0;
            float commerceRate = CommerceManualRate();
            float commerceMultiplier = ProductionMultiplier("commerce");
            int service = 0;
            for (int slot = 0; slot < Buildings.Length; slot++)
            {
                var building = Buildings[slot];
                if (building == null) continue;
                var flow = BuildingMonthAt(slot, building, commerceRate, commerceMultiplier);
                if (commerceRate > 0f && BuildingSkillId(building) == "commerce")
                    manualSilver += flow.Silver;
                else
                    silver += flow.Silver;
                food += flow.Food;
                reputation += flow.Reputation;
                materials += flow.Materials;
                upkeep += flow.Upkeep;
                service += flow.Service;
            }
            var branch = OtherStrongholdsBuildingMonth();
            silver += branch.silver;
            food += branch.food;
            reputation += branch.reputation;
            materials += branch.materials;
            upkeep += branch.upkeep;
            // Qualifying manual silver already includes its final multiplier.
            return (Mathf.RoundToInt(manualSilver + silver * commerceMultiplier),
                Mathf.RoundToInt(food * ProductionMultiplier("farming")), Mathf.RoundToInt(reputation),
                Mathf.RoundToInt(materials), Mathf.RoundToInt(upkeep), service);
        }

        internal string BuildingQualityTooltip(BuildingData building, int slot = -1)
        {
            if (slot < 0) slot = Array.IndexOf(Buildings, building);
            var record = ConstructionRecord(slot, building);
            if (record != null && record.monthsLeft > 0)
            {
                string who = string.IsNullOrEmpty(record.builderId) ? "門中工匠" : SparName(record.builderId);
                return $"【施工中】尚餘 {FormatDuration(record.monthsLeft)}／共 {FormatDuration(Math.Max(1, record.totalMonths))}（督造：{who}）\n完工後即可啟用。";
            }
            var flow = BuildingMonthAt(slot, building);
            string skillId = BuildingSkillId(building);
            string specialist = SpecialistForSkill(skillId);
            string postLine = string.IsNullOrEmpty(skillId)
                ? "此處為山門常設設施。"
                : string.IsNullOrEmpty(specialist)
                    ? $"【常駐專職】{SpecialistRoleName(skillId)}：尚未指派（派駐熟手將統籌全門同類建築並自動提升產出）"
                    : $"【常駐專職】{SpecialistRoleName(skillId)}：{SparName(specialist)}（統籌全門同類建築・每旬自動執行）";
            return $"{postLine}" +
                $"\n每旬產出　銀 {flow.Silver / 3f:0.#}／糧 {flow.Food / 3f:0.#}／材 {flow.Materials / 3f:0.#}　維護銀 {flow.Upkeep / 3f:0.#}";
        }
    }
}
