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
                Check(state.AssignStoredManual(Hero, entry.id).Contains("習得《") && state.KnowsArt(entry.id) &&
                    LegacySystem.GetInventory(state.Story, key) == before, $"{entry.id} manual assigns to the hero");
                var disciple = state.Disciples.FirstOrDefault(member => !state.IsGuestOfficer(member.id));
                if (disciple != null)
                {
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
            Check(newSs.All(id => pool.Any(art => art.id == id)) && pool.Length == entry.artPool.Length && pool.Length == 14 &&
                pool.Any(art => art.id == "wuming_gujian") && new[] { "fist", "hidden", "qinggong", "music" }
                    .All(category => pool.Any(art => art.category == category && art.tier == "SS")),
                "斷崖古洞 pool keeps its 10 arts and adds every new SS");
            var state = new GameState(data);
            state.Protagonist.arts = pool.Where(art => !newSs.Contains(art.id)).Select(art => art.id).ToArray();
            string drawn = state.BreakthroughArt(entry);
            Check(newSs.Contains(drawn), "with the old pool known, the cave draws a new SS");
        }

        internal static readonly (string faction, string seat, string[] arts)[] FactionSs =
        {
            ("huayue", "huashan", new[] { "art_3a375b88" }),
            ("anxi_dhf", "qiuci", new[] { "art_0dd80a42" }),
            ("shaolin", "songshan", new[] { "art_dc7742b0", "art_13bfabcf" }),
            ("wulong", "wudang", new[] { "art_d3c1ef15" }),
            ("yeyu", "luoyang", new[] { "art_54eded59" }),
            ("tubo", "luoxie", new[] { "art_5ddc04c6" }),
        };

        /// <summary>A bare state homed at 崤山 (a bare GameState falls back to the first sect node, 華山).</summary>
        private static GameState Home(GameData data, string node = "xiaoshan")
        {
            var state = new GameState(data);
            state.Story.mapNode = node;
            state.RegisterHomeTerritory();
            return state;
        }

        /// <summary>A state where no faction meets the 鎮派絕學 condition (friendly factions pulled to 0).</summary>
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

        private static void FactionUltimates(GameData data)
        {
            var map = GameState.FactionUltimates().ToDictionary(entry => entry.faction.id);
            Check(map.Values.SelectMany(entry => entry.arts).Select(art => art.id).OrderBy(id => id)
                    .SequenceEqual(FactionSs.SelectMany(entry => entry.arts).OrderBy(id => id)) &&
                FactionSs.All(entry => map[entry.faction].faction.seat == entry.seat &&
                    map[entry.faction].arts.Select(art => art.id).SequenceEqual(entry.arts)),
                "exactly the seven faction SS 鎮派絕學 are covered, by seat");
            Check(MartialArts.All.Where(art => art.source == "faction" && art.tier == "SS").All(art =>
                map.Values.Any(entry => entry.arts.Contains(art))), "no faction SS art is left without a path");
            MapFaction F(string id) => map[id].faction;

            var state = Neutral(data);
            var none = state.GrantFactionUltimates();
            Check(none.Count == 0 && FactionSs.SelectMany(e => e.arts).All(art => Manual(state, art) == 0),
                "nothing is issued while no seat, 友善 or tie holds " + string.Join(" / ", none));

            // Seat: taking 華山 issues 太華十九式 once; losing it revokes nothing; retaking does not duplicate.
            state.Story.heldNodes = (state.Story.heldNodes ?? Array.Empty<string>()).Append("huashan").ToArray();
            string news = state.FactionUltimateNews();
            Check(news.Contains("太華十九式") && news.Contains("華山") && Manual(state, "art_3a375b88") == 1 &&
                !state.KnowsArt("art_3a375b88") && FactionSs.Where(e => e.faction != "huayue").SelectMany(e => e.arts)
                    .All(art => Manual(state, art) == 0), "taking 華山 stores 太華十九式 as a warehouse manual (not auto-learned)");
            Check(state.FactionUltimateNews() == "" && Manual(state, "art_3a375b88") == 1, "holding 華山 does not issue it again");
            state.Story.heldNodes = state.Story.heldNodes.Where(id => id != "huashan").ToArray();
            SetAttitude(state, F("huayue"), -60);
            Check(state.GrantFactionUltimates().Count == 0 && Manual(state, "art_3a375b88") == 1 &&
                state.FactionUltimateIssued("art_3a375b88"), "losing the seat and the friendship revokes nothing");
            state.Story.heldNodes = state.Story.heldNodes.Append("huashan").ToArray();
            Check(state.GrantFactionUltimates().Count == 0 && Manual(state, "art_3a375b88") == 1, "a second capture does not duplicate");
            Check(state.AssignStoredManual(Hero, "art_3a375b88").Contains("習得《太華十九式》") && state.KnowsArt("art_3a375b88"),
                "the issued manual teaches the 掌門 through the existing assignment");

            // Attitude: 24 does not, 25 does (武當 玄武劍).
            SetAttitude(state, F("wulong"), 24);
            Check(state.GrantFactionUltimates().Count == 0 && Manual(state, "art_d3c1ef15") == 0, "attitude 24 does not issue");
            SetAttitude(state, F("wulong"), 25);
            var lines = state.GrantFactionUltimates();
            Check(lines.Count == 1 && lines[0].Contains("玄武劍") && lines[0].Contains("友善") && Manual(state, "art_d3c1ef15") == 1,
                "attitude 25 (友善) issues 玄武劍");

            // Ties: 共同防禦 or 結義 issue even when the attitude is low.
            SetAttitude(state, F("yeyu"), -40);
            state.Tie("yeyu", true).status |= Diplomacy.Pact;
            lines = state.GrantFactionUltimates();
            Check(lines.Count == 1 && lines[0].Contains("霜鍔短劍") && lines[0].Contains("共同防禦") && Manual(state, "art_54eded59") == 1,
                "共同防禦 issues 霜鍔短劍 despite low attitude");
            SetAttitude(state, F("anxi_dhf"), -10);
            state.Tie("anxi_dhf", true).status |= Diplomacy.Alliance;
            lines = state.GrantFactionUltimates();
            Check(lines.Count == 1 && lines[0].Contains("大漠陌刀陣") && Manual(state, "art_0dd80a42") == 1, "結義 issues 大漠陌刀陣");

            // 少林 issues both SS at once.
            state.Story.heldNodes = state.Story.heldNodes.Append("songshan").ToArray();
            lines = state.GrantFactionUltimates();
            Check(lines.Count == 1 && lines[0].Contains("少林棍法") && lines[0].Contains("達摩禪定功") &&
                Manual(state, "art_dc7742b0") == 1 && Manual(state, "art_13bfabcf") == 1, "少林 issues both SS arts");

            // Already known: flagged, no manual.
            state.Protagonist.arts = (state.Protagonist.arts ?? Array.Empty<string>()).Append("art_5ddc04c6").ToArray();
            SetAttitude(state, F("tubo"), 30);
            Check(state.GrantFactionUltimates().Count == 0 && Manual(state, "art_5ddc04c6") == 0 &&
                state.FactionUltimateIssued("art_5ddc04c6"), "an art the 掌門 already knows is skipped");
            Check(FactionSs.SelectMany(e => e.arts).All(art => Manual(state, art) <= 1), "every manual issued at most once");

            // Hooks: 旬 settlement, diplomacy resolution and a fresh new game.
            var monthly = Neutral(data);
            SetAttitude(monthly, F("wulong"), 40);
            Check(monthly.EndMonth().Lines.Any(line => line.Contains("玄武劍")) && Manual(monthly, "art_d3c1ef15") == 1 &&
                !monthly.EndMonth().Lines.Any(line => line.Contains("玄武劍")), "旬 settlement reports a newly earned art once");
            var diplo = Neutral(data);
            var pact = Diplomacy.Data.actions.Single(action => action.id == "pact");
            string reply = diplo.DiploResolve(pact, F("yeyu"), new TalkModifiers(), 1f, true);
            Check(reply.Contains("霜鍔短劍") && Manual(diplo, "art_54eded59") == 1, "a successful 共同防禦 reports the manual at once");
            var fresh = Home(data);
            var opening = fresh.GrantFactionUltimates();
            Check(opening.Any(line => line.Contains("少林棍法")) && opening.Any(line => line.Contains("太華十九式")) &&
                !opening.Any(line => line.Contains("玄武劍")), "a new game: authored 友善 少林 / 華嶽 open at the first settlement");
            var exile = Neutral(data);
            exile.Story.mapNode = "luoyang";
            exile.RegisterHomeTerritory();
            Check(exile.HoldsNode("luoyang") && exile.GrantFactionUltimates().Count == 0 && Manual(exile, "art_54eded59") == 0,
                "an exile home at 洛陽 is not a captured 夜雨樓 seat");

            // Old save: seat already held, flag unset → issued once on load, shown on the next settlement.
            var legacy = Neutral(data);
            legacy.Story.heldNodes = (legacy.Story.heldNodes ?? Array.Empty<string>()).Append("huashan").ToArray();
            string path = System.IO.Path.Combine(Application.temporaryCachePath, "t42_legacy_save.json");
            try
            {
                Check(legacy.Save(path), "legacy fixture saved");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && Manual(loaded, "art_3a375b88") == 1 && loaded.FactionUltimateIssued("art_3a375b88"),
                    "old save holding 華山 receives 太華十九式 on load");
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
