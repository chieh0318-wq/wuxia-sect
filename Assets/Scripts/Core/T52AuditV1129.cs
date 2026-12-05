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
            float Heal(int wit, params string[] arts)
            {
                var state = Fixture("medicine", "SS", null);
                state.Protagonist.attrs[AttributeSystem.Index("wit")] = wit;
                state.Protagonist.arts = arts;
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

            const string medicineS = "s_huimai", medicineSS = "ss_qihuang";
            float healed = Heal(10);
            float boostedHeal = Heal(30);
            Check(boostedHeal > healed, "medicine attributes improve base healing");
            Near(Heal(10, medicineS), healed + 1, "S medicine +1");
            Near(Heal(10, medicineSS), healed + 2, "SS medicine +2");
            Near(Heal(10, medicineS, medicineSS), healed + 2, "both medicine books use SS");
            Near(Heal(30, medicineS, medicineSS), boostedHeal + 2, "both medicine books preserve attribute gain");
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
                ("below", 8, 0, 1, .97f, 1f, 1.1155f, 112, 128, 139),
                ("between", 10, 0, 1, 1.03f, 1f, 1.1845f, 118, 136, 148),
                ("above", 10, 10, 2, 1.03f, 1.15f, 1.56650125f, 196, 225, 245)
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
                Debug.Log($"T52d commerce {band} quality={quality:F4} staffMastery={masteryFactor:F4} " +
                    $"sect={sectFactor:F4} level={level} levelFactor={levelFactor:F2} oldCombined={oldCombined:F8} " +
                    $"none={plain} S={bookS} SS={bookSS} both={both} split={split}");
                Check(bookSS > bookS && bookS > plain, $"{band} SS > S > none");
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

            const string farmS = "s_yinquan", farmSS = "ss_jiurang";
            var farm = Fixture("farming", "C", farmSS);
            var field = new BuildingData { id = "field", income = new Yield { food = 100 } };
            int constitution = AttributeSystem.Index("con");
            farm.Protagonist.attrs[constitution] = 10;
            Near(farm.BuildingMonthAt(0, field).Food, 100f, "farm book needs an assignment");
            farm.AssignSpecialistForSkill("farming", GameState.HeroId);
            float baseQuality = AssignmentSystem.Predict(farm, "farming", GameState.HeroId).Quality;
            Near(Food(farmS), 100 * (baseQuality + .09f) * 1.15f, "S farm yield");
            float bestFood = Food(farmSS);
            Near(bestFood, 100 * (baseQuality + .18f) * 1.15f, "SS farm yield");
            Near(Food(farmS, farmSS), bestFood, "both farming books use SS");
            farm.Protagonist.attrs[constitution] = 14;
            float betterQuality = AssignmentSystem.Predict(farm, "farming", GameState.HeroId).Quality;
            float betterFood = Food(farmS, farmSS);
            Check(betterFood > bestFood, "both farming books preserve attribute gain");
            Near(betterFood, 100 * (betterQuality + .18f) * 1.15f, "boosted farm yield uses SS once");

            float Food(params string[] arts)
            {
                farm.Protagonist.arts = arts;
                return farm.BuildingMonthAt(0, field).Food;
            }
            foreach (var (arts, price) in new[] { (new[] { "s_gongliang" }, 90), (new[] { "ss_tiangong" }, 85), (new[] { "s_gongliang", "ss_tiangong" }, 85) })
            {
                var state = Fixture("construction", "C", null);
                state.Protagonist.arts = arts;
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

            const string buildS = "s_gongliang", buildSS = "ss_tiangong";
            var builder = Fixture("construction", "C", null);
            builder.Protagonist.arts = new[] { buildS, buildSS };
            int quote = builder.BuildSilver(100, GameState.HeroId);
            builder.Protagonist.skills = new[] { "luban_chi" };
            builder.Protagonist.skillLevels = new[] { new SkillProgress { id = "luban_chi", level = 10 } };
            builder.Story.buildCostPct -= 10;
            float production = builder.ProductionMultiplier("construction");
            Check(production > 1f, "construction mastery is active");
            int boostedQuote = builder.BuildSilver(100, GameState.HeroId);
            Check(boostedQuote < quote, "both construction books preserve mastery and cost discounts");
            Check(boostedQuote == Mathf.RoundToInt(100 * .90f / production * .85f), "both construction books discount the boosted quote once");
            builder.Protagonist.arts = new[] { buildSS };
            Check(builder.BuildSilver(100, GameState.HeroId) == boostedQuote, "both construction books use SS");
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
