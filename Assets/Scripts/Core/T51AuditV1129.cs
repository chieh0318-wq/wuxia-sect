#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class T51AuditV1129
    {
        public static void RunRegressions()
        {
            Run();
            T50bAuditV1129.RunRegressions();
        }

        public static void Run()
        {
            var data = GameData.Load();
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(1151);
                var martial = RealmContent.Data.roadEvents.Single(road => road.id == T48ManualSources.MartialStallId);
                var crafts = RealmContent.Data.roadEvents.Single(road => road.id == T48ManualSources.CraftsStallId);
                var martialPool = T48ManualSources.Pool(martial.id);
                var craftsPool = T48ManualSources.Pool(crafts.id);
                var all = martialPool.Concat(craftsPool).ToArray();
                Check(martial.title == "武學書攤" && crafts.title == "雜學書攤", "stall titles");
                Check(martialPool.Length == 21 && craftsPool.Length == 16 &&
                    all.Select(row => row.art).Distinct().Count() == 37, "37 unique titles split 21/16");
                Check(martialPool.Select(row => MartialArts.Find(row.art).category).ToHashSet().SetEquals(
                    new[] { "fist", "blade", "sword", "hidden", "qinggong", "neigong", "polearm", "music" }) &&
                    craftsPool.Select(row => MartialArts.Find(row.art).category).ToHashSet().SetEquals(
                    new[] { "medicine", "alchemy", "forging", "commerce", "farming", "construction", "teaching" }),
                    "combat and music / production and teaching");
                var temple = T48ManualSources.Pool(T48ManualSources.TempleId).Select(row => row.art);
                Check(temple.SequenceEqual(new[]
                {
                    "art_e59f9995", "art_8abe665a", "art_929b5bef", "art_edc50eb4",
                    // V1168: 河南府《不良人緝捕術》(art_c3d8ae35) left the pool — 諸勢力 arts never reach the player.
                    "art_f4cfd6f9", "c_changquan", "c_podao",
                    "c_xiaoshan_rumen", "c_danwan", "c_dengshan_bu", "c_zhanzhuang",
                    "c_bailagan", "c_wuyin_tiaoxi", "c2_tuina", "c2_jiantang",
                    "c2_duanchui", "c2_shihuo", "c2_nongyan", "c2_shengmo",
                    "c2_miaohong",
                }), "temple titles and order match T50 (minus the V1168 諸勢力 art)");
                Weights(martial, crafts);
                Rotation(data, martial, martialPool);
                Rotation(data, crafts, craftsPool);
                OldSave(data, martial);
                Check(GameState.ManualShareXp == 40 && GameState.ShareRulesStatus == "已確認", "share rules confirmed");
                Check(T48ManualSources.SelectedPriceTier == T48ManualSources.PriceTier.Mid &&
                    T48ManualSources.PriceCMid == 12 && T48ManualSources.PriceBMid == 18 &&
                    Mathf.Approximately(SiegeTuning.AttackStrengthRatioMin, .72f), "Mid and attack ratio 0.72");
                Debug.Log("T51 PASS");
            }
            finally { UnityEngine.Random.state = random; }
        }

        private static void Weights(RoadEvent martial, RoadEvent crafts)
        {
            var unchanged = new (string id, int weight)[]
            {
                ("road_robbery", 12), ("road_herbalist", 10), ("road_wounded_swordsman", 8), ("road_stele", 9),
                ("road_tiger", 7), ("road_daoist", 6), ("road_qin_elder", 6), ("road_old_temple", 6)
            };
            var roads = RealmContent.Data.roadEvents;
            int total = roads.Sum(road => Mathf.Max(1, road.weight));
            Check(total == 70 && roads.Length == unchanged.Length + 2 && martial.weight == 3 && crafts.weight == 3 &&
                roads.All(road => road.id != T48ManualSources.LegacyBookstallId), "old 6/70 replaced by two 3/70 visits");
            foreach (var (id, weight) in unchanged)
                Check(roads.Single(road => road.id == id).weight * 70 == weight * total, $"{id} keeps its T50 probability");
        }

        private static void Rotation(GameData data, RoadEvent road, T48ManualSources.Row[] pool)
        {
            var state = new GameState(data);
            for (int i = 0; i < pool.Length; i++)
            {
                int start = state.XunStamp % pool.Length;
                var cards = state.RoadChoicesFor(road);
                Check(cards.Length == 3 && cards[2] == road.choices.Single() &&
                    (cards[2].cost?.silver ?? 0) == 0 && (cards[2].successEffects?.Length ?? 0) == 0, $"{road.id} has two purchases and a free exit");
                for (int slot = 0; slot < 2; slot++)
                {
                    var art = MartialArts.Find(pool[(start + slot) % pool.Length].art);
                    Check(cards[slot].type == "plain" && cards[slot].successEffects.Single().@ref == art.id &&
                        cards[slot].cost.silver == (art.tier == "C" ? 12 : 18), $"{road.id} rotation and Mid at {state.XunStamp}");
                }
                int stamp = state.XunStamp;
                state.EndMonth();
                Check(state.XunStamp == stamp + 1, "advance by one 旬");
            }
        }

        private static void OldSave(GameData data, RoadEvent martial)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", $"t51-{Guid.NewGuid():N}.json");
            try
            {
                var before = new GameState(data);
                before.Apply(new Yield { silver = 100 });
                before.Story.flags = before.Story.flags.Append(new StoryValue { id = "road_bookstall", value = 1 }).ToArray();
                Check(before.Save(path) && File.ReadAllText(path).Contains("\"road_bookstall\""), "save carries literal old id");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.Story.flags.Single(flag => flag.id == martial.id).value == 1 &&
                    loaded.Story.flags.All(flag => flag.id != "road_bookstall"), "flag migrated to 武學書攤");
                var choice = loaded.RoadChoicesFor(new RoadEvent { id = "road_bookstall", choices = martial.choices })
                    .Take(2).First(card => !loaded.SectObtainedManual(card.successEffects.Single().@ref));
                var id = choice.successEffects.Single().@ref;
                int silver = loaded.Silver;
                Check(loaded.CanPay(choice.cost), "can pay after migrating");
                loaded.Pay(choice.cost);
                loaded.ResolveRoad(choice, true, GameState.HeroId);
                Check(loaded.Save(path) && !File.ReadAllText(path).Contains("\"road_bookstall\""), "re-save uses current id");
                var reloaded = GameState.LoadSave(data, path);
                Check(reloaded != null && reloaded.Story.flags.Single(flag => flag.id == martial.id).value == 1 &&
                    reloaded.Silver == silver - choice.cost.silver && reloaded.SectObtainedManual(id),
                    "reload keeps the migrated flag and purchased manual");
            }
            finally { File.Delete(path); }
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("T51: " + message);
        }
    }
}
#endif
