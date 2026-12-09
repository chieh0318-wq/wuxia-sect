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
                T40AuditV1129.Run();
                Debug.Log("REALMGEAR PASS");
                RealmTiers(data);
                Debug.Log("REALMTIER PASS");
                RealmLuck(data);
                Debug.Log("REALMLUCK PASS");
                RealmParty(data);
                Debug.Log("REALMPARTY PASS");
                Debug.Log("REALMRISK PASS");
                PartyPicker(data);
                Debug.Log("PARTYPICK PASS");
                Debug.Log("CHECKMAX PASS");
            }
            finally
            {
                UnityEngine.Random.state = random;
            }
        }

        private static void PartyPicker(GameData data)
        {
            var state = new GameState(data);
            var leader = new DiscipleData { id = "picker_leader", name = "薛懷遠",
                attributeBonuses = new[] { 6, 4, 4, 5, 10, 2, 0 }, lines = Array.Empty<SkillLine>() };
            var companion = new DiscipleData { id = "picker_companion", name = "羅小滿",
                attributeBonuses = new[] { 2, 8, 2, 3, 0, 5, 10 }, lines = Array.Empty<SkillLine>() };
            state.Disciples.Clear();
            state.Disciples.AddRange(new[] { leader, companion });
            var choice = new RealmChoice { attr = "wit" };
            var party = new[] { leader.id, companion.id };
            int wit = AttributeSystem.Index("wit");
            float PartyChance() => SecretRealms.Chance(state, choice, 0, leader.id, party: party);
            string PartyTag(float chance) => GameBootstrap.AttrTag(state, leader.id, choice.attr, chance, party);
            float solo = SecretRealms.Chance(state, choice, 0, leader.id);
            float paired = PartyChance();
            Check(solo == paired && paired > SecretRealms.Chance(state, choice, 0, companion.id) &&
                PartyTag(paired).Contains("悟性 20（薛懷遠）"), "lower companion wit preserves leader odds and tag");
            Check(solo == SecretRealms.Chance(state, choice, 0, leader.id, party: Array.Empty<string>()),
                "empty party uses the solo leader");

            // Keep both actors below the guaranteed-success boundary so the higher attribute changes the odds.
            leader.attributeBonuses[wit] = 8;
            paired = PartyChance();
            companion.attributeBonuses[wit] = 9;
            float higher = PartyChance();
            Check(higher > paired && higher == SecretRealms.Chance(state, choice, 0, companion.id) &&
                PartyTag(higher).Contains("悟性 19（羅小滿）"), "higher companion wit raises odds and changes the tag");
            var road = new RoadChoice { attr = choice.attr };
            Check(state.RoadChance(road, leader.id, party) == higher, "road odds use the party's best attribute");
            var treasure = new TreasureRun { stage = 0 };
            Check(state.ResolveTreasureStage(treasure, choice, leader.id, party, checkRoll: (paired + higher) / 2f),
                "treasure resolution uses the party's best attribute");

            companion.lines = new[] { new SkillLine { id = "sword", rank = "A" } };
            float baseTreasure = state.TreasureChance(choice, 1, leader.id, party);
            Check(baseTreasure > higher - .06f && baseTreasure == state.TreasureChance(choice, 1, companion.id),
                "the attribute winner supplies their own martial bonus");
            leader.lines = new[] { new SkillLine { id = "sword", rank = "SS" } };
            Check(baseTreasure == state.TreasureChance(choice, 1, leader.id, party),
                "a higher martial rank does not replace the attribute winner's rank");

            leader.attributeBonuses[wit] = 10;
            companion.attributeBonuses[wit] = 10;
            leader.lines = Array.Empty<SkillLine>();
            Check(PartyChance() == solo && PartyTag(solo).Contains("悟性 20（薛懷遠）"),
                "a tied companion with higher martial rank yields to the leader");
            companion.attributeBonuses[wit] = 0;
            companion.lines = Array.Empty<SkillLine>();

            var ui = new SectUI(() => { });
            var root = GameObject.Find("Sect UI");
            try
            {
                string[] Labels() => root.GetComponentsInChildren<Text>().Where(label => label.gameObject.activeInHierarchy).Select(label => label.text).ToArray();
                void Toggle(string name) => root.GetComponentsInChildren<Text>()
                    .Single(label => label.gameObject.activeInHierarchy && label.text.Split('\n').Contains(name)).GetComponentInParent<Button>().onClick.Invoke();
                ui.ChooseAssignment(state, "山道巡訪", "explore", 3, _ => { });
                Check(Labels().Any(text => text.StartsWith("目前隊伍　尚未選人（預覽）")), "empty party preview");
                Check(Labels().Contains("武16 身14 骨14 氣15\n悟20 魅12 運10") &&
                    Labels().Contains("武12 身18 骨12 氣13\n悟10 魅15 運20"), "both candidate rows show all seven effective stats");
                Toggle(leader.name);
                Toggle(companion.name);
                Check(Labels().Contains("目前隊伍　隊伍平均幸運 15.0（發現秘境與結算）\n" +
                    "檢定取最高　武16（薛懷遠） 身18（羅小滿） 骨14（薛懷遠） 氣15（薛懷遠）\n" +
                    "悟20（薛懷遠） 魅15（羅小滿） 運20（羅小滿）"), "picked party shows maxima, actors and average luck");
                Toggle(leader.name);
                Check(Labels().Contains("目前隊伍　隊伍平均幸運 20.0（發現秘境與結算）\n" +
                    "檢定取最高　武12（羅小滿） 身18（羅小滿） 骨12（羅小滿） 氣13（羅小滿）\n" +
                    "悟10（羅小滿） 魅15（羅小滿） 運20（羅小滿）"), "removing the leader updates luck and every maximum");
            }
            finally
            {
                ui.CloseModal(force: true);
                UnityEngine.Object.DestroyImmediate(root);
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
                var panel = root.transform.Find("TurnBattle/Commands");
                inspect("skill");
                inspect(BatfixAuditV1129.FindMoveCard(panel, "廣陵絕響").name.Substring("Action_".Length));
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
                ("longmen_tune", "武器", "music", "realm_dragon_cave"),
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
                state.Protagonist.skills = state.Protagonist.arts = Array.Empty<string>();
                state.Protagonist.major = realm.line;
                var line = state.RewardLine(realm.line, GameState.HeroId);
                line.rank = "B";
                line.cap = "A";
                line.progress = 0;
                int silver = state.Silver, reputation = state.Reputation;
                var reward = SecretRealms.Claim(state, new RealmRun { realm = realm, score = score },
                    gearRoll: gearRoll);
                int capXp = score == 3 ? 120 : score == 2 ? 60 : 0;
                Check(line.rank == "B" && line.cap == "A" && line.capProgress == capXp &&
                    line.progress == 0 &&
                    !reward.Any(text => text.Contains("潛力上限提升")) &&
                    (capXp == 0 || reward.Any(text => text.Contains($"上限經驗 +{capXp}"))), "realm progress and cap XP");
                Check(state.Story.armoury.Last().grade == GameState.GearGrades[grade] &&
                    state.Story.armoury.Last().slot == realm.gearSlot &&
                    state.Silver == silver + 15 + 15 * score &&
                    state.Reputation == reputation + state.ReputationEffect(2 + 2 * score),
                    $"realm grade, silver and reputation at score {score}, gear roll {gearRoll}");
            }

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
            foreach (var (realm, score, luck, roll, grade, baseSilver, baseFame, baseCap) in new[]
            {
                (tomb, 3, 10, 0f, 2, 60, 8f, 120),
                (mid, 2, 15, .216f, 2, 30, 4f, 30),
                (mid, 2, 15, .217f, 1, 30, 4f, 30),
                (mid, 2, 15, .30f, 1, 30, 4f, 30),
                (tomb, 3, 20, .480f, 3, 60, 8f, 120),
                (tomb, 3, 20, .481f, 2, 60, 8f, 120),
                (tomb, 3, 25, .499f, 3, 60, 8f, 120),
                (tomb, 3, 25, .50f, 2, 60, 8f, 120),
                (low, 3, 20, 0f, 1, 20, 8f / 3f, 0),
                (mid, 3, 20, 0f, 2, 40, 16f / 3f, 60),
                (tomb, 3, 5, 0f, 2, 60, 8f, 120),
                (tomb, 3, 2, 0f, 2, 60, 8f, 120)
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
                var run = new RealmRun { realm = realm, score = score };
                var reward = SecretRealms.Claim(state, run, leader.id, gearRoll: .5f, upgradeRoll: roll);
                string scenario = $"{realm.id}, score {score}, luck {luck}, roll {roll}";
                Check(state.Story.armoury.Last().grade == GameState.GearGrades[grade],
                    $"luck grade for {scenario}");
                Check(state.Silver == silver + Mathf.RoundToInt(baseSilver * factor) &&
                    state.Reputation == fame + state.ReputationEffect(Mathf.RoundToInt(baseFame * factor)) &&
                    line.capProgress == Mathf.RoundToInt(baseCap * factor) && line.progress == 0,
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

        private static void RealmParty(GameData data)
        {
            const string hero = GameState.HeroId;
            var tomb = SecretRealms.All.Single(realm => realm.id == "sword_tomb");
            int luckIndex = AttributeSystem.Index("luk");
            var party = new[] { "realm_party_leader", hero, "realm_party_companion" };
            var manual = MartialArts.All.First(art => art.category == "qinggong" &&
                SkillMastery.Find(art.id)?.cost == 1);
            var competing = MartialArts.All.First(art => art.category == manual.category &&
                SkillMastery.Find(art.id)?.cost == 2);
            GameState Fixture(RealmData realm, int leaderLuck, int heroLuck, int companionLuck)
            {
                var state = new GameState(data);
                state.Protagonist.gear = Array.Empty<GearItem>();
                state.Protagonist.attributeBonuses = new int[AttributeSystem.Count];
                state.Protagonist.attributeBonuses[luckIndex] = heroLuck - AssignmentSystem.Attribute(state, hero, "luk");
                state.Protagonist.major = realm.line;
                state.Protagonist.study = new[] { new StoryValue { id = manual.category, value = 50 } };
                state.Protagonist.skills = new[] { manual.id, competing.id };
                state.Protagonist.arts = Array.Empty<string>();
                state.Protagonist.skillLevels = new[] { new SkillProgress { id = manual.id, level = 1 },
                    new SkillProgress { id = competing.id, level = 1 } };
                var manualLine = state.RewardLine(manual.category, hero);
                manualLine.rank = "B";
                manualLine.cap = "A";
                Check(state.AssignStudy(hero, manual.id), "hero studies the selected lower-cost manual");
                var heroLine = state.RewardLine(realm.line, hero);
                heroLine.rank = "B";
                heroLine.cap = "A";
                heroLine.progress = heroLine.capProgress = 0;
                foreach (var (id, name, luck) in new[] { (party[0], "羅小滿", leaderLuck), (party[2], "杜衡", companionLuck) })
                {
                    var member = new DiscipleData { id = id, name = name, attributeBonuses = new int[AttributeSystem.Count],
                        lines = new[] { new SkillLine { id = realm.line, rank = "B", cap = "A" } } };
                    member.attributeBonuses[luckIndex] = luck - AttributeSystem.Base;
                    state.Disciples.Add(member);
                }
                var leader = state.Disciples.Single(member => member.id == party[0]);
                leader.lines[0].rank = "C";
                leader.lines = leader.lines.Append(new SkillLine { id = manual.category, rank = "B", cap = "A" }).ToArray();
                leader.learnedArts = new[] { manual.id };
                Check(state.AssignStudy(leader.id, manual.id), "disciple manual fixture");
                return state;
            }

            var state = Fixture(tomb, 10, 10, 10);
            int silver = state.Silver, fame = state.Reputation;
            var run = new RealmRun { realm = tomb, score = 3 };
            var result = SecretRealms.Claim(state, run, party[0], gearRoll: .5f, party: party);
            float studyShare = 68f * (1 + tomb.tier * .65f) / party.Length;
            foreach (string id in party)
            {
                var major = state.RewardLine("martial", id);
                float practiceCap = id == party[0] ? studyShare * BalanceV1126c.Martial.discipleCapXpPerExp : 0;
                Check(Mathf.Approximately(major.capProgress, 40 + practiceCap) && state.RewardLine(tomb.line, id).progress == 0,
                    $"major cap and no realm line progress for {id}");
                Check(result.Any(value => value.StartsWith(state.SparName(id) + "・主修") &&
                    value.Contains("上限經驗 +40")), $"named cap share for {id}");
                CheckManual(state, result, id, studyShare * (id == hero ? state.StudyMultiplier(manual.category) : 1f));
            }
            Check(state.RewardLine(tomb.line, party[0]).capProgress == 0 &&
                (state.Protagonist.skillLevels[0].level > 1 || state.Protagonist.skillLevels[0].xp > 0) &&
                state.Protagonist.skillLevels[1].xp == 0, $"realm level XP targets exactly the selected manual " +
                    $"(realm cap {state.RewardLine(tomb.line, party[0]).capProgress}, " +
                    $"skills {string.Join(", ", state.Protagonist.skillLevels.Select(skill => $"{skill.id} {skill.xp}"))})");

            void CheckManual(GameState sample, List<string> text, string id, float expected)
            {
                var practice = sample.ManualExperience(id, manual);
                string name = sample.SparName(id);
                if (id == party[2])
                    Check(practice == null && !sample.Story.manualTraining.Any(record => record.id.StartsWith(id + ":")) &&
                        text.Contains(name + "・未在修練秘笈"), "cap recipient without a studying manual receives no manual XP");
                else
                    Check(practice != null && Mathf.Approximately(practice.experience, expected) &&
                        text.Any(line => line.StartsWith($"{name}・《{manual.name}》經驗 +{expected:0.##}")),
                        $"manual share and title for {id}");
            }
            Check(state.Silver == silver + 60 && state.Reputation == fame + state.ReputationEffect(8) &&
                state.Story.armoury.Last().grade == "精品" &&
                state.Equipped(tomb.gearSlot, state.Disciples.Single(member => member.id == party[2])) == null && state.Equipped(tomb.gearSlot) == null &&
                result.All(text => !text.Contains("幸運加成")), "neutral luck, sect totals and stashed reward");

            float mean = 40f / 3f;
            float factor = Mathf.Pow(1.04f, mean - 10);
            float chance = Mathf.Clamp(factor - 1, 0, .50f);
            foreach (bool upgraded in new[] { false, true })
            {
                var mixed = Fixture(tomb, 10, 10, 20);
                silver = mixed.Silver;
                var picks = party.Concat(new[] { party[2], "unknown", null }).ToArray();
                Check(Mathf.Approximately(mixed.RealmPartyLuck(picks, party[0]), mean) &&
                    mixed.RealmPartyLuck(new[] { "unknown" }, party[0]) == 10, "unique readable members and fallback");
                result = SecretRealms.Claim(mixed, run, party[0], gearRoll: .5f,
                    upgradeRoll: chance + (upgraded ? -.0001f : .0001f), party: picks);
                Check(mixed.Story.armoury.Last().grade == (upgraded ? "神兵" : "精品") &&
                    mixed.Silver == silver + Mathf.RoundToInt(60 * factor) &&
                    result.Any(text => text.Contains("隊伍平均幸運")) &&
                    result.Any(text => text.Contains("裝備升階判定成功")) == upgraded, "fractional luck and upgrade boundary");
                var capShares = new[] { 47f + studyShare * factor * BalanceV1126c.Martial.discipleCapXpPerExp, 45f, 45f };
                Check(party.Select((id, i) => Mathf.Approximately(mixed.RewardLine("martial", id).capProgress, capShares[i])).All(ok => ok),
                    "integer XP remainder goes to the leader");
                foreach (string id in party)
                    CheckManual(mixed, result, id, studyShare * factor * (id == hero ? mixed.StudyMultiplier(manual.category) : 1f));
                if (upgraded)
                    Check(SecretRealms.Claim(mixed, run, party[0], gearRoll: 0, party: party)[0]
                        .Contains("已現世，改得精品"), "party cannot duplicate a relic");
            }

            foreach (int tier in new[] { 0, 1 })
            {
                var realm = SecretRealms.All.First(entry => entry.tier == tier);
                var lucky = Fixture(realm, 20, 20, 20);
                SecretRealms.Claim(lucky, new RealmRun { realm = realm, score = 3 }, party[0], gearRoll: 0,
                    upgradeRoll: 0, party: party);
                Check(lucky.Story.armoury.Last().grade == GameState.GearGrades[tier + 1],
                    $"party luck respects grade ceiling for tier {tier}");
            }

            var allLucky = Fixture(tomb, 20, 20, 20);
            const float rumor = .08f;
            float discovery = Mathf.Clamp((.22f + rumor) * Mathf.Pow(1.04f, 10), .05f, .9f);
            allLucky.Story.rumorBonus = rumor;
            var preview = allLucky.AssignmentOutcomes("explore", party[0], party);
            Check(Mathf.Approximately(allLucky.PatrolRealmChance(party[0], rumor, party), discovery) &&
                Mathf.Approximately(preview.Single(entry => entry.Label == "秘境入口").Chance, discovery) &&
                discovery > state.PatrolRealmChance(party[0], rumor, party), "party discovery and preview");

            var roadState = Fixture(tomb, 10, 10, 20);
            roadState.Protagonist.major = tomb.line;
            var ownLine = new SkillLine { id = "neigong", rank = "B", cap = "A" };
            roadState.RewardLine(tomb.line, party[2]).rank = "C";
            roadState.Disciples.Single(member => member.id == party[2]).lines = new[] { roadState.RewardLine(tomb.line, party[2]), ownLine };
            var effects = new[]
            {
                new GameEffect { key = "progress", @ref = "martial", value = 3 },
                new GameEffect { key = "cap", @ref = tomb.line, value = 1 },
                new GameEffect { key = "qi", value = 2 },
                new GameEffect { key = "injury", value = 1 },
                new GameEffect { key = "art", @ref = "wuming_gujian" },
                new GameEffect { key = "silver", value = 15 },
                new GameEffect { key = "gear", @ref = "護腕", value = 1 }
            };
            int qi = AssignmentSystem.Attribute(roadState, party[0], "qi");
            silver = roadState.Silver;
            int gear = roadState.Story.armoury?.Length ?? 0;
            result = roadState.ResolveRoad(new RoadChoice { successEffects = effects }, true, party[0], party, injuryRoll: 1);
            float roadShare = effects[0].value * BalanceV1126c.Martial.drillProgress / party.Length;
            var roadPreview = roadState.RoadImpact(new RoadChoice { successEffects = effects }, party[0], party);
            Check(roadPreview.Contains($"全隊修習武學經驗 +{roadShare:0.##}"), "road preview includes the same base experience as settlement");
            foreach (string id in party)
                CheckManual(roadState, result, id, roadShare * (id == hero ? roadState.StudyMultiplier(manual.category) : 1f));
            Check(party.All(id => roadState.RewardLine(tomb.line, id).progress == 0 &&
                    Mathf.Approximately(roadState.RewardLine("martial", id).capProgress,
                        40 + (id == party[0] ? roadShare * BalanceV1126c.Martial.discipleCapXpPerExp : 0))) && ownLine.progress == 0 &&
                roadState.RewardLine(tomb.line, party[2]).capProgress == 0 &&
                AssignmentSystem.Attribute(roadState, party[0], "qi") == qi + 2 &&
                roadState.Disciples.Single(member => member.id == party[0]).injury == 0 && roadState.Disciples.Single(member => member.id == party[2]).injury == 0 && roadState.Protagonist.injury == 0 &&
                roadState.Silver == silver + 15 && roadState.Story.armoury.Length == gear + 1 &&
                LegacySystem.GetInventory(roadState.Story, GameState.StoredManualPrefix + "wuming_gujian") == 1,
                "road cap split, guaranteed leader attribute, missed wounds and sect loot");

            var treasureState = Fixture(tomb, 10, 10, 10);
            result = treasureState.ClaimTreasure(new TreasureSite { id = "party_audit", rewards = new[] { effects[0] } }, party[0], party);
            foreach (string id in party)
                CheckManual(treasureState, result, id, roadShare * (id == hero ? treasureState.StudyMultiplier(manual.category) : 1f));

            var riskSite = new TreasureSite { id = "risk_audit", rewards = new[] { effects[1], effects[2] } };
            var solo = Fixture(tomb, 10, 10, 10);
            var soloLine = solo.RewardLine(tomb.line, hero);
            int soloQi = AssignmentSystem.Attribute(solo, hero, "qi");
            result = solo.ClaimTreasure(riskSite, attributeRoll: _ => 1);
            Check(soloLine.rank == "B" && soloLine.cap == "A" && soloLine.capProgress == 120 &&
                AssignmentSystem.Attribute(solo, hero, "qi") == soloQi + 2 &&
                result.Any(text => text.Contains("上限經驗 +120")), "solo treasure awards 120 cap XP and guaranteed attribute");

            var risk = Fixture(tomb, 20, 20, 10);
            var originalQi = party.Select(id => AssignmentSystem.Attribute(risk, id, "qi")).ToArray();
            result = risk.ClaimTreasure(riskSite, party[0], party, id => id == hero ? .49f : .50f);
            Check(party.All(id => risk.RewardLine("martial", id).capProgress == 40 &&
                    result.Any(text => text.StartsWith(risk.SparName(id) + "・") && text.Contains("上限經驗 +40"))) &&
                party.Select(id => AssignmentSystem.Attribute(risk, id, "qi")).SequenceEqual(
                    new[] { originalQi[0] + 2, originalQi[1] + 2, originalQi[2] }), "three cap shares and companion attribute boundary");

            var cave = Fixture(tomb, 10, 10, 10);
            cave.Protagonist.major = tomb.line;
            var cavePreview = cave.AssignmentOutcomes("explore", party[0], party).Single(entry => entry.Label == "武學奇遇").Success;
            result = new List<string> { cave.TryBreakthrough(GameState.PatrolBreakthrough, 1, worker: party[0], party: party) };
            Check(party.All(id => cave.RewardLine("martial", id).capProgress == 40 && cavePreview.Contains(cave.SparName(id) + "・")) &&
                result[0].Contains("上限經驗 +40") && cavePreview.Contains("上限經驗 +40") &&
                cave.Disciples.Single(member => member.id == party[0]).learnedArts.Count(id =>
                    RankSystem.Catalog.breakthroughs.Single(entry => entry.id == GameState.PatrolBreakthrough).artPool.Contains(id)) == 1 &&
                cave.TryBreakthrough(GameState.PatrolBreakthrough, 1, worker: party[0], party: party) == "",
                "cave party split, preview, art and one-time flag");

            var tiger = RealmContent.Data.roadEvents.Single(road => road.id == "road_tiger").choices
                .Single(choice => choice.type == "battle");
            var rankReward = new GameEffect { key = "lineRank", @ref = tomb.line, value = 1 };
            var studyState = Fixture(tomb, 10, 10, 10);
            float expectedHeroXp = 50 * studyState.StudyMultiplier(manual.category);
            string impact = studyState.RoadImpact(new RoadChoice { type = "battle",
                successEffects = new[] { effects[1], effects[2], rankReward }, failureEffects = tiger.failureEffects }, party[0], party);
            Check(impact.Contains("全隊主修上限經驗 +40") && impact.Contains("全隊修習武學經驗 +50") &&
                impact.Contains("35%") && impact.Contains("可能重傷") && impact.Contains("領隊必得") && impact.Contains("50%"),
                "three-person impact previews show the two experience totals and both chances");
            result = studyState.GrantRealmRewards(new[] { rankReward }, party[0], party);
            foreach (string id in party)
                CheckManual(studyState, result, id, id == hero ? expectedHeroXp : 50);
            Check(studyState.Protagonist.skillLevels[0].level > 1 && studyState.Protagonist.skillLevels[1].level == 1,
                "level-ups apply only to the selected manual");
            var soloStudy = Fixture(tomb, 10, 10, 10);
            result = soloStudy.GrantRealmRewards(new[] { new GameEffect { key = "rank", @ref = tomb.line, value = 1 } });
            CheckManual(soloStudy, result, hero, 150);
            Debug.Log("STUDYXP PASS");

            var floorChoice = new RealmChoice { label = "探路", attr = "str" };
            var soloFloor = new RealmRun { realm = tomb };
            SecretRealms.Resolve(solo, soloFloor, floorChoice, checkRoll: 1, injuryRoll: 1);
            Check(solo.Protagonist.injury == 1 && soloFloor.log.Single().Contains("輕傷"), "solo floor failure is certain");
            solo.ResolveRoad(new RoadChoice { type = "battle" }, false, injuryRoll: 1);
            Check(solo.Protagonist.injury == 2, "solo battle loss without an injury effect remains certain");

            int[] Wounds(GameState sample) => party.Select(id => id == hero ? sample.Protagonist.injury :
                sample.Disciples.Single(member => member.id == id).injury).ToArray();
            var safe = Fixture(tomb, 20, 20, 10);
            var safeFloor = new RealmRun { realm = tomb };
            SecretRealms.Resolve(safe, safeFloor, floorChoice, party[0], party, checkRoll: 1, injuryRoll: .35f);
            result = safe.ResolveRoad(tiger, false, party[0], party, injuryRoll: .35f);
            Check(Wounds(safe).SequenceEqual(new[] { 0, 0, 0 }) &&
                party.All(id => safeFloor.log.Single().Contains(safe.SparName(id) + "幸未受傷") &&
                    result.Single().Contains(safe.SparName(id) + "幸未受傷")), "three floor and battle rolls all miss at 35%");

            var hurtFloor = new TreasureRun { site = riskSite };
            risk.ResolveTreasureStage(hurtFloor, floorChoice, party[0], party, checkRoll: 1, injuryRoll: .349f);
            Check(Wounds(risk).SequenceEqual(new[] { 1, 1, 1 }) &&
                party.All(id => hurtFloor.log.Single().Contains(risk.SparName(id) + "輕傷")),
                "three treasure floor rolls all hit just below 35%");
            result = risk.ResolveRoad(tiger, false, party[0], party, injuryRoll: 0, softenRoll: .10f);
            Check(Wounds(risk).SequenceEqual(new[] { 2, 2, 3 }) && result.Count == 1 &&
                result[0].Contains(risk.SparName(party[0]) + "輕傷") && result[0].Contains(risk.SparName(party[2]) + "重傷"),
                "three battle wounds roll once and use each member's luck");
            risk.SettleExpeditionBattleLoss(party[0], party, injuryRoll: 0);
            Check(Wounds(risk).SequenceEqual(new[] { 3, 3, 4 }), "realm and keeper battle loss defaults to light wounds");

            string path = Path.Combine(Application.temporaryCachePath, $"wuxia-realmparty-{Guid.NewGuid():N}.json");
            try
            {
                File.WriteAllText(path, "{\"version\":1,\"year\":1,\"month\":1,\"silver\":300," +
                    "\"buildings\":[],\"disciples\":[],\"protagonist\":{\"name\":\"舊存檔掌門\"}}");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.Protagonist.name == "舊存檔掌門" && loaded.Silver == 300 &&
                    Mathf.Approximately(loaded.RealmChance, loaded.PatrolRealmChance(hero, loaded.Story.rumorBonus)),
                    "old save loads with hero fallback");
            }
            finally
            {
                File.Delete(path);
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
                ("longmen_tune", "九霄環佩琴"), ("qinjin_ferry", "沁津斷索槊")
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
                    state.Protagonist.skills = state.Protagonist.arts = Array.Empty<string>();
                    state.Protagonist.major = realm.line;
                    var line = state.RewardLine(realm.line, GameState.HeroId);
                    line.rank = "B";
                    line.cap = "A";
                    line.progress = line.capProgress = 0;
                    int silver = state.Silver, fame = state.Reputation;
                    int capXp = mid && score >= 2 ? (score == 3 ? 60 : 30) : 0;
                    string grade = score == 0 ? "凡品" : mid && score == 3 ? "精品" : "良品";
                    SecretRealms.Claim(state, new RealmRun { realm = realm, score = score }, gearRoll: 0);
                    Check(state.Story.armoury.Last().grade == grade && line.cap == "A" &&
                        line.capProgress == capXp && line.progress == 0 &&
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
            nearCap.Protagonist.major = tomb.line;
            var sword = nearCap.RewardLine(tomb.line, GameState.HeroId);
            sword.cap = "A";
            sword.capProgress = 200;
            var reward = SecretRealms.Claim(nearCap, new RealmRun { realm = tomb, score = 3 }, gearRoll: .5f);
            Check(sword.cap == "A+" && sword.capProgress == 80 && reward.Any(text => text.Contains("上限升至 A+")),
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
            var sword = state.Story.armoury.Last();
            Check(sword.grade == "精品" && sword.slot == "武器" && leader.weapon == "weapon_longquan",
                "realm reward enters the sect armoury");
            Check(state.EquipFromArmoury(sword, leader.id, out var previous) && previous == null,
                "the new sword can be assigned to the realm leader");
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
