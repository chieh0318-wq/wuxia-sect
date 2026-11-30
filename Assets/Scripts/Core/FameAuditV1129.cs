#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class FameAuditV1129
    {
        public static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "wuxia-s2rep-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var random = UnityEngine.Random.state;
            try
            {
                Check(directory);
                Debug.Log("[S2REP] PASS axes, gates, save migration, AI profiles, diplomacy, named aid, coerced aid and refusal, six xun");
            }
            finally
            {
                UnityEngine.Random.state = random;
                Directory.Delete(directory, true);
            }
        }

        private static void Check(string directory)
        {
            var data = GameData.Load();
            string legacy = Path.Combine(directory, "legacy.json");
            File.WriteAllText(legacy, "{\"version\":1,\"year\":1,\"month\":2,\"silver\":200,\"food\":300,\"reputation\":7,\"buildings\":[],\"disciples\":[],\"story\":{\"sectRaid\":{\"faction\":\"funiu\",\"target\":\"xiaoshan\",\"aid\":350}}}");
            var state = GameState.LoadSave(data, legacy);
            Require(state != null && state.NeutralFame == 7 && state.GoodFame == 0 && state.EvilFame == 0, "legacy migration");
            Require(state.Story.sectRaid != null && state.RaidAidUnit(state.Story.sectRaid) == null, "legacy numeric aid ignored");
            int adjusted = state.ReputationEffect(50);
            state.GainReputation(50, ReputationKind.Good);
            state.GainReputation(50, ReputationKind.Evil);
            Require(adjusted > 0 && state.GoodFame == adjusted && state.EvilFame == adjusted &&
                state.Reputation == 7 + 2 * adjusted && state.FameSpectrum == "不正不邪", "independent axes and spectrum");
            int requirement = state.Reputation;
            var shaolin = GameState.FindFaction("shaolin");
            Require(FactionFame.Of(shaolin).Orthodox && FactionFame.Of(shaolin).Total == shaolin.reputation, "keyed AI profiles");
            Require(!FactionFame.Of(GameState.FindFaction("yeyu")).Orthodox &&
                FactionFame.Of(GameState.FindFaction("heisong")).evil > 0, "mixed and bandit AI profiles");
            Require(state.DiploBlock(new DiploAction { id = "envoy", reputation = requirement }, shaolin) == null &&
                state.DiploBlock(new DiploAction { id = "envoy", reputation = requirement + 1 }, shaolin) != null, "diplomacy threshold");
            Require(state.HallRequirements(new HallData { requires = new HallRequirement { reputation = requirement } }).Single().met &&
                state.Victory.Reputation == requirement, "hall and victory gates use total");
            float gap = state.FameGap(shaolin);
            state.GainReputation(200, ReputationKind.Neutral);
            Require(state.FameGap(shaolin) > gap && state.FameGap(shaolin) > .20f, "diplomacy fame edge");
            Require(state.DiploPay(0, 0, 3, "audit") == null && state.Reputation == requirement + state.ReputationEffect(200) - 3,
                "total reputation cost");

            var fresh = new GameState(data);
            fresh.SeedAidAudit();
            var foe = GameState.FindFaction("funiu");
            var raid = new SectRaid { faction = foe.id, target = fresh.StartNode, detected = true, due = fresh.MonthStamp + 1, troops = 600 };
            fresh.Story.sectRaid = raid;
            Require(fresh.RaidBlock(RaidOrder.Reinforce) == null, "sworn ally available");
            var party = new[] { GameState.HeroId };
            var defenders = new SectCampaign(fresh, party, foe, raid).Allies.Select(u => u.Id).ToArray();
            float acceptance = fresh.RaidChance(RaidOrder.Reinforce, party[0]);
            SeedRaidRoll(acceptance, accept: true);
            string response = fresh.RunRaidOrder(RaidOrder.Reinforce, party);
            // v1129 S2C: a sworn sect sends up to three (掌門 or one 名宿 + 門人); the first named one is mirrored in aidName.
            Require(raid.aidFaction == shaolin.id && (shaolin.leader == raid.aidName || shaolin.notables.Any(n => n.name == raid.aidName)) &&
                raid.helpers.Length == 3 && raid.helpers.Count(h => h.Named) == 1, "aid from existing expert: " + response);
            var campaign = new SectCampaign(fresh, party, foe, raid);
            Require(campaign.Allies.Take(1).Select(u => u.Id).SequenceEqual(defenders) && campaign.Allies.Length == 1 + raid.helpers.Length &&
                campaign.Allies.Skip(1).All(u => u.Guest && u.BaseHealth > 0 && !string.IsNullOrEmpty(u.Rank)), "named aid enters battle with real martial stats");
            campaign.Deploy();
            Require(campaign.Allies[1].Alive, "aid deploys alive");
            campaign.Advance(false);

            string modern = Path.Combine(directory, "modern.json");
            fresh.GainReputation(10, ReputationKind.Good);
            fresh.GainReputation(10, ReputationKind.Evil);
            Require(fresh.Save(modern), "new save");
            var loaded = GameState.LoadSave(data, modern);
            Require(loaded != null && loaded.GoodFame == fresh.GoodFame && loaded.EvilFame == fresh.EvilFame &&
                loaded.NeutralFame == fresh.NeutralFame && loaded.Story.sectRaid.aidName == raid.aidName, "new save round trip");
            var orthodox = new GameState(data);
            orthodox.SeedAidAudit();
            orthodox.GainReputation(100, ReputationKind.Good);
            var refusal = new SectRaid { faction = foe.id, target = orthodox.StartNode, detected = true, due = orthodox.MonthStamp + 1 };
            orthodox.Story.sectRaid = refusal;
            int beforeRefusal = orthodox.FactionFameTotal(shaolin), attitude = orthodox.Attitude(shaolin);
            SeedRaidRoll(orthodox.RaidChance(RaidOrder.Reinforce, party[0]), accept: false);
            orthodox.RunRaidOrder(RaidOrder.Reinforce, party);
            Require(refusal.aidRequested && string.IsNullOrEmpty(refusal.aidName) &&
                orthodox.FactionFameTotal(shaolin) == beforeRefusal - 3 &&
                orthodox.Attitude(shaolin) == attitude - 6, "refusing orthodox call has costs");

            var feared = new GameState(data);
            feared.GainReputation(250, ReputationKind.Good);
            feared.GainReputation(250, ReputationKind.Evil);
            var weak = GameState.FindFaction("qinling_shanfei");
            feared.SetFactionKnown(weak.id);
            var pressured = new SectRaid { faction = foe.id, target = weak.seat, detected = true, due = feared.MonthStamp + 1 };
            feared.Story.sectRaid = pressured;
            Require(feared.RaidAidOffer(pressured)?.Contains("懾於聲望") == true &&
                feared.RaidChance(RaidOrder.Reinforce, party[0]) >= .85f, "mixed fame pressures weaker neighbor");
            loaded.Story.sectRaid = null;
            for (int i = 0; i < 6; i++) loaded.EndMonth();
            Require(loaded.Reputation == loaded.GoodFame + loaded.EvilFame + loaded.NeutralFame, "six xun preserve fame invariant");
        }

        private static void SeedRaidRoll(float acceptance, bool accept)
        {
            for (int seed = 0; seed < 1000; seed++)
            {
                UnityEngine.Random.InitState(seed);
                if ((UnityEngine.Random.value < acceptance) != accept) continue;
                UnityEngine.Random.InitState(seed);
                return;
            }
            throw new InvalidOperationException("[S2REP] unable to seed expected raid roll");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("[S2REP] " + label);
        }
    }

    public sealed partial class GameState
    {
        internal void SeedAidAudit()
        {
            SeedFactionWorld();
            var shaolin = FindFaction("shaolin");
            SetFactionKnown(shaolin.id);
            SetTie(shaolin, Diplomacy.Alliance, true);
        }
    }
}
#endif
