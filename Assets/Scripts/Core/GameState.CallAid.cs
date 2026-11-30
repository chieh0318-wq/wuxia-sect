using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class StoryProgress
    {
        public StoryValue[] aidRefusalPenalties;
    }

    public sealed partial class GameState
    {
        private const int AidFameLead = 25;

        internal int FactionFameTotal(MapFaction faction) =>
            Mathf.Max(0, FactionFame.Of(faction).Total - ValueOf(Story.aidRefusalPenalties ?? Array.Empty<StoryValue>(), faction.id));

        private MapFaction AidFaction(SectRaid raid)
        {
            if (raid == null) return null;
            SeedFactionWorld();
            return FactionMap.Factions
                .Where(f => f.id != raid.faction && !f.Court && IsFactionKnown(f.id) &&
                    !HasTie(f.id, Diplomacy.Merged) && !InLeague(f.id) && Active(Realm(f.id)) &&
                    AidExpert(f).name != null)
                .Select(f => (faction: f, pledged: HasTie(f.id, Diplomacy.Pact | Diplomacy.Alliance),
                    distance: FactionMap.Route(f.seat, raid.target)?.Days ?? int.MaxValue))
                .Where(e => e.pledged || (e.distance <= LeagueReachDays &&
                    Reputation - FactionFameTotal(e.faction) >= AidFameLead))
                .OrderByDescending(e => e.pledged).ThenByDescending(e => AidAcceptance(e.faction))
                .ThenBy(e => e.distance).Select(e => e.faction).FirstOrDefault();
        }

        private static (string name, string rank) AidExpert(MapFaction faction)
        {
            var notable = (faction.notables ?? Array.Empty<FactionNotable>())
                .Where(n => !string.IsNullOrWhiteSpace(n?.name) && !string.IsNullOrWhiteSpace(n.rank))
                .OrderByDescending(n => RankSystem.Index(n.rank)).FirstOrDefault();
            if (notable != null) return (notable.name, notable.rank);
            if (!string.IsNullOrWhiteSpace(faction.leader) && !string.IsNullOrWhiteSpace(faction.leaderRank))
                return (faction.leader, faction.leaderRank);
            return (null, null);
        }

        private float AidGoodwill => Mathf.Min(.2f, Mathf.Max(0, GoodFame - EvilFame) * .004f);

        private bool AidPressured(MapFaction faction) => Reputation - FactionFameTotal(faction) >= AidFameLead &&
            (!HasTie(faction.id, Diplomacy.Pact | Diplomacy.Alliance) || FameSpectrum == "不正不邪");

        private float AidAcceptance(MapFaction faction)
        {
            float trust = Attitude(faction) * .003f + AidGoodwill;
            float willingness = (HasTie(faction.id, Diplomacy.Pact | Diplomacy.Alliance) ? .72f : .50f) + trust;
            if (AidPressured(faction)) willingness = Mathf.Max(.88f, willingness + Mathf.Min(.10f, EvilFame * .002f));
            return Mathf.Clamp(willingness, .15f, .98f);
        }

        internal string RaidAidOffer(SectRaid raid)
        {
            var faction = AidFaction(raid);
            if (faction == null) return null;
            return $"可請 {faction.Label}・{AidExpert(faction).name}（{(AidPressured(faction) ? "懾於聲望" : "願守盟約")}）";
        }

        internal float RaidAidChance(SectRaid raid, string worker)
        {
            var faction = AidFaction(raid);
            if (faction == null) return 0;
            return Mathf.Clamp(AidAcceptance(faction) +
                AttributeSystem.CheckBonus(AssignmentSystem.Attribute(this, worker, "cha")), .15f, .98f);
        }

        private string CallRaidAid(SectRaid raid, string worker)
        {
            var faction = AidFaction(raid);
            if (faction == null) return "無高手可應召。";
            raid.aidRequested = true;
            if (UnityEngine.Random.value >= RaidAidChance(raid, worker))
            {
                if (GoodFame >= 30 && GoodFame > EvilFame * 2)
                {
                    int loss = Mathf.Min(3, FactionFameTotal(faction));
                    SetValue(ref Story.aidRefusalPenalties, faction.id, loss, true, clamp: false);
                    ShiftAttitude(faction, -6);
                    return $"{faction.Label}拒絕名門相召，江湖聲望 −{loss}、態度 −6。";
                }
                ShiftAttitude(faction, -2);
                return $"{faction.Label}婉拒出援，態度 −2。";
            }

            var expert = AidExpert(faction);
            raid.aidFaction = faction.id;
            raid.aidName = expert.name;
            raid.aidRank = expert.rank;
            if (AidPressured(faction)) return $"{faction.Label}懾於本派聲望，{expert.name}將出戰。";
            int gain = AidGoodwill > 0 ? 4 : 2;
            ShiftAttitude(faction, gain);
            return $"{faction.Label}派遣{expert.name}相助，態度 +{gain}。";
        }

        internal static WarUnit RaidAidUnit(SectRaid raid)
        {
            if (string.IsNullOrEmpty(raid?.aidName)) return null;
            int rank = RankSystem.Index(raid.aidRank);
            var faction = FindFaction(raid.aidFaction);
            return new WarUnit
            {
                Id = "raid_aid:" + raid.aidFaction, Name = raid.aidName, Rear = true,
                Portrait = faction?.leader == raid.aidName ? faction.PortraitId : null,
                Kind = TroopKind.Disciples, Qi = raid.counter == "謠言惑眾" ? 15 : 30,
                BaseHealth = 85 + rank * 12,
                Attack = 15 + rank * 4, Defense = 4 + rank, Speed = 12 + rank
            };
        }
    }
}
