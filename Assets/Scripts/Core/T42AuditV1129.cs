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

        private static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Debug.Log($"T42 CHECK: {label}");
        }
    }
}
#endif
