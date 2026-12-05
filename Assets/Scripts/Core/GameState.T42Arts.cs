using System;
using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    /// <summary>
    /// v1129 T42 / T42B: faction arts become learnable as warehouse manuals (same flow as 秘境石刻, never auto-learned).
    /// 武力征服 — 本門 holds the faction's seat and it is not 本門's own start node — issues that faction's SS 鎮派絕學
    /// and every other authored entry of its martialArts list. 臣服 — the faction is 本門's 附庸 (Diplomacy.Vassal), or
    /// 已併入 without the seat in hand — issues the SS 鎮派絕學 only. Attitude (友善 … 肝膽相照), 共同防禦, 結義 and 懾服
    /// never unlock anything. Each art is issued at most once (flag faction_ultimate_&lt;art&gt;); a later conquest still
    /// adds the non-SS arts after an SS-only 附庸 grant. Nothing is ever revoked, including manuals old saves received
    /// under the former 友善 rule.
    /// </summary>
    public sealed partial class GameState
    {
        internal const string FactionUltimateFlag = "faction_ultimate_";
        /// <summary>The 崤山 鎮派絕學 that 藏經閣「崤山劍經全本」(sword4) unlocks.</summary>
        internal const string SectUltimateArt = "xiaoshan13_true";

        /// <summary>Notices produced on load (old saves) that the next 旬 report shows.</summary>
        private readonly List<string> pendingArtNotices = new();

        /// <summary>Each faction with its SS 鎮派絕學 (only factions that list one).</summary>
        internal static IEnumerable<(MapFaction faction, MartialArt[] arts)> FactionUltimates() =>
            FactionArtSets().Select(entry => (entry.faction, entry.ss));

        /// <summary>Each faction with an SS 鎮派絕學: its SS arts and its full authored martialArts set (SS included).</summary>
        internal static IEnumerable<(MapFaction faction, MartialArt[] ss, MartialArt[] all)> FactionArtSets() =>
            WorldMapData.Load().Factions
                .Select(faction =>
                {
                    var all = (faction.martialArts ?? Array.Empty<string>()).Select(MartialArts.Find)
                        .Where(art => art != null).Distinct().ToArray();
                    return (faction, ss: all.Where(art => art.source == "faction" && art.tier == "SS" && art.Combat).ToArray(), all);
                })
                .Where(entry => entry.ss.Length > 0);

        /// <summary>本門 took the faction's seat (its own start node never counts: an exile may shelter at 華山 / 洛陽).</summary>
        internal bool ConqueredSeat(MapFaction faction) =>
            faction != null && !string.IsNullOrEmpty(faction.seat) && faction.seat != StartNode && HoldsNode(faction.seat);

        /// <summary>
        /// Which reward the faction's arts are open for: full (conquest) set, SS-only (附庸 / 併入 without the seat), or
        /// none (reason null). Attitude, 共同防禦, 結義 and 懾服 are deliberately ignored.
        /// </summary>
        internal string FactionUltimateReason(MapFaction faction, out bool fullSet)
        {
            fullSet = false;
            if (faction == null) return null;
            if (ConqueredSeat(faction))
            {
                fullSet = true;
                return $"本門已奪下{WorldMapData.Load().NodeLabel(faction.seat)}";
            }
            if (HasTie(faction.id, Diplomacy.Vassal | Diplomacy.Merged))
                return $"{faction.Label}{(HasTie(faction.id, Diplomacy.Merged) ? "已併入本門" : "附庸於本門")}";
            return null;
        }

        internal string FactionUltimateReason(MapFaction faction) => FactionUltimateReason(faction, out _);

        internal bool FactionUltimateIssued(string artId) => RouteFlag(FactionUltimateFlag + artId) > 0;

        /// <summary>
        /// Issues every not-yet-issued art each faction's current path earns (conquest: full set; 附庸: SS only); returns
        /// one report line per faction. Arts the 掌門 already knows are marked issued without a manual.
        /// </summary>
        internal List<string> GrantFactionUltimates()
        {
            var lines = new List<string>();
            foreach (var (faction, ss, all) in FactionArtSets())
            {
                string reason = FactionUltimateReason(faction, out bool fullSet);
                if (reason == null) continue;
                var issued = new List<string>();
                foreach (var art in (fullSet ? all : ss).Where(art => !FactionUltimateIssued(art.id)))
                {
                    // v1129 T48／T50: a copy the sect already has is not stored again; its XP becomes shares for any
                    // in-sect member who trains the line (default without the picker: the highest on that line).
                    bool duplicate = SectObtainedManual(art.id);
                    SetValue(ref Story.flags, FactionUltimateFlag + art.id, 1, false);
                    if (KnowsArt(art.id)) continue;
                    if (duplicate)
                    {
                        lines.Add(FactionDuplicateXp(art));
                        continue;
                    }
                    StoreRealmManual(art.id);
                    issued.Add($"《{art.name}》");
                }
                if (issued.Count > 0)
                    lines.Add(fullSet
                        ? $"門派武學：{reason}，{faction.Label}所藏{string.Concat(issued)}秘笈盡數收入庫房（可指派掌門或弟子修習）。"
                        : $"鎮派絕學：{reason}，以{string.Concat(issued)}秘笈相授，已收入庫房（可指派掌門或弟子修習；奪下其根據地可得其餘武學）。");
            }
            return lines;
        }

        /// <summary>Player-facing unlock rule / status for a faction's arts (map and recruitment panels); null if none apply.</summary>
        internal string FactionArtsUnlockText(MapFaction faction)
        {
            var entry = FactionArtSets().FirstOrDefault(e => e.faction.id == faction?.id);
            if (entry.faction == null) return null;
            int issued = entry.all.Count(art => FactionUltimateIssued(art.id));
            if (issued == entry.all.Length) return "秘笈已盡數入庫";
            string seat = WorldMapData.Load().NodeLabel(faction.seat);
            string rule = $"佔領{seat}（自家起始據點不算）→全部武學秘笈入庫；收為附庸→僅鎮派絕學（{string.Join("、", entry.ss.Select(a => a.name))}）";
            return issued > 0 ? $"已入庫 {issued}／{entry.all.Length}；{rule}" : rule;
        }

        /// <summary>The grant as one trailing paragraph for an outcome text ("" when nothing was issued).</summary>
        internal string FactionUltimateNews()
        {
            var lines = GrantFactionUltimates();
            return lines.Count == 0 ? "" : "\n" + string.Join("\n", lines);
        }

        /// <summary>
        /// Old saves: sword4 used to set only the unread flag sect_ultimate, so a hero who researched it gets 真解 now;
        /// then issue anything the current seat / 附庸 already earns (never revoking old 友善-rule manuals). Both are shown on the next 旬.
        /// </summary>
        internal void MigrateT42Arts()
        {
            pendingArtNotices.AddRange(GrantSectUltimate());
            pendingArtNotices.AddRange(GrantFactionUltimates());
        }

        /// <summary>Teaches 崤山十三劍・真解 once to a hero who finished sword4 before T42 but never learned it.</summary>
        internal IEnumerable<string> GrantSectUltimate()
        {
            if (RouteFlag("sect_ultimate") <= 0 && !HasTech("sword4")) yield break;
            SetValue(ref Story.flags, "sect_ultimate", 1, false);
            string learned = RecordArt(SectUltimateArt);
            if (learned.Length > 0)
                yield return $"鎮派絕學：「崤山劍經全本」已研習功成{learned}。";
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
