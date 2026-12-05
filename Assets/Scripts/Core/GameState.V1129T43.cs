using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T43 inputs of one AI realm's 「有機可趁」 evaluation against the player (see <see cref="GameState.OpportunityChance"/>).
    /// </summary>
    internal struct RaidOpportunity
    {
        public int attitude;
        /// <summary>Pact / alliance / vassal / merged / patron / client — never attacks.</summary>
        public bool tied;
        /// <summary>0–1 share of the player's people who cannot defend (dispatched / badly hurt).</summary>
        public float weakness;
        /// <summary>Attacker marching roster grade ÷ defender roster grade.</summary>
        public float powerRatio;
        /// <summary>v1129 T44B: the two sums behind powerRatio (attacker marching roster grade / our able roster grade).</summary>
        public float attack, defence;
        public int days, food, fronts;
        public bool vigilance, recentLoss;
    }

    /// <summary>
    /// v1129 T43: 警戒 (vigilance) after the player's 武力征服, and the AI's opportunity-based 主動攻擊.
    /// All numbers live in <see cref="SiegeTuning"/>.
    ///
    /// 警戒: the first conquest — a 城寨／根據地／town node entering heldNodes through 攻山 (<see cref="OnPlayerConquered"/>, called
    /// only from ClaimStrongholdFromAI; 資源點 raids and the StartNode never reach it; 併入 adds nodes without a battle and does NOT
    /// count) — puts every nearby realm (seat ≤ 45 days from a player stronghold; not the patron, a client, a 附庸 or 已併入)
    /// on 警戒 for 6 months. Each further conquest while it lasts adds 6 months to the remaining end. Under 警戒:
    /// diplomacy toward those realms is 15 points harder, they are more eager to attack, and the conquest count drives the
    /// league (3 / 7). When 警戒 lapses the window's conquest count and league count reset — unless a league against the
    /// player is still in the field; then they reset once it has ended (and 警戒 is still off).
    /// </summary>
    public sealed partial class GameState
    {
        internal SiegeVigilance Vigil => FactionWorld.vigilance ??= new SiegeVigilance();
        internal bool VigilanceActive => Vigil.until > MonthStamp;
        internal int VigilanceMonthsLeft => Math.Max(0, Vigil.until - MonthStamp);

        /// <summary>Road days from <paramref name="seat"/> to the nearest player stronghold (StartNode included).</summary>
        internal int NearestPlayerDays(string seat)
        {
            if (string.IsNullOrEmpty(seat)) return 999;
            var map = FactionMap;
            return OwnedStrongholds().Select(n => n == seat ? 0 : map.Route(seat, n)?.Days ?? 999).DefaultIfEmpty(999).Min();
        }

        /// <summary>
        /// v1129 T43: <paramref name="factionId"/> is on 警戒 now — a living AI realm near the player that is not the patron, a client,
        /// a 附庸 or 已併入. 朝廷 offices count too (they only feel the diplomacy penalty: they never raid or join leagues).
        /// </summary>
        internal bool UnderVigilance(string factionId)
        {
            if (!VigilanceActive || string.IsNullOrEmpty(factionId) || factionId == HeroId) return false;
            var realm = Realm(factionId);
            if (!Active(realm) || realm.patron == HeroId || factionId == Story.patronFaction ||
                HasTie(factionId, Diplomacy.Vassal | Diplomacy.Merged)) return false;
            return NearestPlayerDays(FindFaction(factionId)?.seat) <= SiegeTuning.VigilanceReachDays;
        }

        /// <summary>Diplomacy chance lost toward <paramref name="faction"/> (0 unless it is on 警戒).</summary>
        internal float VigilanceDiploPenalty(MapFaction faction) =>
            faction != null && UnderVigilance(faction.id) ? SiegeTuning.VigilanceDiploPenalty : 0f;

        /// <summary>Called from <see cref="OnPlayerConquered"/> for every node taken by 攻山.</summary>
        private void VigilanceOnConquest(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || nodeId == StartNode || !FactionMap.Nodes.ContainsKey(nodeId)) return;
            var v = Vigil;
            if (VigilanceActive)
            {
                v.until += SiegeTuning.VigilanceExtendMonths;
                v.extends++;
                v.conquests++;
                pendingLeagueNews.Add(VigilText.Extended(VigilanceMonthsLeft, v.conquests, NextLeagueThreshold(v.conquests)));
            }
            else
            {
                if (!LeagueTargetsPlayer) { v.conquests = 0; v.windowLeagues = 0; }
                v.until = MonthStamp + SiegeTuning.VigilanceMonths;
                v.on = true;
                v.starts++;
                v.conquests++;
                var watchers = FactionWorld.realms.Where(r => UnderVigilance(r.id) && !FindFaction(r.id).Court)
                    .Select(r => NameOf(r.id)).Take(6).ToArray();
                pendingLeagueNews.Add(VigilText.Started(watchers, VigilanceMonthsLeft, v.conquests, NextLeagueThreshold(v.conquests)));
            }
            v.total++;
        }

        /// <summary>The conquest count of the next league step (3, then 7), or 0 when both are reached.</summary>
        internal static int NextLeagueThreshold(int conquests) =>
            conquests < SiegeTuning.LeagueFirstConquests ? SiegeTuning.LeagueFirstConquests :
            conquests < SiegeTuning.LeagueSecondConquests ? SiegeTuning.LeagueSecondConquests : 0;

        /// <summary>Monthly: report the end of 警戒 once and reset the window when no league against the player is in the field.</summary>
        private void VigilanceMonth(List<string> news)
        {
            var v = Vigil;
            if (v.on && !VigilanceActive)
            {
                v.on = false;
                v.ends++;
                news.Add(VigilText.Ended(LeagueTargetsPlayer));
            }
            if (!VigilanceActive && !LeagueTargetsPlayer && (v.conquests > 0 || v.windowLeagues > 0))
            {
                v.conquests = 0;
                v.windowLeagues = 0;
            }
        }

        /// <summary>v1129 T43: a league against the player ended (any reason) → re-form only after MORE than 3 months.</summary>
        private void LeagueEndedAgainstPlayer()
        {
            Vigil.lastLeagueEnd = MonthStamp;
            League.nextTry = MonthStamp + SiegeTuning.LeagueReformDelayMonths + 1;
        }

        /// <summary>One-line 警戒 status for the 山門軍情 desk (null when 警戒 never started).</summary>
        internal string VigilanceStatus()
        {
            var v = Vigil;
            if (!VigilanceActive) return v.starts > 0 ? "警戒解除：周遭勢力已不再戒備本門。" : null;
            int next = NextLeagueThreshold(v.conquests);
            string step = next == SiegeTuning.LeagueFirstConquests ? $"已累計征服 {v.conquests}／{next}（下一次包圍網）"
                : next == SiegeTuning.LeagueSecondConquests ? $"已累計征服 {v.conquests}／{next}（第二次包圍網，最高等級門派亦會加入）"
                : $"已累計征服 {v.conquests}（包圍網條件已滿，最高等級門派亦會加入）";
            return $"警戒中：{VigilanceMonthsLeft} 個月；{step}；對警戒勢力外交成功率 −{SiegeTuning.VigilanceDiploPenalty * 100:0}%";
        }

        /// <summary>League line while no league stands: the re-formation countdown after a league against the player.</summary>
        internal string LeagueReformStatus()
        {
            if (League.Active || Vigil.lastLeagueEnd <= 0) return null;
            int wait = League.nextTry - MonthStamp;
            if (wait > 0)
                return $"包圍網已散：再次結盟倒數 {wait} 個月（屆時警戒未除且累計征服 ≥ {SiegeTuning.LeagueFirstConquests}，便可能重組）";
            return VigilanceActive && Vigil.conquests >= SiegeTuning.LeagueFirstConquests
                ? "包圍網已散：鄰近勢力隨時可能再度結盟。" : null;
        }

        // ── 主動攻擊: opportunity evaluation ──

        /// <summary>
        /// v1129 T43: monthly chance that an AI realm opens an attack (最後通牒) on the player. Friendly (attitude ≥ 25) or tied
        /// realms: 0. Otherwise the opening — base + 守備空虛 + power edge + proximity + food — scaled down for warm realms
        /// (attitude 1–24 → ×(1 − attitude/25)), plus 敵對加成 (HostileBonusMax × −attitude/100, so −50 &gt; 0 always) and the 警戒
        /// bonus, minus a recent defeat by the player and other fronts; clamped to [0, MaxChance]. v1129 T44B: after the roll the
        /// strength-ratio gate (<see cref="StrengthGatePasses"/>, ≥ SiegeTuning.AttackStrengthRatioMin) replaces the old exact
        /// would-win replay, so the AI also attacks fights it may lose.
        /// </summary>
        internal static float OpportunityChance(RaidOpportunity o)
        {
            if (o.tied || o.attitude >= SiegeTuning.FriendlyAttitude) return 0f;
            float opening = SiegeTuning.BaseChance
                + SiegeTuning.WeightWeakness * Mathf.Clamp01(o.weakness)
                + SiegeTuning.WeightPower * Mathf.Clamp01(o.powerRatio - 1f)
                + SiegeTuning.WeightProximity * Mathf.Clamp01(1f - o.days / (float)SiegeTuning.AttackReachDays)
                + SiegeTuning.WeightFood * Mathf.Clamp01((o.food - SiegeTuning.AttackFoodMin) / (float)SiegeTuning.FoodFull);
            float warmth = o.attitude > 0 ? 1f - o.attitude / (float)SiegeTuning.FriendlyAttitude : 1f;
            float p = opening * warmth
                + SiegeTuning.HostileBonusMax * Mathf.Clamp01(-o.attitude / 100f)
                + (o.vigilance ? SiegeTuning.VigilanceAggressionBonus : 0f)
                - (o.recentLoss ? SiegeTuning.RecentLossPenalty : 0f)
                - SiegeTuning.FrontPenalty * Mathf.Max(0, o.fronts);
            return Mathf.Clamp(p, 0f, SiegeTuning.MaxChance);
        }

        /// <summary>Gathers the live inputs of <see cref="OpportunityChance"/> for <paramref name="realm"/> → the player.</summary>
        internal RaidOpportunity EvaluateOpportunity(FactionRealm realm, MapFaction faction, int days)
        {
            var everyone = new[] { HeroId }.Concat(Disciples.Where(m => m != null).Select(m => m.id)).ToArray();
            var able = DefenseRoster(null);
            float defence = able.Sum(PersonGrade);
            float attack = MarchingPeople(realm.id).Sum(SafeGrade);
            return new RaidOpportunity
            {
                attitude = Attitude(faction),
                tied = realm.patron == HeroId || realm.id == Story.patronFaction ||
                    HasTie(realm.id, Diplomacy.Pact | Diplomacy.Alliance | Diplomacy.Merged | Diplomacy.Vassal),
                weakness = everyone.Length == 0 ? 1f : 1f - able.Length / (float)everyone.Length,
                powerRatio = attack / Mathf.Max(1f, defence),
                attack = attack, defence = defence,
                days = days,
                food = realm.food,
                fronts = FactionWorld.wars.Count(w => w.defender == realm.id),
                vigilance = UnderVigilance(realm.id),
                recentLoss = realm.lastRepelled > 0 && MonthStamp - realm.lastRepelled < SiegeTuning.RecentLossMonths
            };
        }

        /// <summary>Roster grade of one of our people (RankSystem index + 1, the FactionRosterGrade scale).</summary>
        private int PersonGrade(string id)
        {
            if (id == HeroId) return HeroMajorTier + 1;
            var person = Disciples.FirstOrDefault(d => d?.id == id);
            return person == null ? 0 : SafeGrade(person);
        }

        /// <summary>RankSystem index + 1 of a fighter; people without skill lines (old / sim recruits) count as the lowest grade.</summary>
        private int SafeGrade(DiscipleData person) =>
            RankSystem.Index(FighterRank(person.lines ?? Array.Empty<SkillLine>(), person.weapon)) + 1;
    }

    /// <summary>v1129 T43: player-facing 警戒 lines (江湖大事 / battle result / 軍情).</summary>
    internal static class VigilText
    {
        private static string Next(int conquests, int next) => next > 0
            ? $"警戒期間已連取 {conquests} 處，累計 {next} 處將招來{(next >= SiegeTuning.LeagueSecondConquests ? "連大派也參與的第二次" : "")}包圍網。"
            : $"警戒期間已連取 {conquests} 處，包圍網隨時可能成形。";

        internal static string Started(IReadOnlyCollection<string> watchers, int months, int conquests, int next) =>
            $"【警戒】本門以武力奪地，{(watchers.Count > 0 ? string.Join("、", watchers) + "等" : "")}周遭勢力人人自危，" +
            $"對本門戒心大起（警戒 {months} 個月，外交更難、更易趁隙來犯）。" + Next(conquests, next);

        internal static string Extended(int months, int conquests, int next) =>
            $"【警戒】本門再下一城，周遭勢力戒備更深（警戒延長至尚餘 {months} 個月）。" + Next(conquests, next);

        internal static string Ended(bool leagueStanding) =>
            "【警戒解除】警戒期滿，本門未再動兵，周遭勢力漸漸放下戒心。" + (leagueStanding ? "然而包圍網盟約未散，仍須提防。" : "");
    }
}
