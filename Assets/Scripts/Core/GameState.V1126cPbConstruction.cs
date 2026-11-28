using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable] public sealed class ConstructionPb
    {
        public int slot, quality, builtMonth;
        public string building;
        /// <summary>v1129: remaining construction months (0 = completed). Construction skill speeds up build time, not lifetime quality.</summary>
        public int monthsLeft, totalMonths;
        public string builderId;
        /// <summary>v1129: permanent specialist assigned to auto-operate this building each month.</summary>
        public string specialistId;
    }

    public sealed partial class StoryProgress
    {
        public ConstructionPb[] constructionPb = Array.Empty<ConstructionPb>();
    }

    public sealed partial class GameState
    {
        private const int ServiceInterval = 18;
        private int ConstructionMonth => (Year - 1) * 12 + Month;

        internal static int ConstructionQuality(float raw) => Mathf.Clamp(Mathf.RoundToInt(raw * 100),
            BalanceV1126c.BuildQuality.minQualityPct, BalanceV1126c.BuildQuality.maxQualityPct);

        /// <summary>v1129: base build duration (months) by building complexity.</summary>
        internal static int BaseBuildMonths(BuildingData building)
        {
            if (building == null) return 1;
            return building.id switch
            {
                "vegetable" or "field" or "logging" or "mine" or "workshop" or "quarters" or "kitchen" => 1,
                "yard" or "infirmary" or "smithy" or "teahouse" or "watchtower" or "council" => 2,
                _ => 3 // library, hall, wall, spy_lodge, steward_office, master_pavilion
            };
        }

        /// <summary>v1129: builder's construction skill & wit determine build speed (complex buildings take longer; skilled builders finish faster).</summary>
        internal int CalcBuildMonths(BuildingData building, string worker)
        {
            int baseMonths = BaseBuildMonths(building);
            float speed = AssignmentSystem.Predict(this, "build", worker).Quality; // ~0.75 to 1.65
            if (baseMonths == 1)
                return speed >= 1.15f ? 0 : 1; // simple structure finishes same month if builder is skilled, else 1 month
            return Mathf.Max(1, Mathf.RoundToInt(baseMonths / Mathf.Max(0.7f, speed)));
        }

        /// <summary>Matching skill line for a building's specialist post (null if building has no specialist post).</summary>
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

        internal static string SpecialistRoleName(BuildingData building) => BuildingSkillId(building) switch
        {
            "farming" => "專責農耕",
            "commerce" => "專責商務",
            "forging" => "專責鍛造",
            "medicine" => "專責醫藥",
            "construction" => "專責採辦營造",
            "teaching" => "專責講武教導",
            _ => "專責管事"
        };

        internal void RecordConstruction(int slot, BuildingData building, int quality) =>
            RecordConstruction(slot, building, 0, null);

        internal void RecordConstruction(int slot, BuildingData building, int buildMonths, string builderId)
        {
            var records = (Story.constructionPb ?? Array.Empty<ConstructionPb>()).Where(entry => entry?.slot != slot);
            Story.constructionPb = records.Append(new ConstructionPb
            {
                slot = slot,
                building = building.id,
                quality = 100,
                builtMonth = ConstructionMonth,
                monthsLeft = Mathf.Max(0, buildMonths),
                totalMonths = Mathf.Max(1, buildMonths),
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

        internal void AssignBuildingSpecialist(int slot, BuildingData building, string memberId)
        {
            if (building == null || slot < 0) return;
            var record = ConstructionRecord(slot, building);
            if (record == null)
            {
                RecordConstruction(slot, building, 0, null);
                record = ConstructionRecord(slot, building);
            }
            // One specialist focuses on one post at a time so each role feels distinct.
            if (!string.IsNullOrEmpty(memberId))
            {
                foreach (var other in Story.constructionPb ?? Array.Empty<ConstructionPb>())
                    if (other != null && other != record && other.specialistId == memberId)
                        other.specialistId = null;
            }
            record.specialistId = string.IsNullOrEmpty(memberId) ? null : memberId;
        }

        internal string BuildingSpecialist(int slot, BuildingData building)
        {
            var record = ConstructionRecord(slot, building);
            if (record == null || string.IsNullOrEmpty(record.specialistId)) return null;
            if (record.specialistId != HeroId && Disciples.All(d => d.id != record.specialistId)) return null;
            return record.specialistId;
        }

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
                        report?.Lines.Add($"【工程落成】{who}{b.name}已完工啟用，可派人專責經營！");
                    }
                    else
                    {
                        report?.Lines.Add($"【施工進度】{b.name}持續趕工中（尚餘 {rec.monthsLeft} 月完工）。");
                    }
                }
                else if (!string.IsNullOrEmpty(rec.specialistId) && !IsDispatched(rec.specialistId))
                {
                    // Auto-operating specialist earns steady monthly experience in the matching skill line.
                    string skillId = BuildingSkillId(b);
                    if (!string.IsNullOrEmpty(skillId))
                    {
                        var line = Array.Find(MemberLines(rec.specialistId) ?? Array.Empty<SkillLine>(), l => l?.id == skillId);
                        if (line != null && RankSystem.Index(line.rank) < RankSystem.Index(line.cap))
                        {
                            float gain = 12f * AttributeSystem.StudyFactor(AssignmentSystem.Attribute(this, rec.specialistId, "wit"));
                            int need = BalanceV1126c.ProgressMaxFor(RankSystem.Index(line.rank));
                            line.progress += gain;
                            if (line.progress >= need)
                            {
                                line.progress = 0f;
                                RankSystem.Shift(line, 1, false);
                                report?.Lines.Add($"【專責精進】{SparName(rec.specialistId)}長期打理{b.name}，{EffectText.LineName(skillId)}晉升至 {line.rank}！");
                            }
                        }
                    }
                }
            }
        }

        internal (float Silver, float Food, float Reputation, float Materials, float Upkeep, int Service) BuildingMonthAt(
            int slot, BuildingData building)
        {
            var record = ConstructionRecord(slot, building);
            if (record != null && record.monthsLeft > 0)
                return (0, 0, 0, 0, 0, 0); // under construction: no yield or upkeep yet

            // v1129: output depends on matching skill & attribute of the assigned specialist (not permanent build quality).
            float output = 1.0f;
            string specialist = BuildingSpecialist(slot, building);
            string skillId = BuildingSkillId(building);
            if (!string.IsNullOrEmpty(specialist) && !IsDispatched(specialist) && !string.IsNullOrEmpty(skillId))
            {
                output = Mathf.Clamp(AssignmentSystem.Predict(this, skillId, specialist).Quality * 1.15f, 0.9f, 1.85f);
                if (specialist == HeroId)
                    output *= 1f + SkillMastery.ProductionBonus(skillId, Protagonist.skills, Protagonist.skillLevels);
            }
            float upkeep = building.upkeep;
            int age = ConstructionMonth - (record?.builtMonth ?? 1) + 1;
            int service = age > 0 && age % ServiceInterval == 0 ? Mathf.RoundToInt(upkeep) : 0;
            return (building.income.silver * output, building.income.food * output, building.income.reputation * output,
                building.income.materials * output, upkeep, service);
        }

        internal (int Silver, int Food, int Reputation, int Materials, int Upkeep, int Service) BuildingMonth()
        {
            float silver = 0, food = 0, reputation = 0, materials = 0, upkeep = 0;
            int service = 0;
            for (int slot = 0; slot < Buildings.Length; slot++)
            {
                var building = Buildings[slot];
                if (building == null) continue;
                var flow = BuildingMonthAt(slot, building);
                silver += flow.Silver;
                food += flow.Food;
                reputation += flow.Reputation;
                materials += flow.Materials;
                upkeep += flow.Upkeep;
                service += flow.Service;
            }
            return (Mathf.RoundToInt(silver * ProductionMultiplier("commerce")),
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
                return $"【施工中】尚餘 {record.monthsLeft}／{Math.Max(1, record.totalMonths)} 個月完工（督造：{who}）\n完工後即可啟用並派人專責經營。";
            }
            var flow = BuildingMonthAt(slot, building);
            string specialist = BuildingSpecialist(slot, building);
            string skillId = BuildingSkillId(building);
            string postLine = string.IsNullOrEmpty(skillId)
                ? "此處為山門常設設施。"
                : string.IsNullOrEmpty(specialist)
                    ? $"專職職位（{SpecialistRoleName(building)}）：尚未指派（派駐熟手可自動執行並大幅提升產出）"
                    : $"專職負責人：{SparName(specialist)}（{SpecialistRoleName(building)}・每月自動執行）";
            return $"{postLine}" +
                $"\n月產出　銀 {flow.Silver:0.##}／糧 {flow.Food:0.##}／望 {flow.Reputation:0.##}／材 {flow.Materials:0.##}" +
                $"\n月維護銀 {flow.Upkeep:0.##}；每 {ServiceInterval} 月例行整修。";
        }
    }
}
