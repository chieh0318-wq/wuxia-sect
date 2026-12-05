using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    internal enum WarFormation { Spear, Circle, Geese }

    internal sealed class WarUnit
    {
        internal string Id, Name;
        internal bool Rear, Commander, Ranged;
        internal bool Guest => Id?.StartsWith("raid_aid:", StringComparison.Ordinal) == true;
        internal int Health, BaseHealth, Attack, Speed, Defense, Qi = 30, MaxQi = 30;
        internal string Portrait, Rank;
        internal int MaxHealth => BaseHealth;
        internal bool Alive => Health > 0;
        internal void Deploy() => Health = BaseHealth;
        internal void Hit(int damage) => Health = Math.Max(0, Health - damage);

        internal static WarUnit FromFighter(BattleCombatant fighter, string id, bool commander = false, bool rear = false, bool ranged = false) => new()
        {
            Id = id, Name = fighter.name, Portrait = fighter.portraitId, Rank = fighter.rank,
            Commander = commander, Rear = rear, Ranged = ranged, Health = fighter.maxHp, BaseHealth = fighter.maxHp, Attack = fighter.Offense,
            Defense = fighter.defense, Speed = fighter.speed, Qi = fighter.qi, MaxQi = fighter.maxQi
        };
    }

    internal sealed class SectCampaign
    {
        internal static readonly string[] FormationNames = { "鋒矢陣・攻擊", "方圓陣・防禦", "雁行陣・遠射" };
        internal readonly WarUnit[] Allies, Enemies;
        internal readonly bool Surprise;
        internal readonly int Prepared;
        /// <summary>v1129 S2C: built 城牆／哨塔 always add to our defence here (GameState.GateWorks).</summary>
        internal readonly int Works;
        /// <summary>v1129 S2C: the attackers far outnumber us (≥ 2×) — their borrowed fighters go in first, the core waits behind.</summary>
        internal readonly bool EnemyGuestsFirst;
        internal const int FieldSize = BattleModel.MaxActivePerSide;
        private readonly HashSet<WarUnit> fielded = new();
        internal WarFormation Formation;
        internal int Round, Morale;
        internal bool DuelUsed;
        internal bool Won => !Enemies.Any(u => u.Alive);
        internal bool Finished => Won || !Allies.Any(u => u.Alive);

        internal SectCampaign(GameState state, string[] party, MapFaction foe, SectRaid raid = null)
        {
            Surprise = raid != null && !raid.detected;
            Prepared = Surprise ? 0 : raid?.preparation ?? 0;
            Works = state.GateWorks(raid);
            var roster = BattleSetup.Party(state, new BattleRequest { expeditionParty = party }, null);
            Allies = roster.Select((fighter, i) => WarUnit.FromFighter(fighter, fighter.memberId, i == 0, i >= FieldSize,
                RankSystem.BestCombat(state.MemberLines(fighter.memberId))?.id == "hidden")).ToArray();
            var lent = state.RaidAidUnits(raid);
            Allies = Allies.Take(FieldSize).Concat(lent).Concat(Allies.Skip(FieldSize)).ToArray();
            Enemies = state.FactionWarUnits(raid == null ? state.FactionCombatRoster(foe) : state.RaidRoster(raid))
                .Concat(state.RaidFoeHelperUnits(raid)).ToArray();
            EnemyGuestsFirst = Enemies.Any(u => u.Guest) && Enemies.Length >= 2 * Allies.Length;
        }

        internal SectCampaign(WarUnit[] attackers, WarUnit[] defenders, int works)
        {
            Allies = defenders;
            Enemies = attackers;
            Works = works;
        }

        internal WarUnit[] Field(bool ally)
        {
            var alive = (ally ? Allies : Enemies).Where(u => u.Alive);
            if (!ally) alive = alive.OrderBy(u => u.Guest != EnemyGuestsFirst);
            return alive.Take(FieldSize).ToArray();
        }

        internal void Deploy()
        {
            foreach (var unit in Allies.Concat(Enemies)) unit.Deploy();
        }

        internal bool ResolveToEnd()
        {
            Deploy();
            while (!Finished) Advance(false);
            return Won;
        }

        internal bool CanDuel => !DuelUsed && !Finished && Allies[0].Alive && Enemies[0].Alive && !Allies[0].Rear && !Enemies[0].Rear && Round > 0;

        internal void ResolveDuel(bool won)
        {
            DuelUsed = true;
            Morale = won ? 8 : -8;
        }

        internal string Advance(bool rally)
        {
            Round++;
            string lastMove = "", switchIn = "";
            // v1129 S2C: a borrowed fighter switched in from the reserve is not yet in step with the line — half 內力.
            foreach (var unit in Field(true).Concat(Field(false)))
            {
                if (!fielded.Add(unit) || Round == 1 || !unit.Guest) continue;
                unit.Qi /= 2;
                switchIn += $"{unit.Name}倉促補位，與陣中尚未呼應。";
            }
            var order = Field(true).Select(unit => (unit, ally: true)).Concat(Field(false).Select(unit => (unit, ally: false)))
                .OrderByDescending(entry => entry.unit.Speed).ToArray();
            foreach (var (unit, ally) in order)
            {
                if (Finished) break;
                if (!unit.Alive) continue;
                var targets = Field(!ally);
                if (targets.Length == 0) break;
                bool volley = unit.Ranged && ally && Formation == WarFormation.Geese;
                var target = volley ? targets.FirstOrDefault(candidate => candidate.Rear) : null;
                target ??= unit.Ranged ? targets.OrderBy(candidate => candidate.Health).First()
                    : targets.FirstOrDefault(candidate => !candidate.Rear) ?? targets[0];
                const int cost = 12;
                bool charge = !rally && unit.Qi >= cost;
                unit.Qi = charge ? unit.Qi - cost : Math.Min(unit.MaxQi, unit.Qi + 6);
                int offense = unit.Attack + (charge ? 10 : 0) + (volley ? 6 : 0);
                if (ally) offense += Morale + (!Surprise && Formation == WarFormation.Spear ? 7 : 0);
                int defense = target.Defense;
                if (!ally) defense += Prepared + Works + (rally ? 5 : 0) + (!Surprise && Formation == WarFormation.Circle ? 7 : 0);
                target.Hit(Math.Max(3, offense - defense));
                lastMove = $"{unit.Name}攻向{target.Name}" + (charge ? "，以內力催發攻勢。" : "。");
            }
            return Finished ? Won ? "來犯人員已無力再戰。" : "我方已無人可再戰。" : switchIn + lastMove;
        }
    }
}
