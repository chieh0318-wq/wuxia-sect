#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class PartyRewardAuditV1129
    {
        public static void Run()
        {
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(1129);
                Audit(GameData.Load());
                Debug.Log("PARTYREWARD PASS");
            }
            catch (Exception error)
            {
                Debug.LogError($"PARTYREWARD FAIL: {error.Message}");
                throw;
            }
            finally
            {
                UnityEngine.Random.state = random;
            }
        }

        private static void Audit(GameData data)
        {
            const string hero = GameState.HeroId, cave = GameState.PatrolBreakthrough, art = "wuming_gujian";
            var state = new GameState(data);
            // The fixture deliberately gives the leader a stronger non-sword line.
            DiscipleData NewLeader() => JsonUtility.FromJson<DiscipleData>(
                @"{""id"":""party_audit_leader"",""name"":""羅小滿"",""lines"":[{""id"":""neigong"",""rank"":""B"",""cap"":""A""},{""id"":""sword"",""rank"":""C"",""cap"":""A""}]}");
            var leader = NewLeader();
            var caveEntry = RankSystem.Catalog.breakthroughs.Single(entry => entry.id == cave);
            var pool = GameState.BreakthroughArtPool(caveEntry).Select(value => value.id).ToArray();
            // T42: the original 10 plus the new SS 拳掌 / 暗器 / 輕功 / 音律 arts; T45 adds the SS 刀法 破軍斬月刀.
            Check(pool.Length == 15 && pool.Contains(art) && caveEntry.artPool.Length == pool.Length &&
                new[] { "jiuyao_luoxing", "liuguang_xingyu", "xinghe_tayue", "juntian_guangyue", "pojun_zhanyue" }.All(pool.Contains) &&
                !pool.Contains("xiaoshan13_true") && GameState.BreakthroughArtPool(caveEntry).All(value => value.source != "faction" &&
                    value.source != "mentor" && value.Combat) &&
                GameState.BreakthroughArtPool(caveEntry).Select(value => value.category).Distinct().Count() >= 8,
                "cave pool: 15 non-faction arts across all eight combat categories, 無名古劍訣 kept");
            var companion = new DiscipleData { id = "party_audit_companion", name = "杜衡" };
            state.Disciples.AddRange(new[] { leader, companion });
            string worker = new[] { leader.id, companion.id }.First();
            string heroBefore = JsonUtility.ToJson(state.Protagonist);
            var line = state.RewardLine("martial", worker);
            var sword = state.RewardLine("sword", worker);
            Check(line.id == "neigong", "disciple martial target uses best combat");
            int cap = RankSystem.Index(line.cap);
            line.cap = RankSystem.Top;
            Check(state.BreakthroughChance(cave, 1, 1, worker) == 0, "recipient's top cap suppresses roll");
            line.cap = RankSystem.At(cap);
            Check(state.TryBreakthrough(cave, 1, worker: worker).Length > 0, "disciple cave applied");
            Check(RankSystem.Index(line.cap) == cap && line.capProgress == 120 && sword.cap == "A" && line.rank == "B" &&
                leader.learnedArts.Length == 1 && pool.Contains(leader.learnedArts[0]), "cave granted cap XP and recorded one pooled art");
            Check(JsonUtility.ToJson(state.Protagonist) == heroBefore, "cave left absent hero unchanged");
            Check(state.Story.flags.Any(flag => flag.id == "breakthrough_" + cave && flag.value == 1), "sect flag stored");
            Check(state.TryBreakthrough(cave, 1, worker: worker) == "" && state.BreakthroughChance(cave, 1, 1, hero) == 0,
                "repeat cave blocked across recipients");
            // The road/treasure/realm checks below study a known sword manual; pin the fixture to 無名古劍訣 so they stay
            // independent of which pooled art the random cave draw produced.
            leader.learnedArts = new[] { art };

            // T40: the pick is random over the pool, not forced to the leader's 主修 (內功 B) or best line.
            var drawn = new System.Collections.Generic.List<string>();
            for (int i = 0; i < 120; i++)
            {
                var trial = new GameState(data);
                var trialLeader = NewLeader();
                trial.Disciples.Add(trialLeader);
                Check(trial.TryBreakthrough(cave, 1, worker: trialLeader.id).Contains("習得《") &&
                    trial.RewardLine("martial", trialLeader.id).capProgress == 120 &&
                    trialLeader.learnedArts.Length == 1 && pool.Contains(trialLeader.learnedArts[0]), "trial cave grants one pooled art");
                drawn.Add(trialLeader.learnedArts[0]);
            }
            var drawnCategories = drawn.Select(id => MartialArts.Find(id).category).Distinct().ToArray();
            Check(drawn.Distinct().Count() >= 10 && drawnCategories.Length >= 6 && drawn.Any(id => MartialArts.Find(id).category != "neigong") &&
                drawn.Count(id => MartialArts.Find(id).category == "neigong") < drawn.Count / 2,
                $"cave pick varies and is not tied to 主修 ({string.Join("、", drawn.Distinct())})");

            var known = new GameState(data);
            var knower = NewLeader();
            string missing = pool.Last(id => id != art);
            knower.learnedArts = pool.Where(id => id != missing).ToArray();
            known.Disciples.Add(knower);
            Check(known.TryBreakthrough(cave, 1, worker: knower.id).Contains(MartialArts.Find(missing).name) &&
                knower.learnedArts.Length == pool.Length && knower.learnedArts.Last() == missing, "already-known pool arts are skipped");
            var master = new GameState(data);
            var allKnown = NewLeader();
            allKnown.learnedArts = pool.ToArray();
            master.Disciples.Add(allKnown);
            string full = master.TryBreakthrough(cave, 1, worker: allKnown.id);
            Check(full.Length > 0 && !full.Contains("習得《") && allKnown.learnedArts.SequenceEqual(pool) &&
                master.RewardLine("martial", allKnown.id).capProgress == 120 &&
                master.TryBreakthrough(cave, 1, worker: allKnown.id) == "", "whole pool known still grants cap XP once");

            var legacy = new GameState(data);
            legacy.Protagonist.breakthroughs = new[] { cave };
            legacy.Disciples.Add(leader);
            Check(legacy.BreakthroughChance(cave, 1, 1, worker) == 0 &&
                legacy.TryBreakthrough(cave, 1, worker: worker) == "", "legacy hero record blocks cave");

            var herbalist = RealmContent.Data.roadEvents.Single(road => road.id == "road_herbalist");
            var failed = herbalist.choices.Single(choice => choice.failureEffects?.Any(e => e.@ref == "item_jinchuang") == true);
            int medicine = LegacySystem.GetInventory(state.Story, "item_jinchuang");
            state.ResolveRoad(failed, false, worker);
            Check(leader.injury == 1 && companion.injury == 0 && JsonUtility.ToJson(state.Protagonist) == heroBefore &&
                LegacySystem.GetInventory(state.Story, "item_jinchuang") == medicine + 1, "herbalist injury and sect medicine");
            var training = herbalist.choices.Single(choice => choice.successEffects?.Any(e => e.key == "progress") == true);
            var manual = MartialArts.Find(art);
            float expected = training.successEffects.Single(e => e.key == "progress").value * BalanceV1126c.Martial.drillProgress;
            float swordPractice = GameState.PracticeProgressFor(sword, expected);
            state.ResolveRoad(training, true, worker);
            Check(line.progress == 0 && Mathf.Approximately(sword.progress, swordPractice) &&
                Mathf.Approximately(state.ManualExperience(worker, manual).experience, expected) && JsonUtility.ToJson(state.Protagonist) == heroBefore,
                "road progress trains the leader without the hero multiplier");

            line.capProgress = 0;
            float swordCapBeforeTreasure = sword.capProgress;
            int qi = AttributeSystem.Index("qi"), baseQi = state.DiscipleAttributes(leader)[qi];
            string allocation = JsonUtility.ToJson(new DiscipleData { attrs = leader.attrs });
            int gear = state.Story.armoury?.Length ?? 0, silver = state.Silver;
            var treasure = new TreasureSite { id = "party_reward_audit", rewards = new[]
            {
                new GameEffect { key = "cap", @ref = "sword", value = 1 },
                new GameEffect { key = "qi", value = 2 },
                // v1129 T48: the leader already knows 無名古劍訣, so a second copy would become party XP; store an unowned manual.
                new GameEffect { key = "art", @ref = "nichang_yuyi" },
                new GameEffect { key = "gear", @ref = "護腕", value = 1 },
                new GameEffect { key = "silver", value = 15 }
            }};
            state.ClaimTreasure(treasure, worker);
            var loaded = JsonUtility.FromJson<DiscipleData>(JsonUtility.ToJson(leader));
            Check(sword.cap == "A" && sword.capProgress == swordCapBeforeTreasure && line.capProgress == 120 &&
                state.DiscipleAttributes(loaded)[qi] == baseQi + 2 &&
                JsonUtility.ToJson(new DiscipleData { attrs = loaded.attrs }) == allocation, "treasure cap and saved attribute bonus");
            Check(LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + "nichang_yuyi") == 1 &&
                LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + art) == 0 &&
                leader.learnedArts.Length == 1 && state.Story.armoury.Length == gear + 1 && state.Silver == silver + 15 &&
                JsonUtility.ToJson(state.Protagonist) == heroBefore, "treasure manual, gear and silver stay with the sect");

            string heroSword = JsonUtility.ToJson(state.RewardLine("sword", hero));
            var realm = SecretRealms.All.First(value => value.line == "sword");
            sword.progress = 0;
            sword.capProgress = 0;
            line.capProgress = 0;
            int score = Mathf.Clamp(9 / realm.stages.Length, 0, 3);
            float fortune = AttributeSystem.FortuneFactor(state.RealmPartyLuck(new[] { worker }, worker));
            float realmStudy = (score >= 3 ? 68f : score == 2 ? 46f : 28f) * (1f + realm.tier * .65f) * fortune;
            float realmCap = Mathf.RoundToInt((score == 3 ? 60 : score == 2 ? 30 : 0) * realm.tier * fortune);
            var trainedSword = JsonUtility.FromJson<SkillLine>(JsonUtility.ToJson(sword));
            RankSystem.AddCapProgress(trainedSword, realmStudy * BalanceV1126c.Martial.discipleCapXpPerExp,
                RankSystem.Index(RankSystem.CreationMaxCap));
            GameState.TrainLine(trainedSword, realmStudy / BalanceV1126c.Martial.drillProgress);
            SecretRealms.Claim(state, new RealmRun { realm = realm, score = 3 }, worker, gearRoll: .5f);
            Check(sword.rank == trainedSword.rank && sword.cap == trainedSword.cap &&
                Mathf.Approximately(sword.progress, trainedSword.progress) &&
                Mathf.Approximately(sword.capProgress, trainedSword.capProgress) &&
                Mathf.Approximately(line.capProgress, realmCap) &&
                Mathf.Approximately(state.ManualExperience(worker, manual).experience, expected + realmStudy) &&
                JsonUtility.ToJson(state.RewardLine("sword", hero)) == heroSword,
                $"secret realm rewards the leader’s manual and major: {sword.rank}/{sword.cap}, practice {sword.progress}/{trainedSword.progress}, " +
                $"sword cap XP {sword.capProgress}/{trainedSword.capProgress}, major cap XP {line.capProgress}/{realmCap}, " +
                $"manual XP {state.ManualExperience(worker, manual).experience}/{expected + realmStudy}");

            var heroState = new GameState(data);
            heroState.Protagonist.major = "neigong";
            var heroLine = heroState.RewardLine("martial", hero);
            heroLine.cap = "A";
            Check(heroState.TryBreakthrough(cave, 1, worker: hero).Length > 0 &&
                heroLine.cap == "A" && heroLine.capProgress == 120 &&
                heroState.Protagonist.breakthroughs.Contains(cave) && pool.Count(heroState.KnowsArt) == 1, "hero leader keeps major and learns a pooled art");

            const string prose = "你和老秦一起滑下半丈。你的劍還在。你們祖師認得你師父。";
            Check(state.ExpeditionText(prose, worker) == "羅小滿和老秦一起滑下半丈。羅小滿的劍還在。你們祖師認得你師父。" &&
                state.ExpeditionText(prose, hero) == prose, "expedition address and hero regression");
            var check = new RealmChoice { label = "探路", attr = "agi", success = prose, failure = prose };
            var treasureRun = new TreasureRun { site = treasure };
            var realmRun = new RealmRun { realm = realm };
            state.ResolveTreasureStage(treasureRun, check, worker);
            SecretRealms.Resolve(state, realmRun, check, worker);
            Check(treasureRun.log.Single().Contains("羅小滿和老秦") && realmRun.log.Single().Contains("羅小滿和老秦"),
                "stored floor logs address leader");
        }

        private static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Debug.Log($"PARTYREWARD CHECK: {label}");
        }
    }
}
#endif
