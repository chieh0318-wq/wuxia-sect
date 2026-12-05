using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    // Legacy save shape. Converted on load.
    [Serializable]
    public sealed class GarrisonPost
    {
        public string member, node, from;
        public int departDay, arriveDay;
        public bool announced, returning;
    }

    [Serializable]
    public sealed class PersonLocation
    {
        public string member, node;
        public int arriveDay;
    }

    public sealed partial class StoryProgress
    {
        public GarrisonPost[] garrisons;
        public PersonLocation[] personLocations = Array.Empty<PersonLocation>();
    }

    public sealed partial class GameState
    {
        internal int CalendarDay => MonthStamp * DaysPerMonth + Day - 1;

        private PersonLocation LocationOf(string id) =>
            Story.personLocations.FirstOrDefault(location => location?.member == id);

        private bool HasPerson(string id) => id == HeroId || Disciples.Any(d => d?.id == id);

        internal bool IsMoving(string id) => travellingMembers?.Contains(id) == true ||
            LocationOf(id) is { } location && location.arriveDay > CalendarDay;

        internal System.Collections.Generic.IEnumerable<string> People =>
            new[] { HeroId }.Concat(Disciples.Where(d => d != null).Select(d => d.id));

        internal string[] PeopleAt(string node) =>
            People.Where(id => PersonNode(id) == node).ToArray();

        internal int PeopleBoundFor(string node) =>
            PeopleAt(node).Length + Story.personLocations.Count(location => location != null && location.node == node && location.arriveDay > CalendarDay);

        internal string LocationStatus(string id)
        {
            if (travellingMembers?.Contains(id) == true) return "移動中：地圖行軍";
            if (IsMoving(id))
            {
                var location = LocationOf(id);
                return $"移動中：前往{WarNode(location.node)}，{location.arriveDay - CalendarDay} 日";
            }
            string node = PersonNode(id);
            return node == null ? "外派未返" : $"在{(node == StartNode ? "總舵" : WarNode(node))}";
        }

        internal string MovePersonBlock(string id, string node)
        {
            if (!HasPerson(id)) return "未在門中";
            if (IsMoving(id)) return LocationStatus(id);
            if (PersonNode(id) == null) return "正在外派或行軍";
            if (node == null) return null;
            if (!HoldsNode(node) || !WorldMapData.Load().Nodes.ContainsKey(node)) return "非本門據點";
            if (PersonNode(id) == node) return "已在此城";
            return SupportDays(id, node) == int.MaxValue ? "無路可通" : null;
        }

        internal string MovePeople(string[] members, string node)
        {
            var party = members.Distinct().ToArray();
            if (party.Length == 0 || string.IsNullOrEmpty(node)) return "請選擇人員與據點。";
            foreach (string id in party)
                if (MovePersonBlock(id, node) is string block) return $"{SparName(id)}：{block}";

            foreach (string id in party)
            {
                int days = SupportDays(id, node);
                LeaveMapParty(id);
                SetPersonLocation(id, node, CalendarDay + days);
            }
            return $"{string.Join("、", party.Select(SparName))}已啟程前往{WarNode(node)}。";
        }

        private void SetPersonLocation(string id, string node, int arriveDay = 0)
        {
            var location = LocationOf(id);
            if (location == null)
            {
                location = new PersonLocation { member = id };
                Story.personLocations = Story.personLocations.Append(location).ToArray();
            }
            location.node = node;
            location.arriveDay = arriveDay;
        }

        private void LeaveMapParty(string id)
        {
            if (Story.arrivedMapParty?.Contains(id) == true) Story.arrivedMapParty = Story.arrivedMapParty.Where(m => m != id).ToArray();
            if (travellingMembers?.Contains(id) == true) travellingMembers = travellingMembers.Where(m => m != id).ToArray();
        }

        private void LoadPersonLocations()
        {
            Story.personLocations = (Story.personLocations ?? Array.Empty<PersonLocation>())
                .Where(location => location != null && HasPerson(location.member)).ToArray();
            foreach (var post in Story.garrisons ?? Array.Empty<GarrisonPost>())
            {
                if (post == null || !HasPerson(post.member) || LocationOf(post.member) != null) continue;
                SetPersonLocation(post.member, post.node, post.arriveDay > CalendarDay ? post.arriveDay : 0);
                LeaveMapParty(post.member);
            }
            if (LocationOf(HeroId) == null && !string.IsNullOrEmpty(Story.heroStationNode))
                SetPersonLocation(HeroId, Story.heroStationNode);
            Story.garrisons = Array.Empty<GarrisonPost>();
            Story.heroStationNode = "";
        }

        private void SettlePersonLocations(MonthlyReport report)
        {
            Story.personLocations = Story.personLocations.Where(location => HasPerson(location.member)).ToArray();
            foreach (var location in Story.personLocations)
            {
                if (!HoldsNode(location.node))
                {
                    int days = SupportDaysFrom(location.member, location.node, StartNode);
                    location.node = StartNode;
                    location.arriveDay = days == int.MaxValue ? CalendarDay : CalendarDay + days;
                    report.Lines.Add($"{SparName(location.member)}因據點失守返回總舵。");
                }
                if (location.arriveDay == 0 || location.arriveDay > CalendarDay) continue;
                location.arriveDay = 0;
                report.Lines.Add($"{SparName(location.member)}抵達{WarNode(location.node)}。");
            }
        }
    }
}
