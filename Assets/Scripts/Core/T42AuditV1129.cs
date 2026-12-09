#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T42 audit: new SS arts for 拳掌 / 暗器 / 輕功 and the 音律 B-A-S-SS line, with real obtain paths
    /// (寶物秘境、山道巡訪、斷崖古洞). Entry: Wuxia.T42AuditV1129.Run (muted batch, m2_unity.ps1 -Mode setup).
    /// </summary>
    public static class T42AuditV1129
    {
        private const string Hero = GameState.HeroId;

        /// <summary>(art, tier, category, slot, move power, qi, status, group, obtain treasure or road event).</summary>
        internal static readonly (string id, string tier, string category, string slot, float power, int qi, string status,
            bool all, string source)[] NewArts =
        {
            ("jiuyao_luoxing", "SS", "fist", "skill", 1.9f, 28, "sunder", false, "tr_linyu_star"),
            ("liuguang_xingyu", "SS", "hidden", "ultimate", 1.42f, 50, "poison", true, "tr_mogan_meteor"),
            ("xinghe_tayue", "SS", "qinggong", "skill", 1.9f, 28, "slow", false, "tr_yishan_cloud"),
            ("pingsha_luoyan", "B", "music", "skill", 1.55f, 24, "confuse", false, "road_qin_elder"),
            ("xiaoxiang_shuiyun", "A", "music", "ultimate", 1.24f, 48, "shatter", true, "tr_tanzhou_xiaoxiang"),
            ("nichang_yuyi", "S", "music", "ultimate", 1.32f, 50, "confuse", true, "tr_changan_liyuan"),
            ("juntian_guangyue", "SS", "music", "ultimate", 1.36f, 50, "madness", true, "tr_longzhong_qin"),
        };

        public static void Run()
        {
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(1142);
                var data = GameData.Load();
                NewArtsAndMoves();
                ObtainPaths(data);
                CavePool(data);
                FactionUltimates(data);
                SectUltimate(data);
                Debug.Log("T42 PASS");
            }
            catch (Exception error)
            {
                Debug.LogError($"T42 FAIL: {error.Message}");
                throw;
            }
            finally
            {
                UnityEngine.Random.state = random;
            }
        }

        private static void NewArtsAndMoves()
        {
            var catalog = new BattleCatalog();
            foreach (var entry in NewArts)
            {
                var art = MartialArts.Find(entry.id);
                Check(art != null && art.tier == entry.tier && art.category == entry.category && art.slot == entry.slot &&
                    art.Combat && art.move == "mv_" + entry.id && !string.IsNullOrEmpty(art.desc) && !string.IsNullOrEmpty(art.how),
                    $"{entry.id} exists as {entry.tier} {entry.category}");
                Check(catalog.Skills.TryGetValue(art.move, out var move) && Mathf.Approximately(move.power, entry.power) &&
                    move.qi == entry.qi && move.status == entry.status && move.all == entry.all && move.label == art.name &&
                    catalog.Statuses.ContainsKey(move.status),
                    $"{art.name} move {entry.power}/{entry.qi} {entry.status}{(entry.all ? " 群體" : " 單體")}");
                Check((art.techniques ?? Array.Empty<string>()).All(catalog.Skills.ContainsKey), $"{art.name} variants exist");
                Check(MartialArts.All.Count(other => other.name == art.name) == 1 &&
                    catalog.Skills.Values.Count(skill => skill.label == art.name) == 1 &&
                    SkillMoveCatalog.MovesFor(art.category).All(def => def.label != art.name), $"{art.name} name is unique");
            }
            // SS 拳掌 / 輕功 follow their category's single-target S arts with a modest bump; SS 暗器 matches the SS group band.
            Check(Power(catalog, "jiuyao_luoxing") > Power(catalog, "yinglong_zhang") && Power(catalog, "jiuyao_luoxing") <= 1.92f &&
                Power(catalog, "xinghe_tayue") > Power(catalog, "tiyun_zong") && Power(catalog, "xinghe_tayue") <= 1.92f &&
                Mathf.Approximately(Power(catalog, "liuguang_xingyu"), Power(catalog, "wuming_gujian")),
                "SS 拳掌 / 輕功 / 暗器 stay inside the existing S–SS band");

            var music = MartialArts.All.Where(art => art.category == "music").ToArray();
            Check(new[] { "A", "S", "SS" }.All(tier => music.Any(art => art.tier == tier)) &&
                music.Any(art => art.tier is "B" or "C"), "音律 line has C/B, A, S and SS arts");
            var musicMoves = music.Select(art => catalog.Skills[art.move]).ToArray();
            Check(musicMoves.Count(move => move.all) >= 3 && musicMoves.All(move => move.inner) &&
                new[] { "confuse", "madness", "shatter" }.All(status => musicMoves.Any(move => move.status == status)) &&
                musicMoves.Select(move => move.status).Distinct().Count() >= 3,
                "音律 arts are mostly group, inner, and spread 混亂 / 瘋狂 / 破甲 across the line");
            Check(Power(catalog, "juntian_guangyue") < Power(catalog, "chunyang_wuji") &&
                Power(catalog, "juntian_guangyue") < Power(catalog, "wuming_gujian") &&
                Power(catalog, "nichang_yuyi") < Power(catalog, "qianshou_biao") &&
                Power(catalog, "xiaoxiang_shuiyun") < Power(catalog, "jianqi_huntuo") &&
                Power(catalog, "pingsha_luoyan") < Power(catalog, "qingping"),
                "音律 SS / S / A / B power sits just below the matching 內功 / general band");
            Check(catalog.IsInner(catalog.Skills["mv_juntian_guangyue"]) || catalog.Skills["mv_juntian_guangyue"].inner,
                "音律 arts strike with inner force");
            var hero = new GameState(GameData.Load());
            hero.Protagonist.arts = new[] { "juntian_guangyue", "jiuyao_luoxing" };
            var picked = MartialArts.Moves(hero.ProtagonistArts, "music", catalog.Skills.ContainsKey);
            Check(picked.TryGetValue("ultimate", out string ultimate) && ultimate == "mv_juntian_guangyue" &&
                picked.TryGetValue("skill", out string skill) && skill == "mv_jiuyao_luoxing", "known new arts fill battle slots");
        }

        private static float Power(BattleCatalog catalog, string art) => catalog.Skills[MartialArts.Find(art).move].power;

        private static void ObtainPaths(GameData data)
        {
            foreach (var entry in NewArts)
            {
                var state = new GameState(data);
                string key = GameState.StoredManualPrefix + entry.id;
                int before = LegacySystem.GetInventory(state.Story, key);
                if (entry.source.StartsWith("tr_", StringComparison.Ordinal))
                {
                    var site = RealmContent.Treasure(entry.source);
                    Check(site != null && site.treasureType == "manual" && site.stages.Length > 0 &&
                        WorldMapData.Load().Nodes.ContainsKey(site.node) &&
                        RealmContent.Data.treasures.Count(other => other.node == site.node) == 1 &&
                        site.rewards.Count(effect => effect.key == "art" && effect.@ref == entry.id) == 1 &&
                        (entry.tier != "SS" || site.Guarded), $"{entry.source} sits alone on an existing node and rewards {entry.id}");
                    Check(state.TreasureBlock(site) == null || state.TreasureBlock(site) != "秘寶已經取走。", $"{site.name} starts open");
                    var lines = state.ClaimTreasure(site, attributeRoll: _ => 0);
                    Check(lines.Any(line => line.Contains(MartialArts.Find(entry.id).name)) && state.TreasureClaimed(site.id) &&
                        state.TreasureBlock(site) == "秘寶已經取走。", $"{site.name} claim stores the manual once");
                }
                else
                {
                    var road = RealmContent.Data.roadEvents.Single(value => value.id == entry.source);
                    Check(road.weight > 0 && road.choices.All(choice => choice.successEffects.Any(effect =>
                        effect.key == "art" && effect.@ref == entry.id)), $"{road.title} choices both teach {entry.id}");
                    state.ResolveRoad(road.choices[0], true);
                    var failed = new GameState(data);
                    failed.ResolveRoad(road.choices[0], false);
                    Check(LegacySystem.GetInventory(failed.Story, key) == 0, $"{road.title} failure gives no manual");
                }
                Check(LegacySystem.GetInventory(state.Story, key) == before + 1 && !state.KnowsArt(entry.id),
                    $"{entry.id} manual waits in the warehouse");
                var art = MartialArts.Find(entry.id);
                string rank = GameState.ManualRequiredRank(art.tier) ?? "E";
                var readerLine = state.MemberLines(Hero).FirstOrDefault(line => line.id == art.category);
                if (readerLine != null) readerLine.rank = readerLine.cap = rank;
                Check(state.AssignStoredManual(Hero, entry.id).Contains("習得《") && state.KnowsArt(entry.id) &&
                    LegacySystem.GetInventory(state.Story, key) == before, $"{entry.id} manual assigns to the hero");
                var disciple = state.Disciples.FirstOrDefault(member => !state.IsGuestOfficer(member.id));
                if (disciple != null)
                {
                    var line = state.MemberLines(disciple.id).FirstOrDefault(value => value.id == art.category);
                    if (line != null) line.rank = line.cap = rank;
                    state.StoreRealmManual(entry.id);
                    Check(state.AssignStoredManual(disciple.id, entry.id).Contains("習得《") &&
                        state.ArtsOf(disciple).Any(art => art.id == entry.id), $"{entry.id} manual also assigns to a disciple");
                }
            }
            Check(RealmContent.Data.treasures.Select(site => site.id).Distinct().Count() == RealmContent.Data.treasures.Length &&
                RealmContent.Data.treasures.All(site => RealmContent.Scene(site.scene) != null &&
                    RealmContent.Data.scenes.Any(scene => scene.id == site.scene)), "every treasure has a unique id and a scene entry");
        }

        private static void CavePool(GameData data)
        {
            var entry = RankSystem.Catalog.breakthroughs.Single(value => value.id == GameState.PatrolBreakthrough);
            var pool = GameState.BreakthroughArtPool(entry);
            var newSs = NewArts.Where(art => art.tier == "SS").Select(art => art.id).ToArray();
            Check(newSs.All(id => pool.Any(art => art.id == id)) && pool.Length == entry.artPool.Length && pool.Length == 15 /* T45: + 破軍斬月刀 */ &&
                pool.Any(art => art.id == "wuming_gujian") && new[] { "fist", "hidden", "qinggong", "music" }
                    .All(category => pool.Any(art => art.category == category && art.tier == "SS")),
                "斷崖古洞 pool keeps its 10 arts and adds every new SS");
            var state = new GameState(data);
            state.Protagonist.arts = pool.Where(art => !newSs.Contains(art.id)).Select(art => art.id).ToArray();
            string drawn = state.BreakthroughArt(entry);
            Check(newSs.Contains(drawn), "with the old pool known, the cave draws a new SS");
        }

        /// <summary>(faction, seat, SS 鎮派絕學, the other authored martialArts) — T42B conquest issues both, 附庸 only the SS.</summary>
        internal static readonly (string faction, string seat, string[] arts, string[] rest)[] FactionSs =
        {
            ("huayue", "huashan", new[] { "art_3a375b88" }, new[] { "art_2b82df15", "zifu_xuanyuan" }),
            ("shaolin", "songshan", new[] { "art_dc7742b0", "art_13bfabcf" }, new[] { "luohan_quan" }),
            ("wulong", "wudang", new[] { "art_d3c1ef15" }, new[] { "art_c5721511" }),
            ("yeyu", "luoyang", new[] { "art_54eded59" }, new[] { "art_b388822f" }),
            ("tianshan_jian", "tianshan", new[] { "sect_tianshan_jian_zhemei" }, new[] { "sect_tianshan_jian_changfeng", "sect_tianshan_jian_xuanbing" }),
            ("xiyu_huotan", "gaochang", new[] { "sect_xiyu_huotan_lundao" }, new[] { "sect_xiyu_huotan_lieyan", "sect_xiyu_huotan_tahuo" }),
            ("kunlun_guan", "yutian", new[] { "sect_kunlun_guan_qixing" }, new[] { "sect_kunlun_guan_peiyuan" }),
            ("yinshan_lang", "yinshan", new[] { "sect_yinshan_lang_wandao" }, new[] { "sect_yinshan_lang_tieqi", "sect_yinshan_lang_shuofeng" }),
            ("mobei_ying", "chanyu", new[] { "sect_mobei_ying_yingzhua" }, new[] { "sect_mobei_ying_changgong" }),
            ("youyan_tie", "youzhou", new[] { "sect_youyan_tie_zhongjian" }, new[] { "sect_youyan_tie_tiebushan" }),
            ("jinyang_biao", "taiyuan", new[] { "sect_jinyang_biao_hubiao" }, new[] { "sect_jinyang_biao_kaishan" }),
            ("bianliang_bang", "bianzhou", new[] { "sect_bianliang_bang_diangao" }, new[] { "sect_bianliang_bang_qinna" }),
            ("shuzhong_tang", "chengdu", new[] { "sect_shuzhong_tang_tougu" }, new[] { "sect_shuzhong_tang_qianji", "sect_shuzhong_tang_huadu" }),
            ("lingnan_gu", "taihe", new[] { "sect_lingnan_gu_zhuye" }, new[] { "sect_lingnan_gu_bidu" }),
        };

        private static readonly string[] EveryFactionArt = FactionSs.SelectMany(e => e.arts.Concat(e.rest)).ToArray();

        /// <summary>A bare state homed at 崤山 (a bare GameState falls back to the first sect node, 華山).</summary>
        private static GameState Home(GameData data, string node = "xiaoshan")
        {
            var state = new GameState(data);
            state.Story.mapNode = node;
            state.RegisterHomeTerritory();
            return state;
        }

        /// <summary>A 崤山 state with every listed faction's attitude pulled to 0 (attitude no longer matters, but stays explicit).</summary>
        private static GameState Neutral(GameData data)
        {
            var state = Home(data);
            foreach (var (faction, _) in GameState.FactionUltimates())
                state.ShiftAttitude(faction, -state.Attitude(faction));
            return state;
        }

        private static int Manual(GameState state, string art) =>
            LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + art);

        private static void SetAttitude(GameState state, MapFaction faction, int value) =>
            state.ShiftAttitude(faction, value - state.Attitude(faction));

        private static bool ArtLine(string line) => line.StartsWith("鎮派絕學：") || line.StartsWith("門派武學：");

        private static void Hold(GameState state, string node) =>
            state.Story.heldNodes = (state.Story.heldNodes ?? Array.Empty<string>()).Append(node).ToArray();

        private static void Drop(GameState state, string node) =>
            state.Story.heldNodes = (state.Story.heldNodes ?? Array.Empty<string>()).Where(id => id != node).ToArray();

        private static bool NoneOf(GameState state, (string faction, string seat, string[] arts, string[] rest) entry) =>
            entry.arts.Concat(entry.rest).All(art => Manual(state, art) == 0 && !state.FactionUltimateIssued(art));

        private static void FactionUltimates(GameData data)
        {
            var sets = GameState.FactionArtSets().ToDictionary(entry => entry.faction.id);
            Check(FactionSs.Length == sets.Count && FactionSs.All(entry => sets.TryGetValue(entry.faction, out var set) &&
                    set.faction.seat == entry.seat && set.ss.Select(art => art.id).SequenceEqual(entry.arts) &&
                    set.all.Select(art => art.id).OrderBy(id => id).SequenceEqual(entry.arts.Concat(entry.rest).OrderBy(id => id)) &&
                    set.all.Length == (set.faction.martialArts ?? Array.Empty<string>()).Length),
                "the fourteen obtainable factions with an SS 鎮派絕學, their seats, SS arts and full live martialArts lists");
            Check(MartialArts.All.Where(art => art.source == "faction" && art.tier == "SS").All(art =>
                GameState.IsMinorPowerArt(art.id) || sets.Values.Any(entry => entry.ss.Contains(art))), "every eligible faction SS art has a path");
            MapFaction F(string id) => sets[id].faction;
            var huayue = FactionSs.Single(e => e.faction == "huayue");
            var shaolin = FactionSs.Single(e => e.faction == "shaolin");

            // New game / first 旬: 少林 and 華嶽 start 友善 (+50) but issue nothing.
            var fresh = Home(data);
            Check(fresh.Attitude(F("shaolin")) >= 25 && fresh.Attitude(F("huayue")) >= 25, "fixture: 少林 / 華嶽 begin 友善");
            Check(fresh.GrantFactionUltimates().Count == 0, "a new game issues nothing at start");
            var first = fresh.EndMonth();
            Check(!first.Lines.Any(ArtLine) && NoneOf(fresh, shaolin) && NoneOf(fresh, huayue) &&
                EveryFactionArt.All(art => Manual(fresh, art) == 0),
                "the first 旬 issues no 少林棍法 / 達摩禪定功 / 伏虎羅漢拳 / 太華十九式 / 蓮花峰掌 / 紫府玄元功 for 友善 alone");

            // Attitude 25..100, 共同防禦, 結義 and 懾服 alone: nothing.
            var state = Neutral(data);
            foreach (int value in new[] { 25, 50, 75, 100 })
            {
                foreach (var entry in FactionSs) SetAttitude(state, F(entry.faction), value);
                Check(state.GrantFactionUltimates().Count == 0 && EveryFactionArt.All(art => Manual(state, art) == 0),
                    $"attitude {value} ({Diplomacy.AttitudeLabel(value)}) issues nothing");
            }
            foreach (int bit in new[] { Diplomacy.Pact, Diplomacy.Alliance, Diplomacy.Awed, Diplomacy.Trade })
            {
                foreach (var entry in FactionSs) state.Tie(entry.faction, true).status |= bit;
                Check(state.GrantFactionUltimates().Count == 0 && EveryFactionArt.All(art => Manual(state, art) == 0),
                    $"{Diplomacy.TieNames(bit)} issues nothing");
            }
            var diplo = Neutral(data);
            var pact = Diplomacy.Data.actions.Single(action => action.id == "pact");
            Check(!diplo.DiploResolve(pact, F("yeyu"), new TalkModifiers(), 1f, true).Contains("霜鍔短劍") &&
                Manual(diplo, "art_54eded59") == 0, "a successful 共同防禦 no longer issues 霜鍔短劍");

            // 附庸 alone (low attitude): SS only.
            var vassal = Neutral(data);
            SetAttitude(vassal, F("shaolin"), -40);
            vassal.Tie("shaolin", true).status |= Diplomacy.Vassal;
            var lines = vassal.GrantFactionUltimates();
            Check(lines.Count == 1 && lines[0].Contains("附庸") && lines[0].Contains("少林棍法") && lines[0].Contains("達摩禪定功") &&
                !lines[0].Contains("伏虎羅漢拳") && shaolin.arts.All(art => Manual(vassal, art) == 1) &&
                shaolin.rest.All(art => Manual(vassal, art) == 0 && !vassal.FactionUltimateIssued(art)),
                "少林 附庸 issues only the two SS (not 伏虎羅漢拳) " + string.Join(" / ", lines));
            Check(vassal.GrantFactionUltimates().Count == 0 && shaolin.arts.All(art => Manual(vassal, art) == 1), "附庸 does not repeat");
            var plea = Neutral(data);
            var vassalAction = Diplomacy.Data.actions.Single(action => action.id == "vassal");
            string reply = plea.DiploResolve(vassalAction, F("wulong"), new TalkModifiers(), 1f, true);
            Check(reply.Contains("玄武劍") && Manual(plea, "art_d3c1ef15") == 1 && Manual(plea, "art_c5721511") == 0,
                "a successful 收為附庸 reports 玄武劍 at once (SS only)");

            // 附庸 first, then take the seat: the remaining non-SS art is issued once, SS not repeated.
            Hold(vassal, "songshan");
            lines = vassal.GrantFactionUltimates();
            Check(lines.Count == 1 && lines[0].Contains("伏虎羅漢拳") && !lines[0].Contains("少林棍法") &&
                shaolin.arts.Concat(shaolin.rest).All(art => Manual(vassal, art) == 1), "附庸 then 嵩山 adds only 伏虎羅漢拳");
            // Breaking 附庸 and losing the seat revokes nothing.
            vassal.Tie("shaolin").status &= ~Diplomacy.Vassal;
            Drop(vassal, "songshan");
            Check(vassal.GrantFactionUltimates().Count == 0 && shaolin.arts.Concat(shaolin.rest).All(art =>
                Manual(vassal, art) == 1 && vassal.FactionUltimateIssued(art)), "breaking 附庸 / losing 嵩山 revokes nothing");

            // Conquest: 少林 seat issues all three at once; a second capture is skipped.
            var conquest = Neutral(data);
            Hold(conquest, "songshan");
            lines = conquest.GrantFactionUltimates();
            Check(lines.Count == 1 && new[] { "少林棍法", "達摩禪定功", "伏虎羅漢拳" }.All(name => lines[0].Contains(name)) &&
                shaolin.arts.Concat(shaolin.rest).All(art => Manual(conquest, art) == 1 && !conquest.KnowsArt(art)),
                "taking 嵩山 stores all three 少林 manuals (not auto-learned)");
            Hold(conquest, "huashan");
            string news = conquest.FactionUltimateNews();
            Check(new[] { "太華十九式", "蓮花峰掌", "紫府玄元功", "華山" }.All(name => news.Contains(name)) &&
                huayue.arts.Concat(huayue.rest).All(art => Manual(conquest, art) == 1), "taking 華山 stores the full 華嶽 set");
            Check(conquest.FactionUltimateNews() == "", "holding the seats issues nothing more");
            Drop(conquest, "huashan");
            Hold(conquest, "huashan");
            Check(conquest.GrantFactionUltimates().Count == 0 && huayue.arts.Concat(huayue.rest).All(art => Manual(conquest, art) == 1),
                "a second capture of 華山 does not duplicate");
            foreach (var line in conquest.Protagonist.lines) line.rank = line.cap = "S";
            Check(conquest.AssignStoredManual(Hero, "art_3a375b88").Contains("習得《太華十九式》") && conquest.KnowsArt("art_3a375b88"),
                "the issued manual teaches the 掌門 through the existing assignment");
            // Every conquest grants exactly its own full set.
            foreach (var entry in FactionSs)
            {
                var one = Neutral(data);
                Hold(one, entry.seat);
                one.GrantFactionUltimates();
                Check(entry.arts.Concat(entry.rest).All(art => Manual(one, art) == 1) &&
                    FactionSs.Where(e => e.faction != entry.faction).All(e => NoneOf(one, e)), $"{entry.faction} conquest issues exactly its set");
            }
            // An art the 掌門 already knows is flagged without a manual.
            var known = Neutral(data);
            known.Protagonist.arts = (known.Protagonist.arts ?? Array.Empty<string>()).Append("art_3a375b88").ToArray();
            Hold(known, "huashan");
            known.GrantFactionUltimates();
            Check(Manual(known, "art_3a375b88") == 0 && known.FactionUltimateIssued("art_3a375b88") && Manual(known, "art_2b82df15") == 1,
                "an art the 掌門 already knows is skipped");

            // 併入: the merge puts the seat in heldNodes → full set; 已併入 without the seat → SS only.
            var merged = Neutral(data);
            merged.Tie("wulong", true).status |= Diplomacy.Merged;
            lines = merged.GrantFactionUltimates();
            Check(lines.Count == 1 && lines[0].Contains("併入") && Manual(merged, "art_d3c1ef15") == 1 && Manual(merged, "art_c5721511") == 0,
                "已併入 without the seat issues SS only");
            Hold(merged, "wudang");
            merged.GrantFactionUltimates();
            Check(Manual(merged, "art_c5721511") == 1 && Manual(merged, "art_d3c1ef15") == 1, "併入 with the seat completes the set");

            // StartNode at 華山 / 洛陽 is not a captured seat.
            foreach (var (node, faction) in new[] { ("huashan", "huayue"), ("luoyang", "yeyu") })
            {
                var exile = Neutral(data);
                exile.Story.mapNode = node;
                exile.RegisterHomeTerritory();
                Check(exile.HoldsNode(node) && exile.GrantFactionUltimates().Count == 0 && NoneOf(exile, FactionSs.Single(e => e.faction == faction)),
                    $"a home at {node} does not issue {faction} arts");
            }

            // UI text distinguishes the two rewards and reports progress.
            var ui = Neutral(data);
            string rule = ui.FactionArtsUnlockText(F("shaolin"));
            Check(rule.Contains("嵩山") && rule.Contains("全部武學") && rule.Contains("附庸") && rule.Contains("僅鎮派絕學") && !rule.Contains("友善"),
                "unlock text: seat → full set, 附庸 → SS only " + rule);
            Check(conquest.FactionArtsUnlockText(F("shaolin")) == "秘笈已盡數入庫" &&
                vassal.FactionArtsUnlockText(WorldMapData.Load().Factions.First(f => f.id == "tubo")) == null && ui.FactionArtsUnlockText(WorldMapData.Load().Factions.First(f => f.id == "funiu")) == null, "unlock text status");

            // 旬 settlement reports a newly earned set once.
            var monthly = Neutral(data);
            monthly.Tie("yeyu", true).status |= Diplomacy.Vassal;
            Check(monthly.EndMonth().Lines.Any(line => line.Contains("霜鍔短劍")) && Manual(monthly, "art_54eded59") == 1 &&
                Manual(monthly, "art_b388822f") == 0 && !monthly.EndMonth().Lines.Any(line => line.Contains("霜鍔短劍")),
                "旬 settlement reports a newly earned 附庸 art once");

            // Old save under the former 友善 rule: SS flags + manuals, no 附庸, seats not held → kept, nothing added;
            // a later 嵩山 conquest still adds 伏虎羅漢拳 once.
            var legacy = Neutral(data);
            foreach (string art in huayue.arts.Concat(shaolin.arts))
            {
                legacy.Story.flags = (legacy.Story.flags ?? Array.Empty<StoryValue>())
                    .Append(new StoryValue { id = GameState.FactionUltimateFlag + art, value = 1 }).ToArray();
                legacy.StoreRealmManual(art);
            }
            string path = System.IO.Path.Combine(Application.temporaryCachePath, "t42b_legacy_save.json");
            try
            {
                Check(legacy.Save(path), "legacy fixture saved");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && huayue.arts.Concat(shaolin.arts).All(art => Manual(loaded, art) == 1 && loaded.FactionUltimateIssued(art)) &&
                    huayue.rest.Concat(shaolin.rest).All(art => Manual(loaded, art) == 0), "old 友善-rule manuals and flags survive load");
                Check(!loaded.EndMonth().Lines.Any(ArtLine) &&
                    huayue.arts.Concat(shaolin.arts).All(art => Manual(loaded, art) == 1), "the next 旬 neither revokes nor adds");
                Hold(loaded, "songshan");
                lines = loaded.GrantFactionUltimates();
                Check(lines.Count == 1 && lines[0].Contains("伏虎羅漢拳") && !lines[0].Contains("少林棍法") &&
                    Manual(loaded, "luohan_quan") == 1 && shaolin.arts.All(art => Manual(loaded, art) == 1),
                    "old save conquering 嵩山 later adds only 伏虎羅漢拳");
            }
            finally
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
            // Old save already holding 華山 (no flags): the conquest set is issued once on load.
            var held = Neutral(data);
            Hold(held, "huashan");
            try
            {
                Check(held.Save(path), "held fixture saved");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && huayue.arts.Concat(huayue.rest).All(art => Manual(loaded, art) == 1),
                    "old save holding 華山 receives the full 華嶽 set on load");
                Check(loaded.EndMonth().Lines.Any(line => line.Contains("太華十九式")) && Manual(loaded, "art_3a375b88") == 1,
                    "the load grant is reported on the next settlement, still once");
                Check(loaded.Save(path) && GameState.LoadSave(data, path) is { } again && Manual(again, "art_3a375b88") == 1 &&
                    again.EndMonth().Lines.All(line => !line.Contains("太華十九式")), "reloading does not issue it again");
            }
            finally
            {
                if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
            }
        }

        private static void SectUltimate(GameData data)
        {
            const string art = GameState.SectUltimateArt;
            var node = GameState.Tech("sword4");
            var trueArt = MartialArts.Find(art);
            Check(node != null && trueArt != null && trueArt.tier == "SS" && trueArt.category == "sword" &&
                RankSystem.Catalog.breakthroughs.Single(entry => entry.id == "mentor_master_return").art == art &&
                GameState.TechEffectText(node, null).Contains(trueArt.name), "sword4 names 崤山十三劍・真解 as its 鎮派絕學");

            // Research completes through the normal 旬 tick: flag set and 真解 recorded (RecordArt, caps unchanged by it).
            var state = Home(data);
            Check(!state.KnowsArt(art), "fixture hero does not know 真解");
            state.Story.researchPb = new ResearchPb { techId = "sword4", xunLeft = 1, totalXun = 12 };
            var caps = state.Protagonist.lines.Where(line => RankSystem.IsCombat(line.id)).Select(line => RankSystem.Index(line.cap)).ToArray();
            var report = new MonthlyReport();
            state.TickResearch(report);
            Check(state.HasTech("sword4") && state.RouteFlag("sect_ultimate") == 1 && state.KnowsArt(art) &&
                report.Lines.Any(line => line.Contains("習得《崤山十三劍・真解》")) &&
                state.Protagonist.lines.Where(line => RankSystem.IsCombat(line.id)).Select(line => RankSystem.Index(line.cap))
                    .Zip(caps, (after, before) => after - before).All(delta => delta is 0 or 1),
                "completing sword4 sets sect_ultimate and teaches 真解");
            Check(state.CompleteResearch(node, null) == "" && state.Protagonist.arts.Count(id => id == art) == 1,
                "a second completion is safe and does not duplicate the art");

            var mentorFirst = Home(data);
            mentorFirst.Protagonist.arts = (mentorFirst.Protagonist.arts ?? Array.Empty<string>()).Append(art).ToArray();
            Check(mentorFirst.CompleteResearch(node, null) == "" && mentorFirst.RouteFlag("sect_ultimate") == 1 &&
                mentorFirst.Protagonist.arts.Count(id => id == art) == 1, "sword4 after 師父歸來 skips the known art");

            // Old saves: the dead flag (or the tech) without the art gets 真解 on load, once.
            foreach (string flag in new[] { "sect_ultimate", "tech_sword4" })
            {
                var legacy = Neutral(data);
                legacy.Story.flags = (legacy.Story.flags ?? Array.Empty<StoryValue>())
                    .Append(new StoryValue { id = flag, value = 1 }).ToArray();
                string path = System.IO.Path.Combine(Application.temporaryCachePath, "t42_sword4_save.json");
                try
                {
                    Check(legacy.Save(path) && !legacy.KnowsArt(art), $"legacy {flag} fixture saved without 真解");
                    var loaded = GameState.LoadSave(data, path);
                    Check(loaded != null && loaded.KnowsArt(art) && loaded.RouteFlag("sect_ultimate") == 1 &&
                        loaded.EndMonth().Lines.Any(line => line.Contains("崤山十三劍・真解")), $"old save with {flag} receives 真解 on load");
                    Check(loaded.Save(path) && GameState.LoadSave(data, path) is { } again &&
                        again.Protagonist.arts.Count(id => id == art) == 1 &&
                        again.EndMonth().Lines.All(line => !line.Contains("崤山十三劍・真解")), $"reloading {flag} does not repeat it");
                }
                finally
                {
                    if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
                }
            }
            var untouched = Neutral(data);
            untouched.MigrateT42Arts();
            Check(!untouched.KnowsArt(art), "saves without sword4 do not get 真解");

            // 師父歸來 still teaches 真解 when sword4 has not.
            var mentor = Home(data);
            var hero = mentor.Protagonist;
            hero.skills = new[] { "qingping" };
            hero.trainingMonths = BalanceV1126c.Martial.seclusionTrainingMonths;
            hero.breakthroughs = new[] { "seclusion_houshan", "duel_milestone_3", "conquest_milestone_10", "manual_xiaoshan_full", "duel_milestone_6" };
            // Same fixture as TalentAuditV1129T: the 旬 settlement in 正月 of the return year.
            typeof(GameState).GetProperty("Year").SetValue(mentor, BalanceV1126c.Martial.masterReturnYear);
            var lines = mentor.EndMonth().Lines;
            Check(mentor.Month == 1 && lines.Any(line => line.Contains("師父歸來") && line.Contains("習得《崤山十三劍・真解》")) &&
                mentor.KnowsArt(art), "師父歸來 still teaches 真解 when sword4 has not");
            Check(mentor.CompleteResearch(node, null) == "" && mentor.Protagonist.arts.Count(id => id == art) == 1,
                "sword4 after 師父歸來 completes without a duplicate");
        }

        private static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Debug.Log($"T42 CHECK: {label}");
        }
    }
}
#endif
