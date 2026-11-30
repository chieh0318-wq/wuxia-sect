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
        // ── v1129 S2C ── (missing in older saves → defaults; NormalizeLeague fills founders / caps until)
        /// <summary>Who is besieged: "" (old saves) or <see cref="GameState.HeroId"/> = the player, else an AI realm id.</summary>
        public string target = "";
        /// <summary>Number of member sects when the league formed (the 1/3 attrition rule counts against this).</summary>
        public int founders;
        /// <summary>The player accepted the league's invitation (only for an AI target).</summary>
        public bool playerJoined;
        /// <summary>Every AI realm a league has formed against (its 5 / 11 / 17 threshold steps per target).</summary>
        public string[] aiTargets = Array.Empty<string>();
        /// <summary>Wave number of the last counted repulse (an AI target repels one wave once, however many members failed).</summary>
        public int repelWave = -1;
        /// <summary>How the last league ended: time / dwindle / repel / fallen. Counters for the sim and the audit.</summary>
        public string lastEnd = "";
        public int timedOut, dwindled, aiFormed, playerJoins, aiBroken;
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
        // v1129 S2C: LeagueMonths 24 → 12 (「最多維持一年，大家就要去忙各自的事」). Three ways a league ends:
        //  · 12 months pass → members go home; NOT 驚潰, no fame, no troop loss.
        //  · members fall below the founding count by MORE than a third (4 → 2 ends it; 3 → 2 is exactly 1/3 and holds)
        //    — a member persuaded out (diplomacy tie with the target) or beaten (lost its seat / every holding); NOT 驚潰.
        //  · the target repels 3 waves → the old 驚潰 break (kept as is).
        // The target may be the player OR an AI realm that is the strongest or is expanding by force; the player may join
        // a league against an AI realm. Fame never cancels a league.
        internal const int LeagueFirstHeld = 5, LeagueStepHeld = 6, LeagueMonths = 12, LeagueWaveMonths = 3,
            LeagueRepelToBreak = 3, LeagueShakenMonths = 12, LeagueMaxMembers = 4, LeagueReachDays = 45;
        /// <summary>v1129 S2C: an AI realm that took a holding by war within this many months counts as 「用武力擴張」.</summary>
        internal const int LeagueForceMonths = 12;

        internal SiegeLeague League => FactionWorld.league ??= new SiegeLeague();
        internal bool InLeague(string factionId) => League.Active && League.members.Contains(factionId);
        /// <summary>v1129 S2C: the active league is aimed at the player (old saves have an empty target).</summary>
        internal bool LeagueTargetsPlayer => League.Active && (string.IsNullOrEmpty(League.target) || League.target == HeroId);
        /// <summary>v1129 S2C: <paramref name="factionId"/> is the AI realm currently besieged by the league.</summary>
        internal bool LeagueBesieged(string factionId) => League.Active && !string.IsNullOrEmpty(factionId) &&
            League.target == factionId && factionId != HeroId;

        /// <summary>
        /// v1129 S2C old-save migration: a league saved before S2C has no founding count (use its current members) and may
        /// carry a 24-month deadline (cap it at formed + 12).
        /// </summary>
        internal void NormalizeLeague()
        {
            var league = League;
            league.members ??= Array.Empty<string>();
            league.shaken ??= Array.Empty<string>();
            league.aiTargets ??= Array.Empty<string>();
            league.target ??= "";
            league.lastEnd ??= "";
            if (!league.Active) return;
            if (league.founders <= 0) league.founders = league.members.Length;
            if (league.until > league.formed + LeagueMonths) league.until = league.formed + LeagueMonths;
        }

        /// <summary>v1129 S2C: true when the league must disband for attrition (lost MORE than a third of its founders).</summary>
        internal static bool LeagueDwindled(int founders, int remaining) => founders > 0 && 3 * (founders - remaining) > founders;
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
            if (LeagueTargetsPlayer) months++; // v1129 S2C: only a league aimed at the player slows the settling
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
            if (League.playerJoined && InLeague(foe.id))
                return $"本門已與{foe.Label}同列包圍網，盟約未散，不可同室操戈。";
            if (!string.IsNullOrEmpty(foe.leaderRank) &&
                HeroMajorTier < RankSystem.Index(foe.leaderRank) - SiegeRankGap && !LeagueShaken(foe.id))
                return $"{(string.IsNullOrWhiteSpace(foe.leader) ? foe.Label + "掌門" : foe.leader)}武功（{foe.leaderRank}）遠在你之上，" +
                    $"主修須達 {RankSystem.At(RankSystem.Index(foe.leaderRank) - SiegeRankGap)} 方能叩關。";
            return null;
        }

        internal static GateMorale GateMoraleFor(MapFaction foe) => foe.id switch
        {
            "shaolin" or "emei" or "louguan" or "chicheng" or "zhurong" or "wulong" => GateMorale.Renowned,
            "sute" or "yanbang" or "nongchao" or "cuishi" => GateMorale.Merchant,
            _ => foe.type == "bandit" ? GateMorale.Bandit : GateMorale.Ordinary
        };

        internal int AssaultEnemyCount(MapFaction foe) => Math.Max(
            11 + Mathf.Clamp(EffectiveFactionStrength(foe) / 22, 0, 5), 1 + DefenderNotables(foe).Length + 3);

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
                // v1129 S2C: a member that lost its seat drops out (「被打爆」) — the league ends only if that leaves it more
                // than a third short of its founders (no 驚潰). An AI target that lost everything ends the league.
                if (InLeague(realm.id) && (seat || !Active(realm))) LeagueDrop(realm.id, "fallen");
                else if (LeagueBesieged(realm.id) && !Active(realm)) EndLeague("fallen", LeagueText.TargetFell(NameOf(realm.id)));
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

        /// <summary>
        /// A league wave was repelled by its target. For an AI target each wave counts once however many members failed
        /// (<see cref="SiegeLeague.repelWave"/>). Three repulses → the old 驚潰 break.
        /// </summary>
        internal void LeagueRepelled(string factionId)
        {
            if (!InLeague(factionId)) return;
            var league = League;
            if (!LeagueTargetsPlayer)
            {
                if (league.repelWave == league.waves) return;
                league.repelWave = league.waves;
            }
            if (++league.repelled >= LeagueRepelToBreak)
                BreakLeague(LeagueTargetsPlayer ? "聯軍三度攻山不下" : $"{NameOf(league.target)}三度擊退聯軍");
        }

        /// <summary>The 擊退三次 break: members are 驚潰 for a year (−0.2 攻山, −30% troops). Kept from v1129 S.</summary>
        private void BreakLeague(string reason)
        {
            var league = League;
            if (!league.Active) return;
            bool player = LeagueTargetsPlayer;
            string members = string.Join("、", league.members.Select(NameOf));
            foreach (string id in league.members)
            {
                var realm = Realm(id);
                if (realm != null) realm.troops = Mathf.Max(20, Mathf.RoundToInt(realm.troops * .7f));
                if (player && FindFaction(id) is MapFaction f) ShiftAttitude(f, 10);
            }
            FactionWorld.accords = FactionWorld.accords.Where(a => a.kind != "league").ToArray();
            league.shaken = league.members;
            league.shakenUntil = MonthStamp + LeagueShakenMonths;
            league.members = Array.Empty<string>();
            if (player) league.broken++; else league.aiBroken++; // broken stays the player's breakthrough counter (sim)
            league.lastEnd = "repel";
            league.playerJoined = false;
            league.nextTry = MonthStamp + 6;
            if (player)
            {
                int fameBefore = Reputation;
                Apply(new Yield { reputation = 12 });
                pendingLeagueNews.Add(LeagueText.RepelledPlayer(reason, members, Reputation - fameBefore));
            }
            else pendingLeagueNews.Add(LeagueText.RepelledAi(reason, members));
        }

        /// <summary>v1129 S2C: a peaceful end (time up / attrition / target gone) — no 驚潰, no fame, no troop loss.</summary>
        private void EndLeague(string kind, string text)
        {
            var league = League;
            if (!league.Active) return;
            FactionWorld.accords = FactionWorld.accords.Where(a => a.kind != "league").ToArray();
            league.members = Array.Empty<string>();
            league.lastEnd = kind;
            league.playerJoined = false;
            league.nextTry = MonthStamp + 6;
            if (kind == "time") { league.timedOut++; league.expired++; }
            else if (kind == "dwindle") league.dwindled++;
            else league.expired++;
            pendingLeagueNews.Add(text);
        }

        /// <summary>
        /// v1129 S2C: <paramref name="id"/> leaves the league — "persuaded" (diplomacy) or "fallen" (beaten). If the league is
        /// now more than a third short of its founders it disbands (no 驚潰); otherwise the rest carry on.
        /// </summary>
        internal void LeagueDrop(string id, string why)
        {
            var league = League;
            if (!InLeague(id)) return;
            league.members = league.members.Where(m => m != id).ToArray();
            FactionWorld.accords = FactionWorld.accords.Where(a => !(a.kind == "league" && Involves(a, id))).ToArray();
            if (league.leader == id && league.members.Length > 0)
                league.leader = league.members.OrderByDescending(m => (Realm(m)?.troops ?? 0) + (Realm(m)?.martial ?? 0)).First();
            string who = NameOf(id), rest = string.Join("、", league.members.Select(NameOf));
            bool player = LeagueTargetsPlayer;
            if (LeagueDwindled(league.founders, league.members.Length) || league.members.Length < 2)
                EndLeague("dwindle", why == "persuaded"
                    ? LeagueText.DwindlePersuaded(who, rest, league.founders, league.members.Length, player)
                    : LeagueText.DwindleFallen(who, rest, league.founders, league.members.Length, player));
            else
                pendingLeagueNews.Add(LeagueText.MemberLeft(who, why, league.founders, league.members.Length));
        }

        private readonly List<string> pendingLeagueNews = new();

        /// <summary>v1129 S2C: league notices raised outside the monthly tick (e.g. a member's seat taken in 攻山) — shown at once.</summary>
        internal string PopLeagueNotice()
        {
            if (pendingLeagueNews.Count == 0) return null;
            string text = string.Join("\n", pendingLeagueNews);
            pendingLeagueNews.Clear();
            return text;
        }

        /// <summary>Called once per month from <see cref="FactionMonth"/>.</summary>
        private void SiegeLeagueMonth(List<string> news)
        {
            var league = League;
            NormalizeLeague();
            if (league.Active) LeagueUpkeep();
            news.AddRange(pendingLeagueNews);
            pendingLeagueNews.Clear();
            if (league.Active)
            {
                if (LeagueTargetsPlayer) LeagueWaveAtPlayer(news);
                else LeagueWaveAtRealm(news);
                return;
            }
            if (MonthStamp < league.nextTry) return;
            if (TryFormLeagueAgainstPlayer(news)) return;
            TryFormLeagueAgainstRealm(news);
        }

        /// <summary>v1129 S2C: monthly membership check, then the 12-month limit.</summary>
        private void LeagueUpkeep()
        {
            var league = League;
            bool player = LeagueTargetsPlayer;
            var target = player ? null : Realm(league.target);
            if (!player && !Active(target)) { EndLeague("fallen", LeagueText.TargetFell(NameOf(league.target))); return; }
            foreach (string id in league.members.ToArray())
            {
                if (!league.Active) return;
                var realm = Realm(id);
                if (!Active(realm)) { LeagueDrop(id, "fallen"); continue; }
                bool persuaded = player
                    ? realm.patron == HeroId || HasTie(id, Diplomacy.Pact | Diplomacy.Alliance | Diplomacy.Merged | Diplomacy.Vassal)
                    : realm.patron == league.target ||
                      FactionWorld.accords.Any(a => a.kind == "aid" && Involves(a, id) && Involves(a, league.target));
                if (persuaded) LeagueDrop(id, "persuaded");
            }
            if (!league.Active) return;
            if (MonthStamp >= league.until)
                EndLeague("time", LeagueText.TimeUp(NameOf(league.leader), string.Join("、", league.members.Select(NameOf)),
                    player, player ? null : NameOf(league.target)));
        }

        private void LeagueWaveAtPlayer(List<string> news)
        {
            var league = League;
            if (MonthStamp < league.nextWave) return;
            league.nextWave = MonthStamp + LeagueWaveMonths;
            // One joint army per wave: every able member sends 65% of its marching strength under the league
            // leader's banner at the player stronghold nearest to the leader (separate small raids were always
            // repelled — 100% in the sim). Troop formula unchanged in S2C.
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
                faction = commander, target = goal, troops = joint, due = MonthStamp + 2, league = true,
                detected = WarWorks("spy_lodge") + WarWorks("watchtower") > 0
            };
            // v1129 S2C: every other member sends up to 3 named non-掌門 fighters to the gate (各派三員助陣).
            army.foeHelpers = league.members.Where(id => id != commander)
                .SelectMany(id => ComposeHelpers(FindFaction(id), AidMode.League, false)).ToArray();
            if (Story.sectRaid == null) Story.sectRaid = army;
            else FactionWorld.invasions = FactionWorld.invasions.Append(army).ToArray();
            FactionWorld.raids++;
            league.waves++;
            news.Add(LeagueText.WaveAtPlayer(senders.Select(r => NameOf(r.id)), joint, NameOf(commander), WarNode(goal), army.foeHelpers));
        }

        /// <summary>v1129 S2C: each able member opens an ordinary AI war (existing war formula) on the target's nearest holding.</summary>
        private void LeagueWaveAtRealm(List<string> news)
        {
            var league = League;
            if (MonthStamp < league.nextWave) return;
            league.nextWave = MonthStamp + LeagueWaveMonths;
            var target = Realm(league.target);
            var map = FactionMap;
            var marching = new List<string>();
            foreach (var realm in league.members.Select(Realm).Where(r => r != null && r.food >= 30))
            {
                if (FactionWorld.wars.Any(w => w.attacker == realm.id)) continue;
                string seat = FindFaction(realm.id)?.seat;
                string node = target.holdings.Where(n => !HoldsNode(n))
                    .OrderBy(n => map.Route(seat, n)?.Days ?? 999).FirstOrDefault();
                if (node == null) continue;
                int days = map.Route(seat, node)?.Days ?? 999;
                FactionWorld.wars = FactionWorld.wars.Append(new FactionConflict
                {
                    attacker = realm.id, defender = target.id, target = node, declared = MonthStamp, due = MonthStamp + 2 + days / 30
                }).ToArray();
                FactionWorld.aiWarsDeclared++;
                marching.Add(realm.id);
            }
            if (marching.Count == 0) return;
            league.waves++;
            news.Add(LeagueText.WaveAtRealm(marching.Select(NameOf), NameOf(target.id)));
        }

        /// <summary>v1129 S2C: true while the war <paramref name="attacker"/> → <paramref name="defender"/> is a league wave.</summary>
        private bool LeagueWar(string attacker, string defender) => LeagueBesieged(defender) && InLeague(attacker);

        private static bool LeagueEligible(MapFaction faction) =>
            faction != null && !faction.Court && !faction.special && faction.type != "foreign";

        private bool TryFormLeagueAgainstPlayer(List<string> news)
        {
            var league = League;
            int held = Story.heldNodes?.Length ?? 0;
            int threshold = LeagueFirstHeld + LeagueStepHeld * league.formedCount;
            if (held < threshold) return false;
            var map = FactionMap;
            var owned = OwnedStrongholds();
            var candidates = FactionWorld.realms.Where(r => Active(r) && r.patron != HeroId)
                .Select(r => (realm: r, faction: FindFaction(r.id)))
                .Where(e => LeagueEligible(e.faction) &&
                    e.realm.id != Story.patronFaction &&
                    !HasTie(e.realm.id, Diplomacy.Pact | Diplomacy.Alliance | Diplomacy.Merged | Diplomacy.Vassal) &&
                    Attitude(e.faction) <= 20)
                .Select(e => (e.realm, e.faction, days: owned.Min(n => map.Route(e.faction.seat, n)?.Days ?? 999)))
                .Where(e => e.days <= LeagueReachDays)
                .OrderBy(e => e.days - LeagueFamePriority(e.faction)).ThenByDescending(e => e.realm.troops).Take(LeagueMaxMembers).ToArray();
            if (candidates.Length < 2) { league.nextTry = MonthStamp + 3; return false; }
            Form(candidates.Select(c => c.realm).ToArray(), HeroId);
            league.formedCount++;
            for (int i = 0; i < candidates.Length; i++) ShiftAttitude(candidates[i].faction, -20);
            news.Add(LeagueText.FormedAgainstPlayer(NameOf(league.leader), candidates.Select(c => c.faction.Label), held));
            return true;
        }

        /// <summary>
        /// v1129 S2C: a league may also form against an AI realm that holds ≥ 5 / 11 / 17 strongholds (per-target steps) and
        /// is either expanding by force (took a holding by war within 12 months) or the strongest power (≥ the player's holdings).
        /// Members: up to 4 eligible realms within 45 days of any of its holdings, not its client, not bound to it by 立約互援.
        /// The player's own league is checked first (unchanged priority).
        /// </summary>
        private bool TryFormLeagueAgainstRealm(List<string> news)
        {
            var league = League;
            // Same opening grace as AI wars (FactionMonth: age > Policy.grace) — no league against a realm that merely starts large.
            if (MonthStamp - 13 <= Policy.grace) return false;
            var map = FactionMap;
            int playerHeld = Story.heldNodes?.Length ?? 0;
            var realms = FactionWorld.realms.Where(r => Active(r) && r.patron != HeroId && LeagueEligible(FindFaction(r.id))).ToArray();
            if (realms.Length < 3) return false;
            var strongest = realms.OrderByDescending(r => r.holdings.Length).ThenByDescending(r => r.troops).First();
            foreach (var target in realms.OrderByDescending(r => r.holdings.Length))
            {
                int threshold = LeagueFirstHeld + LeagueStepHeld * league.aiTargets.Count(t => t == target.id);
                if (target.holdings.Length < threshold) continue;
                bool forceful = target.lastConquest > 0 && MonthStamp - target.lastConquest <= LeagueForceMonths;
                bool top = target == strongest && target.holdings.Length >= playerHeld &&
                    realms.All(r => r == target || r.holdings.Length < target.holdings.Length); // clearly the strongest
                if (!forceful && !top) continue;
                var members = realms.Where(r => r != target && r.patron != target.id &&
                        !FactionWorld.accords.Any(a => a.kind == "aid" && Involves(a, r.id) && Involves(a, target.id)))
                    .Select(r => (realm: r, days: target.holdings.Min(n => map.Route(FindFaction(r.id).seat, n)?.Days ?? 999)))
                    .Where(e => e.days <= LeagueReachDays)
                    .OrderBy(e => e.days).ThenByDescending(e => e.realm.troops).Take(LeagueMaxMembers).Select(e => e.realm).ToArray();
                if (members.Length < 2) continue;
                Form(members, target.id);
                league.aiTargets = league.aiTargets.Append(target.id).ToArray();
                league.aiFormed++;
                news.Add(LeagueText.FormedAgainstRealm(NameOf(league.leader), members.Select(m => NameOf(m.id)), NameOf(target.id),
                    forceful ? "恃強吞併鄰里" : "雄踞一方、勢壓群雄"));
                InviteToLeague(news);
                return true;
            }
            league.nextTry = MonthStamp + 3;
            return false;
        }

        private void Form(FactionRealm[] members, string target)
        {
            var league = League;
            league.members = members.Select(r => r.id).ToArray();
            league.leader = members.OrderByDescending(r => r.troops + r.martial).First().id;
            league.target = target;
            league.founders = members.Length;
            league.playerJoined = false;
            league.formed = MonthStamp;
            league.until = MonthStamp + LeagueMonths;
            league.nextWave = MonthStamp + 1;
            league.repelled = 0;
            league.repelWave = -1;
            for (int i = 0; i < members.Length; i++)
                for (int j = i + 1; j < members.Length; j++)
                    MakeAccord(members[i].id, members[j].id, "league", LeagueMonths);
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
