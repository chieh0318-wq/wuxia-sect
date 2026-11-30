using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 S: state of the 包圍網 (a coalition of nearby rival realms against a fast-growing player).
    /// Missing in old saves → JsonUtility gives an empty league (no members, never formed).
    /// </summary>
    [Serializable] public sealed class SiegeLeague
    {
        public string leader = "";
        public string[] members = Array.Empty<string>();
        /// <summary>Members that broke and fled; easier to assault until <see cref="shakenUntil"/>.</summary>
        public string[] shaken = Array.Empty<string>();
        public int formed, until, nextWave, nextTry, repelled, shakenUntil;
        public int formedCount, waves, broken, expired;
        public bool Active => members is { Length: > 0 };
    }

    public sealed partial class StoryProgress
    {
        /// <summary>v1129 S: absolute 旬 stamp from which the next 攻山 is allowed (安撫 after a conquest). Old saves: 0.</summary>
        public int siegeReadyXun;
    }

    public sealed partial class GameState
    {
        // ── 包圍網 rules (v1129 S, small & explicit) ──
        // Forms when the player holds ≥ 5 / 11 / 17 strongholds (one league at a time) and ≥ 2 rival realms within
        // 45 days of any player stronghold are not bound to the player by pact / alliance / vassalage. Members stop
        // fighting each other (a 「league」 accord) and every 3 months they send one
        // joint army at the player stronghold nearest the leader. The league breaks when the player repels 3 of its
        // attacks or takes a member's seat — the members are 「驚潰」 for 12 months (−0.2 assault difficulty, −30%
        // troops), which is the late-game breakthrough. Otherwise it dissolves after 24 months.
        internal const int LeagueFirstHeld = 5, LeagueStepHeld = 6, LeagueMonths = 24, LeagueWaveMonths = 3,
            LeagueRepelToBreak = 3, LeagueShakenMonths = 12, LeagueMaxMembers = 4, LeagueReachDays = 45;

        internal SiegeLeague League => FactionWorld.league ??= new SiegeLeague();
        internal bool InLeague(string factionId) => League.Active && League.members.Contains(factionId);
        internal bool LeagueShaken(string factionId) => MonthStamp < League.shakenUntil && League.shaken.Contains(factionId);

        /// <summary>
        /// v1129 S: difficulty of the turn-based 攻山 battle (shared by GameBootstrap.Campaign and the balance sim).
        /// Before: 0.85 + strength/160 only (static data; the boss scales with the party, so the hero's growth never
        /// mattered). Now also: the realm's built defenses (up to +0.2), the leader's rank vs the hero's 主修
        /// (±0.06 per tier), 包圍網 membership (+0.1) and a broken league (−0.2).
        /// </summary>
        internal float AssaultDifficulty(MapFaction foe)
        {
            if (foe == null) return 1f;
            float diff = Mathf.Clamp(0.85f + EffectiveFactionStrength(foe) / 160f, 0.85f, 1.45f);
            var realm = Realm(foe.id);
            if (realm != null) diff += Mathf.Clamp(realm.defenses - 15, 0, 90) / 450f;
            if (!string.IsNullOrEmpty(foe.leaderRank))
                diff += AssaultRankStep * (RankSystem.Index(foe.leaderRank) - HeroMajorTier);
            if (InLeague(foe.id)) diff += .1f;
            if (LeagueShaken(foe.id)) diff -= .2f;
            return Mathf.Clamp(diff, .75f, 1.6f);
        }

        internal static float AssaultRankStep = .06f;

        // ── 攻山門檻 & 安撫 (v1129 S) ──
        // The 攻山 battle scales with the party, so a full party wins ~100% at any difficulty (BattleSimV1126e: 首領
        // 100%, 首領・吃緊 76–100%). Without another gate the sim held 12 strongholds in year 1 and 22 in year 2.
        // Two explicit rules tie expansion to the hero's growth instead:
        //  1. 叩關: the hero's 主修 must be at least the enemy leader's rank − 1 (bandit chiefs C/B: always open;
        //     伏牛 S: A+; 華嶽／少林 SS: S).
        //  2. 安撫: after taking a stronghold the party settles it before marching on — 3 months at 主修 A, 2 at A+,
        //     1 at S, none from SS (威名所至，望風而降); +1 month while a 包圍網 stands, −1 while its members are 驚潰.
        internal const int SiegeRankGap = 1;

        internal int XunStamp => MonthStamp * XunPerMonth + XunIndex;

        internal int ConsolidationMonths()
        {
            int months = Mathf.Clamp(3 - (HeroMajorTier - RankSystem.Index("A")), 0, 3);
            if (League.Active) months++;
            if (MonthStamp < League.shakenUntil) months--;
            return Mathf.Max(0, months);
        }

        internal void StartConsolidation() => Story.siegeReadyXun = XunStamp + ConsolidationMonths() * XunPerMonth;

        /// <summary>Null when the hero may assault <paramref name="foe"/> now.</summary>
        internal string SiegeBlock(MapFaction foe)
        {
            if (foe == null) return null;
            int wait = Story.siegeReadyXun - XunStamp;
            if (wait > 0) return $"新得據點尚待安撫，{wait} 旬後方可再攻山。";
            if (!string.IsNullOrEmpty(foe.leaderRank) &&
                HeroMajorTier < RankSystem.Index(foe.leaderRank) - SiegeRankGap && !LeagueShaken(foe.id))
                return $"{(string.IsNullOrWhiteSpace(foe.leader) ? foe.Label + "掌門" : foe.leader)}武功（{foe.leaderRank}）遠在你之上，" +
                    $"主修須達 {RankSystem.At(RankSystem.Index(foe.leaderRank) - SiegeRankGap)} 方能叩關。";
            return null;
        }

        internal int AssaultEnemyCount(MapFaction foe) => Mathf.Clamp(3 + EffectiveFactionStrength(foe) / 22, 4, 10);

        /// <summary>v1129 S: a conquered node leaves every AI realm (it used to stay in their holdings and income).</summary>
        internal void OnPlayerConquered(string nodeId)
        {
            if (FactionWorld.realms == null || string.IsNullOrEmpty(nodeId)) return;
            foreach (var realm in FactionWorld.realms.Where(r => r.holdings != null && r.holdings.Contains(nodeId)))
            {
                bool seat = FindFaction(realm.id)?.seat == nodeId;
                realm.holdings = realm.holdings.Where(id => id != nodeId).ToArray();
                realm.troops = Mathf.Max(20, Mathf.RoundToInt(realm.troops * .8f));
                if (!Active(realm))
                {
                    realm.patron = HeroId;
                    FactionWorld.annexations++;
                    FactionWorld.accords = FactionWorld.accords.Where(a => !Involves(a, realm.id)).ToArray();
                }
                if (InLeague(realm.id) && (seat || !Active(realm))) BreakLeague($"{NameOf(realm.id)}根本之地失守");
            }
        }

        /// <summary>v1129 S: a player stronghold lost to an invasion is garrisoned by the attacker.</summary>
        internal void ReturnNodeToRealm(string nodeId, string factionId)
        {
            var realm = Realm(factionId);
            if (realm == null || string.IsNullOrEmpty(nodeId)) return;
            realm.holdings = (realm.holdings ?? Array.Empty<string>()).Append(nodeId).Distinct().ToArray();
            if (realm.patron == HeroId) realm.patron = null;
        }

        internal void LeagueRepelled(string factionId)
        {
            if (!InLeague(factionId)) return;
            if (++League.repelled >= LeagueRepelToBreak) BreakLeague("聯軍屢攻不下");
        }

        private void BreakLeague(string reason)
        {
            var league = League;
            if (!league.Active) return;
            foreach (string id in league.members)
            {
                var realm = Realm(id);
                if (realm != null) realm.troops = Mathf.Max(20, Mathf.RoundToInt(realm.troops * .7f));
                if (FindFaction(id) is MapFaction f) ShiftAttitude(f, 10);
            }
            FactionWorld.accords = FactionWorld.accords.Where(a => a.kind != "league").ToArray();
            league.shaken = league.members;
            league.shakenUntil = MonthStamp + LeagueShakenMonths;
            league.members = Array.Empty<string>();
            league.broken++;
            league.nextTry = MonthStamp + 6;
            int fameBefore = Reputation;
            Apply(new Yield { reputation = 12 });
            pendingLeagueNews.Add($"【包圍網瓦解】{reason}，聯軍諸派驚潰，一年內士氣不振（攻山較易）。聲望 +{Reputation - fameBefore}。");
        }

        private readonly List<string> pendingLeagueNews = new();

        /// <summary>Called once per month from <see cref="FactionMonth"/>.</summary>
        private void SiegeLeagueMonth(List<string> news)
        {
            var league = League;
            news.AddRange(pendingLeagueNews);
            pendingLeagueNews.Clear();
            int held = Story.heldNodes?.Length ?? 0;
            if (league.Active)
            {
                league.members = league.members.Where(id => Active(Realm(id))).ToArray();
                if (league.members.Length < 2 || MonthStamp >= league.until)
                {
                    league.members = Array.Empty<string>();
                    FactionWorld.accords = FactionWorld.accords.Where(a => a.kind != "league").ToArray();
                    league.expired++;
                    league.nextTry = MonthStamp + 6;
                    news.Add("【包圍網】聯軍久攻無功，各派陸續撤兵，包圍網自行瓦解。");
                    return;
                }
                if (MonthStamp < league.nextWave) return;
                league.nextWave = MonthStamp + LeagueWaveMonths;
                // One joint army per wave: every able member sends 65% of its marching strength under the league
                // leader's banner at the player stronghold nearest to the leader (separate small raids were always
                // repelled — 100% in the sim).
                var senders = league.members.Select(Realm).Where(r => r != null && r.food >= 30 &&
                    Story.sectRaid?.faction != r.id && !FactionWorld.invasions.Any(x => x.faction == r.id)).ToArray();
                if (senders.Length == 0) return;
                int joint = 0;
                foreach (var realm in senders)
                {
                    int part = Mathf.Max(40, MarchingStrength(realm) * 13 / 20);
                    realm.troops = Mathf.Max(20, realm.troops - part / 4);
                    realm.food = Mathf.Max(0, realm.food - 20);
                    joint += part;
                    FactionWorld.playerAttacks++;
                }
                string commander = senders.Any(r => r.id == league.leader) ? league.leader : senders[0].id;
                string goal = NearestPlayerStronghold(FindFaction(commander).seat);
                var army = new SectRaid
                {
                    faction = commander, target = goal, troops = joint, due = MonthStamp + 2,
                    detected = WarWorks("spy_lodge") + WarWorks("watchtower") > 0
                };
                if (Story.sectRaid == null) Story.sectRaid = army;
                else FactionWorld.invasions = FactionWorld.invasions.Append(army).ToArray();
                FactionWorld.raids++;
                league.waves++;
                news.Add($"【包圍網】{string.Join("、", senders.Select(r => NameOf(r.id)))}聯軍 {joint} 人，由{NameOf(commander)}統領，直指{WarNode(goal)}。");
                return;
            }
            int threshold = LeagueFirstHeld + LeagueStepHeld * league.formedCount;
            if (held < threshold || MonthStamp < league.nextTry) return;
            var map = FactionMap;
            var owned = OwnedStrongholds();
            var candidates = FactionWorld.realms.Where(r => Active(r) && r.patron != HeroId)
                .Select(r => (realm: r, faction: FindFaction(r.id)))
                .Where(e => e.faction != null && !e.faction.Court && !e.faction.special && e.faction.type != "foreign" &&
                    e.realm.id != Story.patronFaction &&
                    !HasTie(e.realm.id, Diplomacy.Pact | Diplomacy.Alliance | Diplomacy.Merged | Diplomacy.Vassal) &&
                    Attitude(e.faction) <= 20)
                .Select(e => (e.realm, e.faction, days: owned.Min(n => map.Route(e.faction.seat, n)?.Days ?? 999)))
                .Where(e => e.days <= LeagueReachDays)
                .OrderBy(e => e.days - LeagueFamePriority(e.faction)).ThenByDescending(e => e.realm.troops).Take(LeagueMaxMembers).ToArray();
            if (candidates.Length < 2) { league.nextTry = MonthStamp + 3; return; }
            league.members = candidates.Select(c => c.realm.id).ToArray();
            league.leader = candidates.OrderByDescending(c => c.realm.troops + c.realm.martial).First().realm.id;
            league.formed = MonthStamp;
            league.until = MonthStamp + LeagueMonths;
            league.nextWave = MonthStamp + 1;
            league.repelled = 0;
            league.formedCount++;
            for (int i = 0; i < candidates.Length; i++)
            {
                ShiftAttitude(candidates[i].faction, -20);
                for (int j = i + 1; j < candidates.Length; j++)
                    MakeAccord(candidates[i].realm.id, candidates[j].realm.id, "league", LeagueMonths);
            }
            news.Add($"【包圍網】{NameOf(league.leader)}登高一呼，{string.Join("、", candidates.Select(c => c.faction.Label))}歃血為盟，" +
                $"合力圍堵本門（據點 {held} 處）。擊退三次聯軍或攻下盟中一派山門，包圍網即潰。");
        }

        private string NearestPlayerStronghold(string from)
        {
            var map = FactionMap;
            return OwnedStrongholds().OrderBy(n => map.Route(from, n)?.Days ?? 999).First();
        }

        // ── living sandbox: building / rumour effects (were text only) ──
        private void AiBuildingGrowth(string factionId, string building)
        {
            var realm = Realm(factionId);
            if (realm == null) return;
            switch (building)
            {
                case "quarters": realm.troops += 15; break;
                case "smith": case "library": realm.martial += 2; break;
                case "infirmary": realm.defenses = Mathf.Min(90, realm.defenses + 3); break;
                // v1129 S2ECON: respect the economy-house cap (the flat 9000 snapped 商幫／世家 treasuries down to 9000).
                default: realm.silver = Mathf.Max(realm.silver, Mathf.Min(SilverCap(factionId), realm.silver + 15)); realm.food = Mathf.Min(9000, realm.food + 15); break;
            }
            FactionWorld.aiGrowth++;
        }

        private bool AiRumourTrade(string a, string b)
        {
            if (!Active(Realm(a)) || !Active(Realm(b)) || Protected(a, b)) return false;
            MakeAccord(a, b, "trade", 6);
            FactionWorld.aiAccords++;
            return true;
        }

        private bool AiRumourArt(string a)
        {
            var realm = Realm(a);
            if (!Active(realm)) return false;
            realm.martial += 3;
            return true;
        }

        private bool AiRumourRift(string a, string b)
        {
            var accord = FactionWorld.accords.FirstOrDefault(x => x.kind == "trade" && Involves(x, a) && Involves(x, b));
            if (accord == null) return false;
            FactionWorld.accords = FactionWorld.accords.Where(x => x != accord).ToArray();
            return true;
        }
    }
}
