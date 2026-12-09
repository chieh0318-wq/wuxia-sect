#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class GateAuditV1129S3
    {
        private static void Check(bool actual, string label)
        {
            if (!actual) throw new InvalidOperationException("[S3] " + label);
            Debug.Log("[S3] ok " + label);
        }

        public static void Run()
        {
            var catalog = new BattleCatalog();
            BattleCombatant Unit(string name, int role = 0, bool player = false) => new()
            {
                name = name, gateRank = role, hp = player ? 1000 : 1, maxHp = player ? 1000 : 10,
                attack = 100, speed = player ? 100 : 1, isPlayer = player, enemyProfile = "scout"
            };

            (BattleModel model, List<BattleCombatant> field) Battle(GateMorale kind, int seed, bool named = false)
            {
                var leader = Unit("掌門", 2);
                leader.gateMorale = kind;
                if (named) leader.gateIdentity = new GatePrisoner { name = "掌門", faction = "shaolin" };
                var field = new List<BattleCombatant> { leader, Unit("長老", 1) };
                field.AddRange(Enumerable.Range(0, 10).Select(i => Unit("寨丁" + i)));
                var model = new BattleModel(new List<BattleCombatant> { Unit("主角", player: true) }, field, catalog,
                    seed, () => false, () => ("", 0, 0));
                return (model, field);
            }

            var (monastery, famous) = Battle(GateMorale.Renowned, 1);
            var (stronghold, bandit) = Battle(GateMorale.Bandit, 1);
            var (house, merchant) = Battle(GateMorale.Merchant, 1);
            var (ordinary, _) = Battle(GateMorale.Ordinary, 1);
            Check(monastery.DefenderMorale == 80 && stronghold.DefenderMorale == 45 &&
                house.DefenderMorale == 30 && ordinary.DefenderMorale == 60, "開場士氣四檔");
            Check(famous.Count == 4 && monastery.EnemyReserveCount == 8, "場上四人，其餘後備");
            monastery.Step("attack", famous[0]);
            Check(monastery.DefenderMorale == 45 && monastery.EnemyReserveCount == 7, "名門掌門倒下 −35，守軍仍力戰");
            while (!monastery.NeedsCommand) monastery.Step(null, null);
            monastery.Step("attack", famous.First(u => u.gateRank == 1));
            Check(monastery.DefenderMorale == 30, "長老倒下 −15");
            stronghold.Step("attack", bandit[0]);
            Check(stronghold.DefenderMorale == 10 && stronghold.EnemyReserveCount == 0 && !stronghold.Won, "寨丁潰散，長老仍守");
            house.Step("attack", merchant[0]);
            Check(house.Won && house.EnemyReserveCount == 0 && house.GateOutcomes.Count == 0,
                "商幫投降可結束戰鬥，無名者不入監");
            var outcomes = new HashSet<string>();
            for (int seed = 0; seed < 512 && outcomes.Count < 2; seed++)
            {
                var (fight, field) = Battle(GateMorale.Renowned, seed, true);
                fight.Step("attack", field[0]);
                var person = fight.GateOutcomes.Single();
                outcomes.Add(person.disposition);
                if (fight.DefenderMorale != (person.disposition == "dead" ? 30 : 45))
                    throw new InvalidOperationException("[S3] 掌門陣亡與敗陣的士氣扣減");
            }
            Check(outcomes.SetEquals(new[] { "dead", "captured" }), "具名者陣亡與捕獲兩種結果");
            var guard = Unit("掌門", 2, player: true);
            guard.hp = 1;
            guard.speed = 1;
            guard.gateMorale = GateMorale.Ordinary;
            var raider = Unit("來犯武士");
            raider.speed = 100;
            raider.personalArts = true;
            var counter = new BattleModel(new List<BattleCombatant> { guard },
                new List<BattleCombatant> { raider }, catalog, 3, () => false, () => ("", 0, 0));
            Check(counter.DefenderMorale == 60, "玩家守山沿用同一套士氣");
            for (int i = 0; i < 4 && !counter.Finished; i++)
                counter.Step(counter.NeedsCommand ? "defend" : null, null);
            Check(counter.Finished && !counter.Won && counter.DefenderMorale == 25
                && counter.GateOutcomes.Count == 0, "本門掌門倒下 −35，未生永久傷亡名單");
            Prisoners();
            ResgangAssault();
            Debug.Log("[S3] PASS");
        }

        private static void ResgangAssault()
        {
            var map = WorldMapData.Load();
            var waterBandits = GameState.FindFaction("huainan_shuifei");
            foreach (string home in new[] { "hongzhou", "yishan" })
            {
                var state = new GameState(GameData.Load());
                state.Story.mapNode = home;
                state.FactionWorld.realms = new[] { new FactionRealm
                {
                    id = waterBandits.id, holdings = new[] { "jingzhou", "hongzhou", "yishan" }
                } };
                state.RegisterHomeTerritory();
                Check(state.Story.heldNodes.Contains(home) && !state.FactionControllers(map.Nodes[home]).Any()
                    && state.CampaignBlock(map.Nodes[home], null) == "此處由本門守備。", home + " is player-held and cannot be attacked");
                Check(state.FactionWorld.realms[0].holdings.SequenceEqual(new[] { "jingzhou" })
                    && !waterBandits.Controls("hongzhou") && !waterBandits.Controls("yishan"), "water bandits hold Jiangling only");
            }

            var expedition = new GameState(GameData.Load());
            expedition.Story.mapNode = "hongzhou";
            expedition.RegisterHomeTerritory();
            foreach (var line in expedition.Protagonist.lines) line.rank = "C";
            expedition.RefillAp();
            var port = map.Nodes["jingzhou"];
            var party = new[] { GameState.HeroId };
            Check(expedition.CommitMapTravel(party, 1, port.id), "commit expedition travel");
            expedition.PartyNode = port.id;
            int ap = expedition.ActionPoints;
            int uses = AssignmentSystem.Remaining(expedition, GameState.HeroId);
            Check(expedition.AssaultPartyBlock(port, waterBandits, party) == null
                && expedition.ActionPoints == ap
                && AssignmentSystem.Remaining(expedition, GameState.HeroId) == uses, "opening or cancelling aid is free");
            Check(expedition.BeginAssault(port, waterBandits, party, "拒戰") == "拒戰"
                && expedition.ActionPoints == ap
                && AssignmentSystem.Remaining(expedition, GameState.HeroId) == uses, "refusal preserves AP and attendance");
            Check(expedition.BeginAssault(port, waterBandits, party, null) == null
                && expedition.ActionPoints == ap - 2
                && AssignmentSystem.Remaining(expedition, GameState.HeroId) == uses, "same-xun assault reuses march attendance");
        }

        private static void Prisoners()
        {
            var data = GameData.Load();
            var state = new GameState(data);
            GatePrisoner Make(string faction, string name) => new()
            {
                faction = faction, name = name, gender = "男", rank = "B", disposition = "captured"
            };
            var elder = Make("shaolin", "測試長老");
            var merchant = Make("sute", "測試護院");
            var third = Make("taihang", "測試寨勇");
            state.TakeGatePrisoners(new[] { elder, merchant, third });
            Check(state.PersuadePrisonerChance(elder, true) < state.PersuadePrisonerChance(merchant, false),
                "名門難勸，銀兩提高機率");
            state.ResolvePrisoner(elder, PrisonerOrder.Hold, false, 0);
            Check(elder.held, "收押");
            state.GainReputation(50, ReputationKind.Good);
            int good = state.GoodFame, evil = state.EvilFame, relation = state.Attitude(GameState.FindFaction(elder.faction));
            state.ResolvePrisoner(elder, PrisonerOrder.Execute, false, 0);
            Check(elder.disposition == "dead" && state.GoodFame < good && state.EvilFame > evil
                && state.Attitude(GameState.FindFaction(elder.faction)) < relation, "處斬名門損善名與態度");
            state.ResolvePrisoner(third, PrisonerOrder.Release, false, 0);
            Check(third.disposition == "released", "釋放");
            state.ResolvePrisoner(merchant, PrisonerOrder.Hold, false, 0);
            var (_, member) = state.ResolvePrisoner(merchant, PrisonerOrder.Persuade, false, 0);
            Check(member?.loyalty == 22 && state.CanRefuseBattle(member, 0), "關押後勸入及拒戰");
            Check(GameState.LoyaltyFactor(20) is > .55f and < .56f
                && GameState.LoyaltyFactor(55) is > .79f and < .81f && GameState.LoyaltyFactor(70) == 1f, "忠誠三檔");
            merchant.strainedMonth = state.MonthStamp - 1;
            var report = new MonthlyReport();
            state.UpdatePrisonerLoyalty(report, () => 0);
            Check(!state.Disciples.Contains(member) && merchant.disposition == "released"
                && report.Lines.Count == 1, "低忠誠受差遣，舊門接回");
            var deserter = Make(merchant.faction, merchant.name);
            state.TakeGatePrisoners(new[] { deserter });
            var (_, second) = state.ResolvePrisoner(deserter, PrisonerOrder.Persuade, false, 0);
            Check(second?.loyalty == 34, "未關押直接勸入的忠誠");
            deserter.strainedMonth = state.MonthStamp - 1;
            state.UpdatePrisonerLoyalty(report, () => .13f);
            Check(!state.Disciples.Contains(second) && deserter.disposition == "departed"
                && report.Lines.Count == 2, "低忠誠受差遣，單獨夜遁");
            string path = @"C:\Dev\wuxia-ops\v1129_s3_save_audit.json";
            Check(state.Save(path), "新存檔可寫");
            Check(GameState.LoadSave(data, path)?.GatePrisoners.Length == 3, "新存檔可讀俘虜記錄");
            File.WriteAllText(path, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path),
                "\"gatePrisoners\"\\s*:\\s*\\[[^\\]]*\\],?", ""));
            var old = GameState.LoadSave(data, path);
            Check(old != null && old.GatePrisoners.Length == 0 && old.Save(path), "缺俘虜欄位的舊存檔可讀可存");
        }
    }
}
#endif
