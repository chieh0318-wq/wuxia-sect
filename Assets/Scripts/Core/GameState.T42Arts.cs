using System;
using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    /// <summary>
    /// v1129 T42: the seven faction SS 鎮派絕學 become learnable. A faction's SS arts are issued once, as warehouse
    /// manuals (same flow as 秘境石刻), when 本門 holds that faction's seat (other than its own home node), or the faction is at least 友善
    /// (attitude ≥ 25), or a 結義 / 共同防禦 tie is set. Losing the seat or the friendship later revokes nothing.
    /// </summary>
    public sealed partial class GameState
    {
        internal const string FactionUltimateFlag = "faction_ultimate_";
        internal const int FactionUltimateAttitude = 25;

        /// <summary>Notices produced on load (old saves) that the next 旬 report shows.</summary>
        private readonly List<string> pendingArtNotices = new();

        /// <summary>Each faction with its SS 鎮派絕學 (only factions that list one).</summary>
        internal static IEnumerable<(MapFaction faction, MartialArt[] arts)> FactionUltimates() =>
            WorldMapData.Load().Factions
                .Select(faction => (faction, arts: (faction.martialArts ?? Array.Empty<string>()).Select(MartialArts.Find)
                    .Where(art => art != null && art.source == "faction" && art.tier == "SS" && art.Combat).Distinct().ToArray()))
                .Where(entry => entry.arts.Length > 0);

        /// <summary>Why a faction's SS arts are open to 本門, or null while they are not.</summary>
        internal string FactionUltimateReason(MapFaction faction)
        {
            if (faction == null) return null;
            // The home node is never "taken" (an exile start may shelter at 華山 / 洛陽), so it does not count as a seat.
            if (!string.IsNullOrEmpty(faction.seat) && faction.seat != StartNode && HoldsNode(faction.seat))
                return $"本門已奪下{WorldMapData.Load().NodeLabel(faction.seat)}";
            if (HasTie(faction.id, Diplomacy.Alliance | Diplomacy.Pact))
                return $"與{faction.Label}{Diplomacy.TieNames(Ties(faction.id) & (Diplomacy.Alliance | Diplomacy.Pact))}";
            if (Attitude(faction) >= FactionUltimateAttitude)
                return $"{faction.Label}態度{Diplomacy.AttitudeLabel(Attitude(faction))}";
            return null;
        }

        internal bool FactionUltimateIssued(string artId) => RouteFlag(FactionUltimateFlag + artId) > 0;

        /// <summary>
        /// Issues every not-yet-issued SS art of each faction whose condition holds; returns one report line per
        /// faction. Arts the 掌門 already knows are marked issued without a manual.
        /// </summary>
        internal List<string> GrantFactionUltimates()
        {
            var lines = new List<string>();
            foreach (var (faction, arts) in FactionUltimates())
            {
                if (arts.All(art => FactionUltimateIssued(art.id))) continue;
                string reason = FactionUltimateReason(faction);
                if (reason == null) continue;
                var issued = new List<string>();
                foreach (var art in arts.Where(art => !FactionUltimateIssued(art.id)))
                {
                    SetValue(ref Story.flags, FactionUltimateFlag + art.id, 1, false);
                    if (KnowsArt(art.id)) continue;
                    StoreRealmManual(art.id);
                    issued.Add($"《{art.name}》");
                }
                if (issued.Count > 0)
                    lines.Add($"鎮派絕學：{reason}，{faction.Label}以{string.Concat(issued)}秘笈相授，已收入庫房（可指派掌門或弟子修習）。");
            }
            return lines;
        }

        /// <summary>The grant as one trailing paragraph for an outcome text ("" when nothing was issued).</summary>
        internal string FactionUltimateNews()
        {
            var lines = GrantFactionUltimates();
            return lines.Count == 0 ? "" : "\n" + string.Join("\n", lines);
        }

        /// <summary>Old saves: issue anything the current seat / attitude / ties already earn; shown next 旬.</summary>
        internal void MigrateT42Arts()
        {
            pendingArtNotices.AddRange(GrantFactionUltimates());
        }

        /// <summary>旬 settlement: queued load notices plus any newly earned 鎮派絕學.</summary>
        private void T42ArtsMonth(MonthlyReport report)
        {
            report.Lines.AddRange(pendingArtNotices);
            pendingArtNotices.Clear();
            report.Lines.AddRange(GrantFactionUltimates());
        }
    }
}
