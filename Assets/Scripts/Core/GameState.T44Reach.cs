using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T44 守城支援距離 — the only new tunables. Travel time reuses the world map's road days
    /// (<see cref="WorldMapData"/>.Route(...).Days, the 「行軍 N 日」 the player walks) and the existing per-person
    /// 外派腳程 (<c>GameState.MarchSpeedOf</c>: 輕功 rank via <c>MarchSpeed</c> + 天賦 key "march", e.g. 過澗無塵 +0.5,
    /// 孤舟問渡 +0.75). No new speed formula: a person's 腳程 relative to the base pace divides the road days.
    /// </summary>
    internal static class DefenseReachTuning
    {
        /// <summary>Base 外派腳程 the road days are written for = <c>GameState.MarchSpeed("C")</c> (1 格／旬).</summary>
        public const float BaseMarchSpeed = 1f;
        /// <summary>Slowest pace factor: nobody takes longer than the road days the world map already shows
        /// (the player's own map march has no per-person slowdown either), so only faster 腳程 shortens the trip.</summary>
        public const float MinPaceFactor = 1f;
    }

    /// <summary>v1129 T44: can one of our people take the field at a defended node, and why (UI strings).</summary>
    internal readonly struct DefenseReach
    {
        public readonly bool Ok, Here;
        /// <summary>Travel days from the person's current location (0 = already there; int.MaxValue = no road / on the road).</summary>
        public readonly int Days;
        /// <summary>Days between the warning and the attackers' arrival; −1 = no warning (only those already there may defend).</summary>
        public readonly int DaysLeft;
        public readonly string Reason;

        public DefenseReach(bool ok, bool here, int days, int daysLeft, string reason)
        {
            Ok = ok; Here = here; Days = days; DaysLeft = daysLeft; Reason = reason;
        }
    }

    public sealed partial class GameState
    {
        /// <summary>
        /// v1129 T44: where one of our people is right now. Field-dispatched people are on the road (null). Members of the
        /// world-map party that has left the 總舵 stand at <see cref="PartyNode"/>; otherwise the 掌門 is at
        /// <see cref="HeroStationId"/> (移駐掌門) and every disciple lives at the 總舵 (<see cref="StartNode"/>).
        /// </summary>
        internal string PersonNode(string id)
        {
            if (string.IsNullOrEmpty(id) || IsDispatched(id)) return null;
            // v1129 T44B 據點駐守: a garrisoned disciple stands at the post; on the road (going or coming back) = nowhere.
            if (id != HeroId && ActiveGarrison(id) is { } post) return GarrisonArrived(post) ? post.node : null;
            var party = Story.arrivedMapParty is { Length: > 0 } ? Story.arrivedMapParty : travellingMembers;
            if (PartyNode != StartNode && party != null && party.Contains(id)) return PartyNode;
            return id == HeroId ? HeroStationId : StartNode;
        }

        /// <summary>
        /// v1129 T44: days for <paramref name="id"/> to reach <paramref name="node"/> — world-map road days divided by the
        /// person's existing 外派腳程 factor (see <see cref="DefenseReachTuning"/>). 0 = already there.
        /// </summary>
        internal int SupportDays(string id, string node) => SupportDaysFrom(id, PersonNode(id), node);

        private int SupportDaysFrom(string id, string from, string node)
        {
            if (from == null || string.IsNullOrEmpty(node)) return int.MaxValue;
            if (from == node) return 0;
            var route = WorldMapData.Load().Route(from, node);
            if (route == null) return int.MaxValue;
            float pace = Mathf.Max(DefenseReachTuning.MinPaceFactor, MarchSpeedOf(id) / DefenseReachTuning.BaseMarchSpeed);
            return Mathf.Max(1, Mathf.CeilToInt(route.Days / pace));
        }

        /// <summary>
        /// v1129 T44: days between the first warning (<see cref="SectRaid.warnXun"/>) and the attackers' arrival (the raid is
        /// ready from day 1 of month <c>due</c>). −1 when the raid was never detected — a surprise only meets those already there.
        /// A raid flagged detected without a stamp (audit / capture fixtures) counts from now.
        /// </summary>
        internal int RaidDaysLeft(SectRaid raid)
        {
            if (raid == null) return -1;
            int warn = raid.warnXun > 0 ? raid.warnXun : raid.detected ? XunStamp : 0;
            if (warn <= 0) return -1;
            int warnDay = warn / XunPerMonth * DaysPerMonth + warn % XunPerMonth * 10;
            return Mathf.Max(0, raid.due * DaysPerMonth - warnDay);
        }

        /// <summary>v1129 T44: stamp the first warning of a raid (keeps the earliest one).</summary>
        internal void MarkRaidWarned(SectRaid raid)
        {
            if (raid != null && raid.detected && raid.warnXun <= 0) raid.warnXun = XunStamp;
        }

        /// <summary>v1129 T44: may <paramref name="id"/> defend <paramref name="raid"/>'s target, with the UI reason.</summary>
        internal DefenseReach DefenseReachOf(SectRaid raid, string id)
        {
            int left = RaidDaysLeft(raid);
            if (raid == null || string.IsNullOrEmpty(raid.target)) return new DefenseReach(true, true, 0, left, "駐守於此");
            if (PersonNode(id) == null && id != HeroId && ActiveGarrison(id) is { } post)
            {
                int eta = GarrisonDaysLeft(post);
                return new DefenseReach(false, false, int.MaxValue, left, post.returning
                    ? $"返回總舵途中（{eta} 日），無法回援" : $"前往{WarNode(post.node)}途中，無法回援");
            }
            if (PersonNode(id) == null) return new DefenseReach(false, false, int.MaxValue, left, "外派在途，無法回援");
            int days = SupportDays(id, raid.target);
            if (days == 0) return new DefenseReach(true, true, 0, left, "駐守於此");
            if (days == int.MaxValue) return new DefenseReach(false, false, days, left, "無路可通，無法馳援");
            if (left < 0) return new DefenseReach(false, false, days, left, $"敵情未明，未及馳援（路程 {days} 日）");
            return days <= left
                ? new DefenseReach(true, false, days, left, $"趕得及：路程 {days} 日（尚餘 {left} 日）")
                : new DefenseReach(false, false, days, left, $"路程 {days} 日，來不及（尚餘 {left} 日）");
        }

        /// <summary>v1129 T44: 指派守將 picker block — null when the person can take the field at the target in time.</summary>
        internal string DefenseReachBlock(SectRaid raid, string id)
        {
            var reach = DefenseReachOf(raid, id);
            return reach.Ok ? null : reach.Reason;
        }

        /// <summary>v1129 T44: 軍情 desk lines — who is there, who can make it, who cannot (real day numbers).</summary>
        internal string[] DefenseReachLines(SectRaid raid)
        {
            if (raid == null) return Array.Empty<string>();
            var everyone = new[] { HeroId }.Concat(Disciples.Where(m => m != null).Select(m => m.id))
                .Where(id => !IsDispatched(id)).ToArray();
            var reach = everyone.Select(id => (id, r: DefenseReachOf(raid, id))).ToArray();
            int left = RaidDaysLeft(raid);
            var lines = new List<string>
            {
                left < 0 ? $"守城支援（{WarNode(raid.target)}）：敵情未明，只有駐守於此者能守。"
                    : $"守城支援（{WarNode(raid.target)}）：示警至抵達共 {left} 日，路程在此之內者可馳援。"
            };
            string Names(IEnumerable<(string id, DefenseReach r)> list, bool days) =>
                string.Join("、", list.Select(e => days ? $"{SparName(e.id)}（{e.r.Days} 日）" : SparName(e.id)));
            var here = reach.Where(e => e.r.Here).ToArray();
            var near = reach.Where(e => e.r.Ok && !e.r.Here).OrderBy(e => e.r.Days).ToArray();
            var far = reach.Where(e => !e.r.Ok && e.r.Days != int.MaxValue).OrderBy(e => e.r.Days).ToArray();
            lines.Add(here.Length == 0 ? "駐守於此　無" : $"駐守於此　{Names(here, false)}");
            if (near.Length > 0) lines.Add($"趕得及　{Names(near, true)}");
            if (far.Length > 0) lines.Add($"{(left < 0 ? "未及馳援" : "來不及")}　{Names(far, true)}");
            return lines.ToArray();
        }
    }
}
