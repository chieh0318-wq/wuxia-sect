using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable]
    public sealed class SectRaid
    {
        public string faction, target, counter;
        public int due, troops, preparation;
        public bool aidRequested;
        public string aidFaction, aidName, aidRank;
        public bool detected;
        public string[] guards;
    }

    internal enum RaidOrder { Scout, Garrison, Prepare, Reinforce, Rumor, Intercept, Bribe }

    public sealed partial class GameState
    {
        internal int WarWorks(string id) => Buildings.Count(building => building?.id == id);
        internal string WarNode(string id) => WorldMapData.Load().NodeLabel(id);
        internal bool RaidReady => Story.sectRaid != null && Story.sectRaid.due <= MonthStamp;
        internal int Fortification(SectRaid raid) => raid.target == StartNode
            ? 4 * WarWorks("wall") + 3 * WarWorks("watchtower") : 3;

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
            if (order == RaidOrder.Reinforce && raid.aidRequested) return "本次軍情已發出號召。";
            if (order == RaidOrder.Reinforce && AidFaction(raid) == null) return "沒有盟友或聲望較低的鄰近高手可應召。";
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
                if (!string.IsNullOrEmpty(raid.aidName))
                    foreach (string id in party) AssignmentSystem.Credit(this, id, 1);
                return outcome;
            }
            if (order == RaidOrder.Bribe) Silver -= 20;
            if (UnityEngine.Random.value > RaidChance(order, party[0])) return "此行失手，未能取得成果。";
            foreach (string id in party) AssignmentSystem.Credit(this, id, 1);
            switch (order)
            {
                case RaidOrder.Scout: raid.detected = true; return "細作已查清來軍動向。";
                case RaidOrder.Garrison: raid.guards = party; return "守將已領命，將在敵軍抵達時參戰。";
                case RaidOrder.Prepare: raid.preparation = 5 + Fortification(raid); return "已據險佈防，迎敵時獲得防護。";
                default:
                    raid.counter = "disrupted";
                    int reduction = order == RaidOrder.Rumor ? 25 : order == RaidOrder.Intercept ? 20 : 30;
                    raid.troops -= raid.troops * reduction / 100;
                    return "敵方情報失靈，來軍兵力已削弱，敵方奇策亦遭破壞。";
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
