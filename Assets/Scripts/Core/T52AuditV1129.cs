#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class T52AuditV1129
    {
        public static void RarePill()
        {
            var data = GameData.Load();
            bool doubled = true;
            foreach (var (rank, level) in new[] { ("C", 1), ("B", 1), ("C", 2) })
            {
                var plain = Craft(rank, level, false);
                var manual = Craft(rank, level, true);
                Debug.Log($"T52 alchemy rank={rank} hall={level} plain={plain} manual={manual}");
                Check(plain.rare == (rank == "B" || level == 2 ? 1 : 0), "existing rare pill threshold");
                Check(manual.common == plain.common && manual.secondCommon == plain.secondCommon, "common yields unchanged");
                Check(plain.rare == plain.secondRare && manual.rare == manual.secondRare, "second craft has same yield");
                doubled &= manual.rare == plain.rare * 2;
            }

            Check(doubled, "manual doubles only qualified rare yield");

            (int rare, int common, int secondRare, int secondCommon) Craft(string rank, int level, bool knows)
            {
                var state = new GameState(data);
                state.Protagonist.lines = new[] { new SkillLine { id = "alchemy", rank = rank, cap = rank } };
                if (knows) state.Protagonist.arts = new[] { "ss_jindan" };
                var hall = HallCatalog.Data.halls.Single(h => h.functions.Any(f => f.id == "alchemy"));
                state.Story.flags = new[] { new StoryValue { id = "hall_" + hall.id, value = level } };
                var action = new HallFunction { id = "alchemy" };
                var first = Run();
                state.EndMonth();
                var second = Run();
                return (first.rare, first.common, second.rare, second.common);

                (int rare, int common) Run()
                {
                    int rareBefore = LegacySystem.GetInventory(state.Story, "item_jiuzhuan");
                    int commonBefore = LegacySystem.GetInventory(state.Story, "item_jinchuang");
                    Check(state.RunHallFunction(hall, action, null, GameState.HeroId).Contains("煉成"), "craft actually ran");
                    return (LegacySystem.GetInventory(state.Story, "item_jiuzhuan") - rareBefore,
                        LegacySystem.GetInventory(state.Story, "item_jinchuang") - commonBefore);
                }
            }
        }

        public static void RunRegressions()
        {
            Run();
            T51AuditV1129.RunRegressions();
        }

        public static void Run()
        {
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(1152);
                RarePill();
                HallWork();
                BuildingWork();
                Mastery();
                Debug.Log("T52 PASS");
            }
            finally { UnityEngine.Random.state = random; }
        }

        private static void HallWork()
        {
            float Heal(string art)
            {
                var state = Fixture("medicine", "SS", art);
                var patient = new DiscipleData { id = "patient", injury = 10 };
                state.Disciples.Add(patient);
                state.RunHallFunction(HallFor("treat"), new HallFunction { id = "treat" }, null, GameState.HeroId);
                return 10 - patient.injury;
            }

            float Lecture(string art)
            {
                var state = Fixture("teaching", "SS", art);
                var line = new SkillLine { id = "sword", rank = "B", cap = "A" };
                state.Disciples.Add(new DiscipleData { id = "pupil", lines = new[] { line } });
                state.RunHallFunction(HallFor("lecture"), new HallFunction { id = "lecture" }, null, GameState.HeroId);
                return line.progress;
            }

            float healed = Heal(null);
            Near(Heal("s_huimai"), healed + 1, "S medicine +1");
            Near(Heal("ss_qihuang"), healed + 2, "SS medicine +2");
            Near(Lecture("ss_chuanxin"), Lecture(null) * 1.15f, "SS lecture XP");
            var forge = Fixture("forging", "SS", null);
            float ordinary = forge.ForgeGearOdds(GameState.HeroId)[3];
            float legendary = forge.ForgeGearOdds(GameState.HeroId, hall: true)[3];
            forge.Protagonist.arts = new[] { "ss_lianjin" };
            float quality = AssignmentSystem.Predict(forge, "forge", GameState.HeroId).Quality;
            Near(forge.ForgeGearOdds(GameState.HeroId, hall: true)[3], legendary + .04f * quality, "SS forge base +.04");
            Near(forge.ForgeGearOdds(GameState.HeroId)[3], ordinary, "ordinary forge unaffected");
        }

        private static void CommerceSettlement()
        {
            const string s = "s_dazong", ss = "ss_shanhai";
            foreach (var (band, charm, mastery, level, quality, masteryFactor, oldCombined, none, withS, withSS) in new[]
            {
                ("below", 8, 0, 1, .97f, 1f, 1.1155f, 112, 115, 125),
                ("between", 10, 0, 1, 1.03f, 1f, 1.1845f, 118, 118, 125),
                ("above", 10, 10, 2, 1.03f, 1.15f, 1.56650125f, 196, 196, 196)
            })
            {
                var state = Fixture("commerce", "C", null);
                state.Protagonist.attrs = Enumerable.Repeat(10, AttributeSystem.Keys.Length).ToArray();
                state.Protagonist.attrs[AttributeSystem.Index("cha")] = charm;
                state.Protagonist.talents = Array.Empty<string>();
                state.Protagonist.attributeBonuses = null;
                state.Protagonist.skillLevels = Array.Empty<SkillProgress>();
                if (mastery > 0)
                {
                    state.Protagonist.skills = new[] { "guifang" };
                    state.Protagonist.skillLevels = new[] { new SkillProgress { id = "guifang", level = mastery } };
                }
                state.AssignSpecialistForSkill("commerce", GameState.HeroId);
                var building = new BuildingData { id = "teahouse", income = new Yield { silver = 100 } };
                state.Buildings[0] = building;
                state.Story.buildingLevels = new[] { new StoryValue { id = building.id, value = level } };
                float levelFactor = level == 1 ? 1f : 1.25f;
                Near(AssignmentSystem.Predict(state, "commerce", GameState.HeroId).Quality, quality, $"{band} quality");
                Near(1 + state.WorkerProductionBonus(GameState.HeroId, "commerce"), masteryFactor, $"{band} staff mastery");
                float sectFactor = state.ProductionMultiplier("commerce");
                Near(sectFactor, masteryFactor, $"{band} sect multiplier from commerce C and mastery");
                Near(state.BuildingMonthAt(0, building).Silver * sectFactor / (100 * levelFactor),
                    oldCombined, $"{band} actual legacy combined multiplier");

                int plain = Silver();
                int bookS = Silver(s);
                int bookSS = Silver(ss);
                int both = Silver(s, ss);
                var merchant = new DiscipleData
                {
                    id = "merchant", learnedArts = new[] { ss },
                    lines = new[] { new SkillLine { id = "commerce", rank = "E", cap = "E" } }
                };
                state.Disciples.Add(merchant);
                int split = Silver(s);
                Debug.Log($"T52c commerce {band} quality={quality:F4} staffMastery={masteryFactor:F4} " +
                    $"sect={sectFactor:F4} level={level} levelFactor={levelFactor:F2} oldCombined={oldCombined:F8} " +
                    $"none={plain} S={bookS} SS={bookSS} both={both} split={split}");
                Check(bookSS >= bookS && bookS >= plain, $"{band} SS >= S >= none");
                Check(plain == none && bookS == withS && bookSS == withSS, $"{band} exact monthly silver");
                Check(both == bookSS && split == bookSS, $"{band} only the best book applies once");

                int Silver(params string[] arts)
                {
                    state.Protagonist.arts = arts;
                    return state.BuildingMonth().Silver;
                }
            }
        }

        private static void BuildingWork()
        {
            CommerceSettlement();

            foreach (var (rank, art, extra) in new[]
            {
                ("S", "s_yinquan", .09f), ("SS", "ss_jiurang", .18f)
            })
            {
                var farm = Fixture("farming", rank, art);
                var field = new BuildingData { id = "field", income = new Yield { food = 100 } };
                Near(farm.BuildingMonthAt(0, field).Food, 100f, "farm book needs an assignment");
                farm.AssignSpecialistForSkill("farming", GameState.HeroId);
                float quality = AssignmentSystem.Predict(farm, "farming", GameState.HeroId).Quality;
                Near(farm.FarmingManualQuality(GameState.HeroId), extra, "farm pre-clamp quality step");
                Near(farm.BuildingMonthAt(0, field).Food, 100 * Mathf.Clamp((quality + extra) * 1.15f, .9f, 1.85f),
                    "farm monthly specialist yield");
            }

            foreach (var (art, price) in new[] { ("s_gongliang", 90), ("ss_tiangong", 85) })
            {
                var state = Fixture("construction", "C", art);
                int raw = Mathf.RoundToInt(100 * state.ProductionMultiplier("construction"));
                Check(state.BuildSilver(raw, GameState.HeroId) == price, "assigned build quote");
                state.Apply(new Yield { silver = 200 });
                int silver = state.Silver;
                var hall = new HallData { id = "t52_fixture", requires = new HallRequirement(), cost = new Cost { silver = 100 } };
                float quality = AssignmentSystem.Predict(state, "build", GameState.HeroId).Quality;
                int expected = Mathf.CeilToInt(price / Mathf.Max(1f, quality));
                string result = state.BuildHall(hall);
                Check(result.Contains("落成") && silver - state.Silver == expected,
                    $"actual hall payment: {result} paid {silver - state.Silver}, expected {expected}");
            }
        }

        private static void Mastery()
        {
            const string art = "guangang";
            const string worker = "smith";
            var state = Fixture("forging", "B", null);
            var disciple = new DiscipleData
            {
                id = worker, name = "smith", lines = new[] { new SkillLine { id = "forging", rank = "B", cap = "B" } }
            };
            state.Disciples.Add(disciple);
            state.StoreRealmManual(art);
            Check(state.AssignStoredManual(worker, art).StartsWith("習得"), "disciple claims steel manual");
            Near(state.WorkerProductionBonus(worker, "forging"), .03f, "disciple gets 3% at Lv3");
            state.AssignSpecialistForSkill("forging", worker);
            var smithy = new BuildingData { id = "smithy", income = new Yield { materials = 100 } };
            float quality = AssignmentSystem.Predict(state, "forging", worker).Quality;
            Near(state.BuildingMonthAt(0, smithy).Materials, 100 * Mathf.Clamp(quality * 1.15f, .9f, 1.85f) * 1.03f,
                "disciple curve applies to specialist output");

            state.Protagonist.arts = new[] { art, "hangtu" };
            state.Protagonist.skillLevels = Array.Empty<SkillProgress>();
            string path = System.IO.Path.Combine("Temp", $"t52-{Guid.NewGuid():N}.json");
            try
            {
                Check(state.Save(path), "save old-style claimed book");
                var loaded = GameState.LoadSave(GameData.Load(), path);
                Check(loaded != null && !loaded.Protagonist.skills.Contains(art), "load claimed manual without creation pick");
                Near(loaded.WorkerProductionBonus(GameState.HeroId, "forging"), .03f, "old save bonus");
                Near(loaded.WorkerProductionBonus(GameState.HeroId, "construction"), .25f, "old three-point manual starts at Lv10");
                int masteredDiscount = loaded.Story.buildCostPct;
                Check(masteredDiscount == state.Story.buildCostPct - 15, "old Lv10 manual applies its existing mastery effect");
                Check(loaded.Save(path), "save loaded book");
                loaded = GameState.LoadSave(GameData.Load(), path);
                Near(loaded.WorkerProductionBonus(GameState.HeroId, "forging"), .03f, "stable on second load");
                Check(loaded.Story.buildCostPct == masteredDiscount, "old Lv10 effect is applied once");
                loaded.Protagonist.skills = new[] { art };
                Near(loaded.WorkerProductionBonus(GameState.HeroId, "forging"), .03f, "same creation and learned ID counts once");
                loaded.Protagonist.arts = Array.Empty<string>();
                Near(loaded.WorkerProductionBonus(GameState.HeroId, "forging"), .03f, "creation alone matches learned alone");
            }
            finally { System.IO.File.Delete(path); }

            state.StoreRealmManual("c_bencao");
            Check(state.AssignStoredManual(GameState.HeroId, "c_bencao").StartsWith("習得"), "claim no-cost production manual");
            Near(state.WorkerProductionBonus(GameState.HeroId, "medicine"), 0, "no-cost C grants no curve bonus");
            var cap = new[] { art, "bailian", "longquan_cuihuo" };
            var levels = cap.Select(id => new SkillProgress { id = id, level = 10 });
            Near(SkillMastery.ProductionBonus("forging", cap, levels), .40f, "50% raw capped at 40%");

            disciple.skillLevels.Single().level = 9;
            disciple.skillLevels.Single().xp = SkillMastery.XpForNextLevel(9);
            int strength = AssignmentSystem.Attribute(state, worker, "str");
            state.PracticeWork(worker, "forging");
            state.PracticeWork(worker, "forging");
            Check(AssignmentSystem.Attribute(state, worker, "str") == strength + 1, "Lv10 reward applied to holder once");
        }

        private static GameState Fixture(string category, string rank, string art)
        {
            var state = new GameState(GameData.Load());
            state.Disciples.Clear();
            Array.Clear(state.Buildings, 0, state.Buildings.Length);
            state.Protagonist.lines = new[] { new SkillLine { id = category, rank = rank, cap = "SS" } };
            state.Protagonist.skills = Array.Empty<string>();
            state.Protagonist.arts = art == null ? Array.Empty<string>() : new[] { art };
            return state;
        }

        private static HallData HallFor(string action) =>
            HallCatalog.Data.halls.Single(hall => hall.functions.Any(function => function.id == action));

        private static void Near(float actual, float expected, string message) =>
            Check(Mathf.Abs(actual - expected) < .001f, $"{message}: actual={actual} expected={expected}");
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("T52: " + message);
        }
    }
}
#endif
