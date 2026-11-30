using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class GameState
    {
        internal static readonly (string name, int reputation, int disciples, int buildings, int silver, int materials, int councilLevel, int land)[] Scales =
        {
            ("草創", 0, 0, 0, 0, 0, 1, 30),
            // v1126c PA3 / v1129: council level & materials required. The last field (land) is legacy only — since v1129 L
            // courtyard land = 4 cells × unlocked lots (LandAtScale: 36/52/68/84) and this number is not used.
            ("小有規模", 22, 10, 8, 24, 12, 2, 44),
            ("一方大派", 50, 13, 11, 48, 24, 3, 60),
            ("名門正宗", 85, 17, 15, 80, 40, 3, 78)
        };

        internal int SectScale => Mathf.Clamp(Story.sectScale, 0, Scales.Length - 1);
        internal int Materials => Story.materials;
        internal int LandUsed => OccupiedCells().Count; // v1129 L: distinct occupied cells of unlocked lots
        internal int LandCapacity => LandAtScale(SectScale); // v1129 L: 4 cells per unlocked lot (Scales[].land is legacy, unused)
        internal static int Footprint(BuildingData building) => Mathf.Max(1, building.footprint);
        internal int BuildingLimit(BuildingData building) => building.unique ? 1 : building.limit > 0 ? building.limit : int.MaxValue;
        internal int BuildingCount(BuildingData building) => Buildings.Count(placed => placed?.id == building.id);
        internal bool PlotUnlocked(int index) => index >= 0 && index < Buildings.Length && Data.Start.slots[index % Data.Start.slots.Length].scale <= SectScale;

        internal string ExpansionBlock()
        {
            if (SectScale >= Scales.Length - 1) return "山門已擴至最大規模";
            var next = Scales[SectScale + 1];
            if (BuildingLevel("council") < next.councilLevel)
                return $"須先將【議事堂】升至 {next.councilLevel} 級（目前 {BuildingLevel("council")} 級）";
            if (Reputation < next.reputation || Disciples.Count < next.disciples ||
                Buildings.Count(building => building != null) < next.buildings)
                return "聲望、弟子或建築尚未達標";
            if (Silver < next.silver) return "銀兩不足";
            if (Materials < next.materials) return $"材料不足（須 {next.materials}）";
            return ActionPoints < 1 ? "行動力不足" : null;
        }

        internal bool ExpandSect(string worker)
        {
            if (ExpansionBlock() != null || AssignmentSystem.Block(this, worker, "build", 1) != null ||
                !TrySpendAp(1, "expand")) return false;
            var next = Scales[SectScale + 1];
            int silver = Mathf.CeilToInt(next.silver / Mathf.Max(1, AssignmentSystem.Predict(this, "build", worker).Quality));
            Pay(new Cost { silver = silver, materials = next.materials });
            Story.sectScale++;
            AssignmentSystem.Commit(this, new[] { worker }, "build", 1);
            AssignmentSystem.Credit(this, worker, 3);
            return true;
        }
    }
}
