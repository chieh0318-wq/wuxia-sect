using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable]
    public sealed class SectRaid
    {
        public string faction, target, counter;
        public int due, preparation;
        public int troops; // Legacy save data.
        public string[] fighters;
        public bool aidRequested;
        public string aidFaction, aidName, aidRank;
        public bool detected;
        public string[] guards;
        // v1129 S2C: 包圍網 wave; fighters lent to us (helpers) and to the attackers (foeHelpers); sects already asked.
        public bool league;
        public WarHelper[] helpers, foeHelpers;
        public string[] asked;
        /// <summary>v1129 T44: 旬 stamp (XunStamp) of the first warning — sets how far help can come from. 0 = never warned.</summary>
        public int warnXun;
    }

    internal enum RaidOrder { Scout, Garrison, Prepare, Reinforce, Rumor, Intercept, Bribe }

    public sealed partial class GameState
    {
        internal int WarWorks(string id) => Buildings.Where((building, plot) => building?.id == id && !IsUnderConstruction(plot)).Count();
        internal string WarNode(string id) => WorldMapData.Load().NodeLabel(id);
        internal bool RaidReady => Story.sectRaid != null && Story.sectRaid.due <= MonthStamp;
        internal int Fortification(SectRaid raid) => raid.target == StartNode
            ? 4 * WarWorks("wall") + 3 * WarWorks("watchtower") : 3;

        /// <summary>
        /// v1129 S2C 守方優勢: built gate works always help in the 門派戰役 (before, walls and towers only counted through
        /// 「預先佈防」). +6 defence per 城牆, +5 per 哨塔 at the home gate, max 16; also on a surprise attack.
        /// </summary>
        internal int GateWorks(SectRaid raid) => raid != null && raid.target == StartNode
            ? Mathf.Min(16, 6 * WarWorks("wall") + 5 * WarWorks("watchtower")) : 0;

        /// <summary>
        /// v1129 S2C 守方全員上場: the assigned 守將 first, then every other able member at home (not dispatched, not the
        /// 代掌門, injury &lt; 3). The 門派戰役 fields four at a time; the rest wait in reserve.
        /// v1129 T44 守城支援距離: only people already at the target, or who can reach it between the warning and the arrival
        /// (<see cref="DefenseReachOf"/>), take the field. The AI opportunity estimate uses the whole able sect
        /// without a target; <paramref name="ignoreDistance"/> also exposes this roster to the raid desk and probes.
        /// </summary>
        internal string[] DefenseRoster(SectRaid raid, bool ignoreDistance = false)
        {
            bool Able(string id) => PersonNode(id) != null && (id == HeroId ? Protagonist.injury < 3
                : Disciples.Any(m => m.id == id && m.injury < 3 && id != Story.delegateId));
            var everyone = new[] { HeroId }.Concat(Disciples.Where(m => m != null).Select(m => m.id));
            bool Reach(string id) => ignoreDistance || raid == null || string.IsNullOrEmpty(raid.target) || DefenseReachOf(raid, id).Ok;
            return (raid?.guards ?? Array.Empty<string>()).Concat(everyone).Where(Able).Where(Reach).Distinct().ToArray();
        }

        internal float RaidChance(RaidOrder order, string id)
        {
            if (order == RaidOrder.Reinforce) return RaidAidChance(Story.sectRaid, id);
            string attr = order switch
            {
                RaidOrder.Garrison or RaidOrder.Prepare => "con",
                RaidOrder.Intercept or RaidOrder.Scout => "agi",
                RaidOrder.Bribe => "cha",
                _ => "wit"
            };
            return order == RaidOrder.Garrison ? 1 :
                Mathf.Clamp(.66f + AttributeSystem.CheckBonus(AssignmentSystem.Attribute(this, id, attr))
                    + .055f * AssignmentSystem.Grade(this, id) + .04f * WarWorks("spy_lodge"), .3f, .96f);
        }

        internal string RaidBlock(RaidOrder order)
        {
            var raid = Story.sectRaid;
            if (raid == null) return "目前沒有待查的敵情。";
            if (RaidReady) return "敵軍已抵達，請迎戰。";
            if (order == RaidOrder.Scout && raid.detected) return "已探明敵情。";
            if (order == RaidOrder.Garrison && raid.guards?.Length > 0) return "已有守將領命。";
            if (order != RaidOrder.Garrison && order != RaidOrder.Scout && !raid.detected)
                return "先弄清敵軍動向。";
            if (order == RaidOrder.Prepare && raid.preparation > 0) return "已完成佈防。";
            if (order == RaidOrder.Reinforce && (raid.asked?.Length ?? 0) >= AidMaxFactions) return "本次軍情已請過兩家，不宜再求。";
            if (order == RaidOrder.Reinforce && AidFaction(raid) == null) return $"鄰近（{AidNeighborDays} 日路程內）已無門派可請。";
            if (order == RaidOrder.Bribe && Silver < 20) return "收買內線需銀兩 20。";
            if (order is RaidOrder.Rumor or RaidOrder.Intercept or RaidOrder.Bribe && raid.counter == "disrupted")
                return "敵方斥候已失去聯絡。";
            return null;
        }

        internal string RunRaidOrder(RaidOrder order, string[] party)
        {
            string block = RaidBlock(order);
            if (block != null) return block;
            if (!AssignmentSystem.Commit(this, party)) return "所選人手無法出勤。";
            RecordTalentActivity(party, "raid"); // v1129 T
            var raid = Story.sectRaid;
            if (order == RaidOrder.Reinforce)
            {
                string outcome = CallRaidAid(raid, party[0]);
                if (raid.helpers is { Length: > 0 })
                    foreach (string id in party) AssignmentSystem.Credit(this, id, 1);
                return outcome;
            }
            if (order == RaidOrder.Bribe) Silver -= 20;
            if (UnityEngine.Random.value > RaidChance(order, party[0])) return "此行失手，未能取得成果。";
            foreach (string id in party) AssignmentSystem.Credit(this, id, 1);
            switch (order)
            {
                case RaidOrder.Scout: raid.detected = true; MarkRaidWarned(raid); return "細作已查清來軍動向。";
                case RaidOrder.Garrison: raid.guards = party; return "守將已領命，將在敵軍抵達時參戰。";
                case RaidOrder.Prepare: raid.preparation = 5 + Fortification(raid); return "已據險佈防，迎敵時獲得防護。";
                default:
                    raid.counter = "disrupted";
                    return "敵方情報失靈，來犯者的奇策已遭破壞。";
            }
        }

        internal void RaidMonth(MonthlyReport report)
        {
            var raid = Story.sectRaid;
            if (raid != null)
            {
                if (raid.due > MonthStamp) return;
                if (raid.due < MonthStamp)
                {
                    report.Lines.Add(FinishRaid(false, "守軍未及迎戰。"));
                    return;
                }
                if (raid.counter != "disrupted")
                {
                    raid.counter = new[] { "謠言惑眾", "截殺哨探", "收買內應" }[UnityEngine.Random.Range(0, 3)];
                    switch (raid.counter)
                    {
                        case "謠言惑眾": break;
                        case "截殺哨探": raid.detected = false; raid.preparation = 0; break;
                        default: raid.preparation /= 2; break;
                    }
                    if (raid.detected) report.Lines.Add($"敵軍以「{raid.counter}」干擾守備。");
                }
                report.Lines.Add($"{WarNode(raid.target)}告急！請點選「軍情」迎戰。");
                return;
            }
        }

        internal string FinishRaid(bool won, string prefix = "")
        {
            var raid = Story.sectRaid;
            if (raid == null) return "";
            Story.sectRaid = null;
            Story.raidResolvedMonth = MonthStamp;
            string location = WarNode(raid.target);
            if (won)
            {
                LeagueRepelled(raid.faction); // v1129 S: 包圍網 members lose heart when repelled
                if (Realm(raid.faction) is FactionRealm beaten) beaten.lastRepelled = MonthStamp; // v1129 T43: lowers its next opportunity
                int goodBefore = GoodFame;
                Apply(new Yield { silver = 15 });
                GainReputation(4, ReputationKind.Good);
                return $"{location}守住了。銀兩＋15、善名＋{GoodFame - goodBefore}。";
            }
            Silver = Mathf.Max(0, Silver - 35);
            Food = Mathf.Max(0, Food - 25);
            Reputation -= 5;
            if (raid.target != StartNode)
            {
                Story.heldNodes = (Story.heldNodes ?? Array.Empty<string>()).Where(id => id != raid.target).ToArray();
                ReturnNodeToRealm(raid.target, raid.faction); // v1129 S: the attacker garrisons the lost node
            }
            return $"{prefix}{location}{(raid.target == StartNode ? "遭洗劫" : "失守")}。銀兩最多損失35、糧食最多損失25、聲望 −5。";
        }
    }
}
