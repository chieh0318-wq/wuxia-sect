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

        /// <summary>
        /// Each faction with an SS 鎮派絕學: its SS arts and its full authored martialArts set (SS included).
        /// v1168: 諸勢力 (<see cref="MapFaction.IsMinorPower"/>: 朝廷・軍鎮・外族) never issue arts to the player — taking the
        /// city their seat sits in only issues the 江湖 holder's own arts.
        /// </summary>
        internal static IEnumerable<(MapFaction faction, MartialArt[] ss, MartialArt[] all)> FactionArtSets() =>
            WorldMapData.Load().Factions
                .Where(faction => !faction.IsMinorPower)
                .Select(faction =>
                {
                    var all = (faction.martialArts ?? Array.Empty<string>()).Select(MartialArts.Find)
                        .Where(art => art != null).Distinct().ToArray();
                    return (faction, ss: all.Where(art => art.source == "faction" && art.tier == "SS" && art.Combat).ToArray(), all);
                })
                .Where(entry => entry.ss.Length > 0);

        private static HashSet<string> minorPowerArts;

        /// <summary>
        /// v1168 (裕傑 12/10 「諸勢力武學永不給玩家」): a 勢力絕學 (source "faction") that only 諸勢力 list in factions.json
        /// (e.g. 安西都護府《大漠陌刀陣》, 吐蕃《鐵甲騎陣》). No source gives it to 本門 — conquest, 附庸, exchange, loot,
        /// realm treasures, rewards, temple pool, duplicate shares. NPCs keep using it; copies old saves already hold stay.
        /// General arts a 諸勢力 also lists (創角冊、秘笈、奇遇 such as 陌刀斬馬式) are not affected.
        /// </summary>
        internal static bool IsMinorPowerArt(string artId)
        {
            if (minorPowerArts == null)
            {
                var factions = WorldMapData.Load().Factions;
                HashSet<string> Listed(bool minor) => factions.Where(f => f.IsMinorPower == minor)
                    .SelectMany(f => f.martialArts ?? Array.Empty<string>()).Select(MartialArts.Find)
                    .Where(art => art != null).Select(art => art.id).ToHashSet();
                var minor = Listed(true);
                minor.ExceptWith(Listed(false));
                minor.RemoveWhere(id => MartialArts.Find(id)?.source != "faction");
                minorPowerArts = minor;
            }
            var found = MartialArts.Find(artId);
            return found != null && minorPowerArts.Contains(found.id);
        }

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
                if (fullSet)
                    lines.AddRange(LootAiCapturedManuals(Realm(faction.id)));
            }
            return lines;
        }

        internal List<string> LootAiCapturedManuals(FactionRealm realm, string onlyNodeId = null)
        {
            var lines = new List<string>();
            if (realm?.capturedManuals == null || realm.capturedManuals.Length == 0) return lines;

            var lootIds = new List<string>();
            if (onlyNodeId == null)
            {
                lootIds.AddRange(realm.capturedManuals.Distinct().Where(id => !IsMinorPowerArt(id)));
            }
            else if (realm.claimedTreasures != null)
            {
                var matchingSites = RealmContent.Data.treasures
                    .Where(s => s != null && s.node == onlyNodeId && realm.claimedTreasures.Contains(s.id)).ToArray();
                foreach (var s in matchingSites)
                {
                    string artId = s.rewards?.FirstOrDefault(e => e?.key == "art" && !string.IsNullOrEmpty(e.@ref))?.@ref;
                    if (!string.IsNullOrEmpty(artId) && realm.capturedManuals.Contains(artId) && !IsMinorPowerArt(artId))
                        lootIds.Add(artId);
                }
            }
            if (lootIds.Count == 0) return lines;

            var lootSet = new HashSet<string>(lootIds);
            realm.capturedManuals = realm.capturedManuals.Where(id => !lootSet.Contains(id)).ToArray();
            if (realm.claimedTreasures != null)
            {
                var keepSites = new List<string>();
                foreach (var sid in realm.claimedTreasures)
                {
                    var site = RealmContent.Treasure(sid);
                    string siteArt = site?.rewards?.FirstOrDefault(e => e?.key == "art")?.@ref;
                    if (site != null && ((onlyNodeId != null && site.node == onlyNodeId) || (!string.IsNullOrEmpty(siteArt) && lootSet.Contains(siteArt))))
                    {
                        SetValue(ref Story.flags, TreasureFlag(site.id), 1, false);
                        SetValue(ref Story.flags, TreasureScoutFlag(site.id), 1, false);
                    }
                    else keepSites.Add(sid);
                }
                realm.claimedTreasures = keepSites.ToArray();
            }

            foreach (string artId in lootIds.Distinct())
            {
                var art = MartialArts.Find(artId);
                if (art == null) continue;
                string msg;
                if (!SectObtainedManual(artId))
                {
                    StoreRealmManual(artId);
                    msg = $"繳獲秘笈：自{NameOf(realm.id)}藏經庫奪得《{art.name}》（{art.tier} 階）秘笈，已收入庫房！";
                }
                else
                    msg = FactionDuplicateXp(art);
                lines.Add(msg);
                pendingArtNotices.Add(msg);
            }
            return lines;
        }

        internal string ManualExchangeBlock(MapFaction faction)
        {
            if (faction == null) return "對象不存在。";
            if (!IsFactionKnown(faction.id)) return "尚未打探此勢力。";
            if (AiTradeableManuals(faction.id).Length == 0) return "對方目前無本門尚未收藏之秘笈可交換。";
            if (Attitude(faction) < 40 && !HasTie(faction.id, Diplomacy.Alliance | Diplomacy.Pact | Diplomacy.Vassal))
                return "須態度達友善（40）以上或結為同盟，方可商議秘笈交換。";
            if (ActionPoints < 1) return "秘笈交換需要 1 點行動力。";
            return null;
        }

        internal int ManualExchangeSilver(MartialArt targetArt, MapFaction faction, bool withTradeManual)
        {
            int baseCost = targetArt?.tier switch
            {
                "SS" => 120,
                "S" => 80,
                _ => 40
            };
            if (!withTradeManual) baseCost *= 3;
            if (faction != null && HasTie(faction.id, Diplomacy.Alliance))
                baseCost = (int)Math.Round(baseCost * 0.7);
            return Math.Max(20, baseCost);
        }

        internal MartialArt[] PlayerExchangeableManualsFor(MartialArt targetArt)
        {
            if (targetArt == null) return Array.Empty<MartialArt>();
            int minTier = Math.Max(0, RankSystem.Index(targetArt.tier) - 1);
            return MartialArts.All
                .Where(a => a != null && a.id != targetArt.id && SectObtainedManual(a.id) && RankSystem.Index(a.tier) >= minTier)
                .OrderBy(a => Math.Abs(RankSystem.Index(a.tier) - RankSystem.Index(targetArt.tier)))
                .ToArray();
        }

        internal string ExchangeAiManual(MapFaction faction, string targetArtId, string offerArtId = null)
        {
            if (ManualExchangeBlock(faction) is string blocked) return blocked;
            var realm = Realm(faction.id);
            var targetArt = MartialArts.Find(targetArtId);
            if (realm?.capturedManuals == null || targetArt == null || !realm.capturedManuals.Contains(targetArtId) ||
                IsMinorPowerArt(targetArtId))
                return "對方庫中已無此秘笈。";
            bool withManual = !string.IsNullOrEmpty(offerArtId);
            if (!withManual && Attitude(faction) < 40 && !HasTie(faction.id, Diplomacy.Alliance))
                return "無對應秘笈互抄時，須態度達友善（40） 以上或結為同盟方可以厚禮拓印。";
            int cost = ManualExchangeSilver(targetArt, faction, withManual);
            if (Silver < cost) return $"銀兩不足（需 {cost} 兩）。";
            if (!TrySpendAp(1, "manual_exchange:" + targetArtId)) return "行動力不足。";
            Pay(new Cost { silver = cost });

            realm.capturedManuals = realm.capturedManuals.Where(id => id != targetArtId).ToArray();
            if (realm.claimedTreasures != null)
            {
                var keep = new List<string>();
                foreach (var sid in realm.claimedTreasures)
                {
                    var site = RealmContent.Treasure(sid);
                    string siteArt = site?.rewards?.FirstOrDefault(e => e?.key == "art")?.@ref;
                    if (site != null && siteArt == targetArtId)
                    {
                        SetValue(ref Story.flags, TreasureFlag(site.id), 1, false);
                        SetValue(ref Story.flags, TreasureScoutFlag(site.id), 1, false);
                    }
                    else keep.Add(sid);
                }
                realm.claimedTreasures = keep.ToArray();
            }

            StoreRealmManual(targetArtId);
            if (withManual)
            {
                AiBreakthroughRoster(faction, raiseCap: false, grantArtId: offerArtId);
                ShiftAttitude(faction, 6);
                string offerName = MartialArts.Find(offerArtId)?.name ?? offerArtId;
                return $"與{faction.Label}友誼切磋，以《{offerName}》抄本並潤筆銀 {cost} 兩換得《{targetArt.name}》（{targetArt.tier} 階）秘笈，已收入庫房！（態度 +6）";
            }
            return $"以厚禮銀 {cost} 兩懇請{faction.Label}許以拓印，順利取得《{targetArt.name}》（{targetArt.tier} 階）秘笈，已收入庫房！";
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
            if (pendingArtNotices.Count > 0)
            {
                lines.AddRange(pendingArtNotices);
                pendingArtNotices.Clear();
            }
            return lines.Count == 0 ? "" : "\n" + string.Join("\n", lines.Distinct());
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
