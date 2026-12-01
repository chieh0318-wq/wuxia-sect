using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    /// <summary>
    /// v1129 L (port of v1127 N1): courtyard land is the cell grid itself. Every lot holds 4 cells; capacity is
    /// 4 cells per unlocked lot (草創 9 塊 = 36 格), usage is the distinct occupied cells of unlocked lots (old saves
    /// whose footprints overlap are not double counted), and a building is offered only if some unlocked anchor can
    /// really hold its whole footprint. Scales[].land is legacy data and no longer limits building.
    /// </summary>
    public sealed partial class GameState
    {
        internal int UnlockedLots => LotsAtScale(SectScale);
        internal int LotsAtScale(int scale) => Data.Start.slots.Count(slot => slot.scale <= scale);

        /// <summary>Land each sect scale unlocks (4 cells per lot).</summary>
        internal int LandAtScale(int scale) => CellsPerLot * LotsAtScale(scale);

        internal HashSet<int> OccupiedCells()
        {
            var occupied = new HashSet<int>();
            for (int index = 0; index < Buildings.Length; index++)
                if (Buildings[index] != null && PlotUnlocked(index))
                    occupied.UnionWith(FootprintCells(index, Buildings[index]));
            return occupied;
        }

        internal bool HasRoomFor(BuildingData building) =>
            building != null && Enumerable.Range(0, Buildings.Length).Any(index => CanPlaceInCells(index, building));

        /// <summary>Largest contiguous free run (cells usable by one footprint) in any unlocked lot.</summary>
        internal int LargestFreeFit()
        {
            int best = 0;
            foreach (var probe in new[] { 4, 3, 2, 1 })
            {
                var dummy = new BuildingData { footprint = probe };
                if (Enumerable.Range(0, Buildings.Length).Any(index => CanPlaceInCells(index, dummy))) { best = probe; break; }
            }
            return best;
        }

        /// <summary>Menu hint when nothing fits: says what fits now and how 擴建山門 adds land.</summary>
        internal string LandHint(BuildingData building)
        {
            int fit = LargestFreeFit();
            string need = fit == 0 ? "　【用地不足：院中已無空格】"
                : $"　【用地不足：需同一地塊相連 {Footprint(building)} 格，院中最大只剩 {fit} 格】";
            if (SectScale >= Scales.Length - 1) return need;
            int nextScale = SectScale + 1;
            var next = Scales[nextScale];
            return $"{need}\n擴建山門至{next.name}可再開 {LotsAtScale(nextScale) - UnlockedLots} 塊地（{LandAtScale(nextScale) - LandCapacity} 格）";
        }

        /// <summary>Why a building cannot be picked right now (scale / limit / land), or null when it can.</summary>
        internal string BuildBlockReason(BuildingData building)
        {
            if (building == null) return "　【無此建築】";
            if (building.scale > SectScale) return $"　【須{Scales[building.scale].name}】";
            if (BuildingCount(building) >= BuildingLimit(building)) return $"　【已達棟數上限 {BuildingCount(building)}／{BuildingLimit(building)}】";
            if (Footprint(building) > CellsPerLot) return $"　【占地 {Footprint(building)} 超過一塊地 {CellsPerLot} 格】";
            return HasRoomFor(building) ? null : LandHint(building);
        }
    }
}
