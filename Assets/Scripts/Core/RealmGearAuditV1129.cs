#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public static class RealmGearAuditV1129
    {
        public static void Run()
        {
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(1129);
                var data = GameData.Load();
                Shatter(data);
                Rewards(data);
                DiscipleGear(data);
                PartyRewardAuditV1129.Run();
                Debug.Log("REALMGEAR PASS");
                RealmTiers(data);
                Debug.Log("REALMTIER PASS");
                RealmLuck(data);
                Debug.Log("REALMLUCK PASS");
            }
            finally
            {
                UnityEngine.Random.state = random;
            }
        }

        private static void Shatter(GameData data)
        {
            var catalog = new BattleCatalog();
            var shatter = catalog.Statuses["shatter"];
            var sunder = catalog.Statuses["sunder"];
            Check(shatter.label == "破甲" && shatter.turns == 2 && shatter.turns == sunder.turns &&
                shatter.defense == .65f && shatter.defense == sunder.defense &&
                shatter.attack == sunder.attack && shatter.incoming == sunder.incoming &&
                !shatter.skip && !shatter.seal && shatter.dot == 0, "shatter matches sunder");

            var state = new GameState(data);
            string book = SkillMastery.Skills.Values.First(skill => skill.category == "music").id;
            state.Protagonist.skillLevels = new[] { new SkillProgress { id = book, level = 10, mastered = true } };
            SkillMoveCatalog.RegisterCombatantMoves(catalog, "realmgear", state.Protagonist.skillLevels,
                state.Protagonist.lines, false);
            var move = catalog.Skills.Values.Single(skill => skill.label == "廣陵絕響");
            var attacker = new BattleCombatant { isPlayer = true, hp = 100, speed = 100, qi = 100, maxQi = 100,
                attack = 10, hit = 1, element = "木" };
            var target = new BattleCombatant { hp = 1000, maxHp = 1000, enemyProfile = "scout", element = "水" };
            var model = new BattleModel(new List<BattleCombatant> { attacker }, new List<BattleCombatant> { target },
                catalog, 1129, null, null);
            Check(model.MoveStatus(move) == shatter, "廣陵絕響 status preview");
            model.Step(move.id, target);
            Check(target.statuses.GetValueOrDefault("shatter") == 2, "廣陵絕響 applies two turns of shatter");

            var ui = new SectUI(() => { });
            var root = GameObject.Find("Sect UI");
            try
            {
                Action<string> inspect = null;
                ui.StartTurnBattle(state, new BattleRequest { expeditionParty = new[] { GameState.HeroId } },
                    null, captureRound: _ => { }, captureInspect: select => inspect = select, captureSeed: 1129);
                inspect("moveSlot4");
                var text = root.transform.Find("TurnBattle/Commands/ActionDescription").GetComponent<Text>().text;
                Check(text.StartsWith("廣陵絕響") && text.Contains("破甲"), "right-hand description shows shatter");
            }
            finally
            {
                ui.CloseBattle();
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void Rewards(GameData data)
        {
            var expected = new[]
            {
                ("salt_camp", "護腕", "blade", "realm_desert_grotto"),
                ("xiang_rain", "履靴", "hidden", "realm_garden_villa"),
                ("longmen_tune", "飾品", "music", "realm_dragon_cave"),
                ("qinjin_ferry", "武器", "polearm", "realm_battlefield")
            };
            Check(SecretRealms.All.Count(entry => entry.tier == 2) == 8, "eight realms");
            foreach (var (id, slot, line, scene) in expected)
                Check(SecretRealms.All.Any(realm => realm.id == id && realm.gearSlot == slot && realm.line == line &&
                    realm.scene == scene && realm.stages.Length == 3 && realm.stages.All(stage => stage.choices.Length == 2) &&
                    realm.boss != null && RankSystem.IsCombat(line)), "realm roster: " + id);

            var realm = SecretRealms.All.Single(entry => entry.id == "sword_tomb");
            foreach (var (score, gearRoll, grade) in new[]
            {
                (0, 0f, 0), (1, 0f, 1), (2, 0f, 2),
                (3, 0f, 3), (3, .249f, 3), (3, .25f, 2),
                (3, .749f, 2), (3, .75f, 1), (3, 1f, 1)
            })
            {
                var state = new GameState(data);
                state.Protagonist.gear = Array.Empty<GearItem>();
                var line = state.RewardLine(realm.line, GameState.HeroId);
                line.rank = "B";
                line.cap = "A";
                line.progress = 0;
                int silver = state.Silver, reputation = state.Reputation;
                var reward = SecretRealms.Claim(state, new RealmRun { realm = realm, score = score },
                    gearRoll: gearRoll);
                int capXp = score == 3 ? 120 : score == 2 ? 60 : 0;
                Check(line.rank == "B" && line.cap == "A" && line.capProgress == capXp &&
                    Mathf.Approximately(line.progress, GameState.ProgressFor(line, score == 3 ? 3f : 1.5f)) &&
                    !reward.Any(text => text.Contains("潛力上限提升")) &&
                    (capXp == 0 || reward.Any(text => text.Contains($"潛力上限經驗 +{capXp}"))), "realm progress and cap XP");
                Check(state.Equipped(realm.gearSlot).grade == GameState.GearGrades[grade] &&
                    state.Silver == silver + 15 + 15 * score &&
                    state.Reputation == reputation + state.ReputationEffect(2 + 2 * score),
                    $"realm grade, silver and reputation at score {score}, gear roll {gearRoll}");
            }

            var nearRank = new GameState(data);
            var trained = nearRank.RewardLine(realm.line, GameState.HeroId);
            trained.rank = "B";
            trained.cap = "A";
            trained.progress = GameState.ProgressMaxFor(trained) - 1;
            var run = new RealmRun { realm = realm, score = 2 };
            SecretRealms.Claim(nearRank, run);
            Check(trained.rank == "A" && trained.progress == 0, "full progress naturally reaches cap");
            SecretRealms.Claim(nearRank, run);
            Check(trained.rank == "A" && trained.progress == 0, "capped progress does not overflow");

            const string legacyMythic = "\"slot\":\"武器\",\"grade\":\"神兵\",\"name\":\"太阿古劍\",\"attack\":32";
            foreach (bool heroOwns in new[] { true, false })
            {
                var old = new GameState(data);
                old.Protagonist.gear = heroOwns
                    ? JsonUtility.FromJson<ProtagonistData>("{\"gear\":[{" + legacyMythic + "}]}").gear
                    : Array.Empty<GearItem>();
                var legacyStory = JsonUtility.FromJson<StoryProgress>(
                    heroOwns ? "{}" : "{\"armoury\":[{" + legacyMythic + "}]}");
                old.Story.armoury = legacyStory.armoury;
                old.Story.mythicGearSeen = legacyStory.mythicGearSeen;
                var reward = SecretRealms.Claim(old, new RealmRun { realm = realm, score = 3 }, gearRoll: 0);
                Check(reward[0].Contains("已現世，改得精品") && old.Story.mythicGearSeen.Contains("太阿古劍") &&
                    old.Protagonist.gear.Concat(old.Story.armoury ?? Array.Empty<GearItem>())
                        .Count(item => item.grade == "神兵") == 1,
                    "old hero or armoury mythic downgrades reward");
                var seen = JsonUtility.FromJson<StoryProgress>(JsonUtility.ToJson(old.Story)).mythicGearSeen;
                Check(seen.Contains("太阿古劍"), "seen names survive serialization");
            }
        }

        private static void RealmLuck(GameData data)
        {
            var tomb = SecretRealms.All.Single(realm => realm.id == "sword_tomb");
            var mid = SecretRealms.All.First(realm => realm.tier == 1);
            var low = SecretRealms.All.First(realm => realm.tier == 0);
            int luckIndex = AttributeSystem.Index("luk");
            foreach (var (realm, score, luck, roll, grade, baseSilver, baseFame, baseCap, baseStudy) in new[]
            {
                (tomb, 3, 10, 0f, 2, 60, 8f, 120, 3f),
                (mid, 2, 15, .216f, 2, 30, 4f, 30, 1f),
                (mid, 2, 15, .217f, 1, 30, 4f, 30, 1f),
                (mid, 2, 15, .30f, 1, 30, 4f, 30, 1f),
                (tomb, 3, 20, .480f, 3, 60, 8f, 120, 3f),
                (tomb, 3, 20, .481f, 2, 60, 8f, 120, 3f),
                (tomb, 3, 25, .499f, 3, 60, 8f, 120, 3f),
                (tomb, 3, 25, .50f, 2, 60, 8f, 120, 3f),
                (low, 3, 20, 0f, 1, 20, 8f / 3f, 0, 1f),
                (mid, 3, 20, 0f, 2, 40, 16f / 3f, 60, 2f),
                (tomb, 3, 5, 0f, 2, 60, 8f, 120, 3f),
                (tomb, 3, 2, 0f, 2, 60, 8f, 120, 3f)
            })
            {
                var state = new GameState(data);
                var leader = new DiscipleData { id = "realm_luck_leader", name = "羅小滿",
                    attributeBonuses = new int[AttributeSystem.Count],
                    lines = new[] { new SkillLine { id = realm.line, rank = "B", cap = "A" } } };
                leader.attributeBonuses[luckIndex] = luck - AttributeSystem.Base;
                state.Disciples.Add(leader);
                Check(AssignmentSystem.Attribute(state, leader.id, "luk") == luck, "leader luck fixture");
                var line = state.RewardLine(realm.line, leader.id);
                int silver = state.Silver, fame = state.Reputation;
                float factor = AttributeSystem.FortuneFactor(Mathf.Clamp(luck, 5, 20));
                float study = GameState.ProgressFor(line, baseStudy * factor);
                var run = new RealmRun { realm = realm, score = score };
                var reward = SecretRealms.Claim(state, run, leader.id, gearRoll: .5f, upgradeRoll: roll);
                string scenario = $"{realm.id}, score {score}, luck {luck}, roll {roll}";
                Check(state.Equipped(realm.gearSlot, leader)?.grade == GameState.GearGrades[grade],
                    $"luck grade for {scenario}");
                Check(state.Silver == silver + Mathf.RoundToInt(baseSilver * factor) &&
                    state.Reputation == fame + state.ReputationEffect(Mathf.RoundToInt(baseFame * factor)) &&
                    line.capProgress == Mathf.RoundToInt(baseCap * factor) && Mathf.Approximately(line.progress, study),
                    $"luck reward amounts for {scenario}");
                Check(reward.Any(entry => entry.Contains("幸運加成")) == (luck != 10), $"luck result text for {scenario}");
                if (grade == 3)
                {
                    var repeat = SecretRealms.Claim(state, run, leader.id, gearRoll: .5f, upgradeRoll: 0);
                    Check(repeat[0].Contains("已現世，改得精品") && state.Story.armoury.Last().grade == "精品",
                        "luck upgrade cannot duplicate a relic");
                }
            }
        }

        private static void RealmTiers(GameData data)
        {
            var realms = SecretRealms.All;
            Check(realms.GroupBy(realm => realm.tier).OrderBy(group => group.Key).Select(group => group.Count())
                .SequenceEqual(new[] { 5, 5, 8 }), "five low, five mid and eight high realms");
            Check(realms.Select(realm => realm.id).Distinct().Count() == realms.Length &&
                realms.Select(realm => realm.name).Distinct().Count() == realms.Length, "distinct realm ids and titles");
            var relics = new[]
            {
                ("sword_tomb", "太阿古劍"), ("jade_cave", "鳳凰銜珠佩"), ("black_wind", "金絲寶甲"),
                ("immortal_go", "天蠶星冠"), ("salt_camp", "瀚海沉鐵鞲"), ("xiang_rain", "瀟湘踏煙履"),
                ("longmen_tune", "龍門水調珮"), ("qinjin_ferry", "沁津斷索槊")
            };
            var high = realms.Where(realm => realm.tier == 2).ToArray();
            Check(high.Select(realm => realm.mythicName).Distinct().Count() == 8, "distinct high relics");
            var relicState = new GameState(data);
            foreach (var (id, name) in relics)
            {
                var realm = high.Single(entry => entry.id == id);
                Check(realm.mythicName == name, $"relic name for {id}");
                var run = new RealmRun { realm = realm, score = 3 };
                var first = SecretRealms.Claim(relicState, run, gearRoll: 0);
                Check(first[0].Contains(name) && relicState.Story.mythicGearSeen.Contains(name), $"first relic for {id}");
                Check(SecretRealms.Claim(relicState, run, gearRoll: 0)[0].Contains($"「{name}」已現世，改得精品"),
                    $"repeated relic for {id}");
            }

            var picker = new GameState(data);
            picker.Protagonist.attributeBonuses = new int[AttributeSystem.Count];
            var weights = new[] { new[] { 70, 25, 5 }, new[] { 45, 40, 15 }, new[] { 25, 45, 30 }, new[] { 15, 40, 45 } };
            for (int scale = 0; scale < weights.Length; scale++)
            {
                picker.Story.sectScale = scale;
                foreach (int luck in new[] { 10, 20 })
                {
                    picker.Protagonist.attributeBonuses[AttributeSystem.Index("luk")] = luck - AttributeSystem.Base;
                    for (int roll = 0; roll < 100; roll++)
                    {
                        int lowCutoff = weights[scale][0], highCutoff = lowCutoff + weights[scale][1];
                        int expectedTier = roll < lowCutoff ? 0 : roll < highCutoff ? 1 : 2;
                        Check(SecretRealms.Pick(picker, tierRoll: roll).tier == expectedTier,
                            $"tier at sect scale {scale}, luck {luck}, roll {roll}");
                    }
                }
            }

            foreach (var realm in realms.Where(entry => entry.tier < 2))
            {
                Check(string.IsNullOrEmpty(realm.mythicName) && realm.stages.Length == 3 &&
                    realm.stages.All(stage => stage.choices.Length == 2 &&
                        stage.choices.All(choice => AttributeSystem.Index(choice.attr) >= 0)) &&
                    RankSystem.IsCombat(realm.line) && realm.boss?.line == realm.line &&
                    RealmContent.Background(realm.scene) != null, $"realm content for {realm.id}");
                bool mid = realm.tier == 1;
                int[] silverByScore = mid ? new[] { 10, 20, 30, 40 } : new[] { 5, 10, 15, 20 };
                int[] fameByScore = mid ? new[] { 1, 3, 4, 5 } : new[] { 1, 1, 2, 3 };
                for (int score = 0; score <= 3; score++)
                {
                    var state = new GameState(data);
                    state.Protagonist.gear = Array.Empty<GearItem>();
                    var line = state.RewardLine(realm.line, GameState.HeroId);
                    line.rank = "B";
                    line.cap = "A";
                    line.progress = line.capProgress = 0;
                    float study = GameState.ProgressFor(line, (mid ? 1f : .5f) * (score == 3 ? 2 : 1));
                    int silver = state.Silver, fame = state.Reputation;
                    int capXp = mid && score >= 2 ? (score == 3 ? 60 : 30) : 0;
                    string grade = score == 0 ? "凡品" : mid && score == 3 ? "精品" : "良品";
                    SecretRealms.Claim(state, new RealmRun { realm = realm, score = score }, gearRoll: 0);
                    Check(state.Equipped(realm.gearSlot)?.grade == grade && line.cap == "A" &&
                        line.capProgress == capXp && Mathf.Approximately(line.progress, study) &&
                        state.Silver == silver + silverByScore[score] &&
                        state.Reputation == fame + state.ReputationEffect(fameByScore[score]), $"rewards for {realm.id}, score {score}");
                    if (score != 3) continue;
                    int stored = state.Story.armoury?.Length ?? 0;
                    SecretRealms.Claim(state, new RealmRun { realm = realm, score = score }, gearRoll: 0);
                    Check(state.Story.armoury.Length == stored + 1 && state.Story.armoury.Last().grade == grade,
                        $"repeatable loot for {realm.id}");
                }
            }

            var tomb = high.Single(realm => realm.id == "sword_tomb");
            var nearCap = new GameState(data);
            var sword = nearCap.RewardLine(tomb.line, GameState.HeroId);
            sword.cap = "A";
            sword.capProgress = 200;
            var reward = SecretRealms.Claim(nearCap, new RealmRun { realm = tomb, score = 3 }, gearRoll: .5f);
            Check(sword.cap == "A+" && sword.capProgress == 80 && reward.Any(text => text.Contains("潛力上限提升至 A+")),
                "cap rises naturally after enough XP");

            // Exercise the normal loader with a legacy fixture that predates mythicGearSeen.
            string path = Path.Combine("Temp", $"realm-tier-audit-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, @"{""version"":1,""year"":1,""month"":1,""buildings"":[],""disciples"":[],
                    ""protagonist"":{""gear"":[{""slot"":""武器"",""grade"":""神兵"",""name"":""太阿古劍"",""attack"":32}]},
                    ""story"":{}}");
                var legacy = GameState.LoadSave(data, path);
                Check(legacy?.Equipped("武器")?.name == "太阿古劍", "legacy save loads with its original relic");
                legacy.Protagonist.attributeBonuses = new int[AttributeSystem.Count];
                legacy.Protagonist.attributeBonuses[AttributeSystem.Index("luk")] = 10;
                var repeated = SecretRealms.Claim(legacy, new RealmRun { realm = tomb, score = 3 },
                    gearRoll: .5f, upgradeRoll: 0);
                Check(repeated[0].Contains("改得精品") && legacy.Equipped("武器").name == "太阿古劍",
                    "legacy save blocks a second copy");
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static void DiscipleGear(GameData data)
        {
            var state = new GameState(data);
            var leader = JsonUtility.FromJson<DiscipleData>(
                "{\"id\":\"realmgear_disciple\",\"name\":\"杜衡\",\"rank\":\"B\",\"cap\":\"A\",\"weapon\":\"weapon_longquan\",\"loyalty\":100}");
            Check(leader.gear is { Length: 0 }, "missing gear is empty");
            state.Disciples.Add(leader);
            var lines = RankSystem.Seed(null, leader.rank, leader.cap, RankSystem.BaseCap, RankSystem.BaseRank);
            var raw = state.SparStats(leader.id);
            Check(state.WeaponRankDelta(leader.weapon) == 1 &&
                raw.Attack == AttributeSystem.Derive(state.DiscipleAttributes(leader), lines, 1).Attack &&
                raw.Attack > AttributeSystem.Derive(state.DiscipleAttributes(leader), lines, 0).Attack,
                "story weapon rank delta");
            float power = state.SparPower(leader.id);
            var robe = GameState.MakeGear("衣袍", 3);
            var oldRobe = GameState.MakeGear("衣袍", 1);
            state.EquipOrStore(oldRobe, leader.id);
            state.EquipOrStore(robe, leader.id);
            var battle = BattleSetup.Member(state, leader, null, true);
            Check(state.Equipped("衣袍", leader) == robe && state.Story.armoury.Contains(oldRobe) &&
                state.SparPower(leader.id) > power && battle.maxHp >= raw.MaxHp + robe.hp &&
                battle.outerDefense >= raw.OuterDefense + robe.outerDefense, "disciple combat bonuses and displaced loot");

            var realm = SecretRealms.All.Single(entry => entry.id == "black_wind");
            state.Story.mythicGearSeen = Array.Empty<string>();
            var reward = SecretRealms.Claim(state, new RealmRun { realm = realm, score = 3 }, leader.id, gearRoll: 0);
            Check(reward[0].Contains("改得精品") && state.Equipped("衣袍", leader) == robe &&
                state.Story.armoury.Any(item => item.slot == "衣袍" && item.grade == "精品"), "disciple mythic scan and weaker loot");

            realm = SecretRealms.All.Single(entry => entry.id == "sword_tomb");
            SecretRealms.Claim(state, new RealmRun { realm = realm, score = 2 }, leader.id);
            var sword = state.Equipped("武器", leader);
            Check(sword?.grade == "精品" && leader.weapon == "weapon_longquan", "realm leader wears the weapon");
            var instrument = GameState.MakeGear("武器", 1);
            instrument.name = "桐木琴";
            state.StoreInventoryGear(instrument);
            Check(state.EquipFromArmoury(instrument, leader.id, out var displaced) && displaced == sword &&
                state.Story.armoury.Contains(sword) && !state.Story.armoury.Contains(instrument), "manual armoury swap");
            var armed = BattleSetup.Member(state, leader, null, true);
            var withRank = AttributeSystem.Derive(state.DiscipleAttributes(leader), lines, 1);
            Check(leader.weapon == "weapon_longquan" && armed.isInstrument &&
                state.SparStats(leader.id).Attack == withRank.Attack + robe.attack + instrument.attack,
                "equipped instrument uses one story weapon rank delta");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("REALMGEAR FAIL: " + message);
        }
    }
}
#endif
