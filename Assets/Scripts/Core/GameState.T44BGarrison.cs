using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T44B 據點駐守: one disciple sent to garrison an outlying stronghold (or walking back to the 總舵).
    /// Persisted in <see cref="StoryProgress.garrisons"/>; old saves have none (= everyone lives at the 總舵).
    /// Days are absolute calendar days (<see cref="GameState.CalendarDay"/>): the person is on the road while
    /// <c>CalendarDay &lt; arriveDay</c>, then stands at <see cref="node"/>. Return trips end on arrival at the 總舵.
    /// </summary>
    [Serializable]
    public sealed class GarrisonPost
    {
        public string member, node, from;
        public int departDay, arriveDay;
        /// <summary>The arrival has been announced in a 旬 report.</summary>
        public bool announced, returning;
    }

    public sealed partial class StoryProgress
    {
        /// <summary>v1129 T44B: garrison posts and return trips (missing in old saves → none).</summary>
        public GarrisonPost[] garrisons = Array.Empty<GarrisonPost>();
    }

    public sealed partial class GameState
    {
        /// <summary>v1129 T44B: absolute calendar day (30 per month; day 1 of month m = m × 30), the RaidDaysLeft scale.</summary>
        internal int CalendarDay => MonthStamp * DaysPerMonth + Day - 1;

        internal GarrisonPost GarrisonOf(string id) =>
            string.IsNullOrEmpty(id) ? null : Story.garrisons?.FirstOrDefault(p => p?.member == id);

        internal bool GarrisonArrived(GarrisonPost post) => post != null && CalendarDay >= post.arriveDay;

        /// <summary>Days still on the road (0 = arrived).</summary>
        internal int GarrisonDaysLeft(GarrisonPost post) => post == null ? 0 : Mathf.Max(0, post.arriveDay - CalendarDay);

        /// <summary>The post that ties this person down (null = free: none, or a finished return trip).</summary>
        private GarrisonPost ActiveGarrison(string id)
        {
            var post = GarrisonOf(id);
            if (post == null) return null;
            return post.returning && GarrisonArrived(post) ? null : post;
        }

        /// <summary>v1129 T44B: people garrisoned at (or marching to) <paramref name="node"/>, the 掌門 first when 移駐 there.</summary>
        internal string[] GarrisonAt(string node, bool includeTransit = true)
        {
            var list = new List<string>();
            if (HeroStationId == node) list.Add(HeroId);
            foreach (var post in Story.garrisons ?? Array.Empty<GarrisonPost>())
                if (post != null && !post.returning && post.node == node && (includeTransit || GarrisonArrived(post)) &&
                    Disciples.Any(d => d?.id == post.member))
                    list.Add(post.member);
            return list.ToArray();
        }

        /// <summary>Roster / picker status: 「駐守於X」, 「前往X，N 日」, 「返回總舵，N 日」; null when free at home.</summary>
        internal string GarrisonStatus(string id)
        {
            if (id == HeroId) return HeroStationId != StartNode ? $"駐守於{WarNode(HeroStationId)}" : null;
            var post = ActiveGarrison(id);
            if (post == null) return null;
            if (!GarrisonArrived(post))
                return post.returning ? $"返回總舵，{GarrisonDaysLeft(post)} 日" : $"前往{WarNode(post.node)}，{GarrisonDaysLeft(post)} 日";
            return $"駐守於{WarNode(post.node)}";
        }

        /// <summary>
        /// v1129 T44B exclusivity, read by <see cref="AssignmentSystem.Block"/>: a garrisoned or travelling disciple cannot be
        /// field-dispatched or take any 旬 job (雜務、外派、出遊、攻山、研習…) until withdrawn. The 掌門's 移駐 never blocks.
        /// </summary>
        internal string GarrisonBlock(string id)
        {
            if (id == HeroId) return null;
            var post = ActiveGarrison(id);
            if (post == null) return null;
            if (post.returning) return $"返回總舵途中（{GarrisonDaysLeft(post)} 日）";
            return GarrisonArrived(post) ? $"駐守於{WarNode(post.node)}，須先撤回" : $"前往{WarNode(post.node)}途中，須先撤回";
        }

        /// <summary>v1129 T44B: 指派駐守 picker block for <paramref name="id"/> → <paramref name="node"/> (null = may go).</summary>
        internal string GarrisonAssignBlock(string id, string node)
        {
            if (string.IsNullOrEmpty(node) || !HoldsNode(node) || !WorldMapData.Load().Nodes.ContainsKey(node)) return "非本門據點";
            if (AssignmentSystem.Block(this, id, AssignmentSystem.GarrisonAction) is string blocked) return blocked;
            if (id == HeroId) return HeroStationId == node ? "已駐守於此" : null; // 移駐掌門 (existing, instant)
            if (ActiveResearch?.workerId == id) return "正在藏經閣研習";
            return SupportDays(id, node) == int.MaxValue ? "無路可通" : null;
        }

        /// <summary>v1129 T44B: travel days for <paramref name="id"/> to <paramref name="node"/> (T44 SupportDays: road days ÷ 外派腳程).</summary>
        internal int GarrisonTravelDays(string id, string node) => id == HeroId ? 0 : SupportDays(id, node);

        /// <summary>
        /// v1129 T44B 指派駐守: the person sets off now and stands at <paramref name="node"/> after the real road days
        /// (<see cref="SupportDays"/>). No AP and no 旬 action are spent. The 掌門 uses the existing 移駐 (instant, unchanged).
        /// </summary>
        internal string AssignGarrison(string id, string node)
        {
            if (GarrisonAssignBlock(id, node) is string block) return $"{SparName(id)}：{block}";
            if (id == HeroId)
            {
                RelocateHero(node);
                return $"掌門已移駐「{WarNode(node)}」。";
            }
            int days = SupportDays(id, node);
            string from = PersonNode(id) ?? StartNode;
            LeaveMapParty(id);
            Story.garrisons = (Story.garrisons ?? Array.Empty<GarrisonPost>()).Where(p => p?.member != id)
                .Append(new GarrisonPost { member = id, node = node, from = from, departDay = CalendarDay, arriveDay = CalendarDay + days })
                .ToArray();
            return $"{SparName(id)}啟程前往{WarNode(node)}駐守，路程 {days} 日。";
        }

        /// <summary>
        /// v1129 T44B 撤回: a stationed person walks back to the 總舵 over the same road days; one still on the way turns back
        /// (the days already walked). The 掌門 returns instantly (移駐 back to the 總舵, unchanged rule).
        /// </summary>
        internal string WithdrawGarrison(string id)
        {
            if (id == HeroId)
            {
                if (HeroStationId == StartNode) return "掌門已在總舵。";
                RelocateHero(StartNode);
                return "掌門已移駐回總舵。";
            }
            var post = ActiveGarrison(id);
            if (post == null || post.returning) return $"{SparName(id)}目前沒有可撤回的駐守指派。";
            bool arrived = GarrisonArrived(post);
            int days = SupportDaysFrom(id, arrived ? post.node : post.from, StartNode);
            if (days == int.MaxValue) days = Mathf.Max(0, post.arriveDay - post.departDay);
            else if (!arrived) days += Mathf.Max(0, CalendarDay - post.departDay);
            string from = post.node;
            Story.garrisons = Story.garrisons.Where(p => p != post).ToArray();
            if (days > 0)
                Story.garrisons = Story.garrisons.Append(new GarrisonPost
                    { member = id, node = StartNode, from = from, departDay = CalendarDay, arriveDay = CalendarDay + days, returning = true }).ToArray();
            return days > 0 ? $"{SparName(id)}奉命撤回，返回總舵需 {days} 日。" : $"{SparName(id)}已折返總舵。";
        }

        private void LeaveMapParty(string id)
        {
            if (Story.arrivedMapParty?.Contains(id) == true) Story.arrivedMapParty = Story.arrivedMapParty.Where(m => m != id).ToArray();
            if (travellingMembers?.Contains(id) == true) travellingMembers = travellingMembers.Where(m => m != id).ToArray();
        }

        /// <summary>
        /// v1129 T44B 旬 settlement: announce arrivals, drop finished return trips and departed members, and send home the
        /// garrison of a stronghold that is no longer ours (they fall back to the 總舵 over the road days).
        /// </summary>
        private void GarrisonXun(MonthlyReport report)
        {
            if (!HoldsNode(HeroStationId)) RelocateHero(StartNode);
            foreach (var post in Story.garrisons ?? Array.Empty<GarrisonPost>())
                if (post != null && !post.returning && !HoldsNode(post.node))
                    report.Lines.Add(WithdrawGarrison(post.member));

            var posts = Story.garrisons ?? Array.Empty<GarrisonPost>();
            if (posts.Length == 0) return;
            var keep = new List<GarrisonPost>();
            foreach (var post in posts)
            {
                if (post == null || Disciples.All(d => d?.id != post.member)) continue;
                bool arrived = GarrisonArrived(post);
                if (post.returning)
                {
                    if (arrived) { report?.Lines.Add($"{SparName(post.member)}已返回總舵。"); continue; }
                    keep.Add(post);
                    continue;
                }
                if (arrived && !post.announced)
                {
                    post.announced = true;
                    report?.Lines.Add($"{SparName(post.member)}抵達{WarNode(post.node)}，開始駐守。");
                }
                keep.Add(post);
            }
            Story.garrisons = keep.ToArray();
        }
    }
}
