#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class SandboxAuditV1129S5
    {
        public static void Run()
        {
            var data = GameData.Load();
            var state = new GameState(data);
            var catalog = new BattleCatalog();
            var faction = GameState.FindFaction("huayue");
            var assault = state.AssaultBattleRequest(faction);
            var realm = RealmContent.Battle(SecretRealms.All.First(r => r.boss != null).boss, BattleGround.MountainGate);
            var party = new[] { GameState.HeroId }.Concat(Enumerable.Range(0, 9).Select(i =>
            {
                var recruit = new DiscipleData { id = "s5-audit-" + i, name = "弟子" + i, rank = "A", cap = "A+" };
                state.Disciples.Add(recruit);
                return recruit.id;
            })).ToArray();

            foreach (var request in new[] { assault, realm })
            {
                request.expeditionParty = party.Take(3).ToArray();
                var first = BattleSetup.Create(state, request, catalog);
                request.expeditionParty = party;
                var second = BattleSetup.Create(state, request, catalog);
                Require(first.party.Count == 3 && second.party.Count == 10, "different party counts");
                Require(first.enemies.Select(Stats).SequenceEqual(second.enemies.Select(Stats)), "enemy stats independent of player party");
                Require(first.enemies.All(e => e.RankLabel.Contains(e.rank)), "HUD uses battle rank");
                string preview = state.SandboxOpposition(request);
                Require(preview.Contains(first.enemies[0].rank) &&
                    first.enemies.Where(e => e.gateRank == 1).All(e => preview.Contains(e.name + e.RankLabel)),
                    "preview uses battle rank");
                Debug.Log($"[S5] {request.enemyLeadName} 3/10: {Stats(first.enemies[0])}");
                foreach (var notable in first.enemies.Where(e => e.gateRank == 1))
                    Debug.Log($"[S5] 名宿 3/10: {Stats(notable)}");
            }
            Require(BattleSetup.EnemyRoster(state, assault, catalog).Any(e => e.gateRank == 1), "assault includes named elder");

            var before = state.SandboxRanks();
            var realmBefore = state.SandboxRealmRanks();
            for (int xun = 0; xun < 108; xun++) state.EndMonth();
            var after = state.SandboxRanks();
            var promoted = before.Keys.Where(id => RankSystem.Index(after[id]) > RankSystem.Index(before[id])).ToArray();
            var realmAfter = state.SandboxRealmRanks();
            Require(promoted.Any(id => id.StartsWith("faction:")) && realmBefore.Any(entry =>
                RankSystem.Index(realmAfter[entry.Key]) > RankSystem.Index(entry.Value)), "faction and realm fighters advance");
            var boss = state.SandboxEncounterRoster(realm)[0];
            Require(state.FighterRank(boss) == realmAfter[boss.id], "realm roster uses advanced grade");
            Debug.Log($"[S5] {boss.name} over three years: {realmBefore[boss.id]}→{realmAfter[boss.id]}.");
            Debug.Log($"[S5] Promoted in three years: {promoted.Length}/{before.Count}; "
                + string.Join("、", promoted.Take(5).Select(id => $"{id} {before[id]}→{after[id]}")));
            string save = Path.Combine(Path.GetTempPath(), "wuxia-v1129-s5-audit-" + Guid.NewGuid() + ".json");
            try
            {
                Require(state.Save(save), "save fighter records");
                var restored = GameState.LoadSave(data, save);
                var restoredRanks = restored?.SandboxRanks();
                Require(restoredRanks != null && after.All(entry => restoredRanks[entry.Key] == entry.Value),
                    "fighter ranks survive reload");
                File.WriteAllText(save, "{\"version\":1,\"year\":1,\"month\":1,\"buildings\":[],\"disciples\":[]}");
                Require(GameState.LoadSave(data, save) != null && File.ReadAllText(save).Contains("sandboxRoster"),
                    "old save is upgraded on load");
            }
            finally { File.Delete(save); }
            Debug.Log("[S5] Sandbox audit passed.");
        }

        private static string Stats(BattleCombatant unit) =>
            $"{unit.memberId} {unit.name}{unit.RankLabel} HP={unit.maxHp} ATK={unit.attack}/{unit.internalAttack} "
            + $"DEF={unit.outerDefense}/{unit.innerDefense} SPD={unit.speed}";

        private static void Require(bool passed, string check)
        {
            if (!passed) throw new InvalidOperationException("[S5] " + check);
        }
    }
}
#endif
