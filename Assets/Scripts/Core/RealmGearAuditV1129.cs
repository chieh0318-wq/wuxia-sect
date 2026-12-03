#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
            Check(SecretRealms.All.Length == 8, "eight realms");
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
