using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        /// <summary>
        /// v1129 Koei Shinsei 「據點與資源點」 management screen:
        /// - Switch active courtyard to any owned stronghold/town (#9)
        /// - Move members between owned strongholds
        /// - View &amp; raid regional resource nodes tethered to sects (#14)
        /// </summary>
        internal void ShowStrongholdsAndResources(GameState state, Action<string> onSwitchStronghold,
            Action onMove, Action<RegionalResourceNode> onRaidResource, Action<string> onViewOnMap, Action close)
        {
            var mapData = WorldMapData.Load();
            string activeLabel = mapData.NodeLabel(state.ActiveStrongholdId);
            string heroLabel = state.LocationStatus(GameState.HeroId);
            string partyLabel = mapData.NodeLabel(state.PartyNode);
            ShowCreation("據點分舵與資源點",
                new[] { $"目前庭院：{activeLabel}　｜　掌門：{heroLabel}　｜　遠征隊位置：{partyLabel}（隊伍或轄下據點於鄰近 1 站內方可奇襲資源點）" },
                new[] { ("關閉", close) }, null);

            // ── Section 1: Owned Strongholds (Switch Courtyard & Relocate Hero) ──
            SectionHeader("◆ 本門轄下據點（每處皆有獨立建設庭院，可切換建設）");
            foreach (string nodeId in state.OwnedStrongholds())
            {
                string label = nodeId == state.StartNode ? $"{mapData.NodeLabel(nodeId)}（本門總舵）" : mapData.NodeLabel(nodeId);
                bool isViewing = nodeId == state.ActiveStrongholdId;
                var rec = state.GetOrCreateStronghold(nodeId, "player");
                int bCount = (nodeId == state.ActiveStrongholdId ? state.Buildings.Count(b => b != null) : rec.buildingIds.Count(id => !string.IsNullOrEmpty(id)));

                var row = CreationRow("據點_" + nodeId, 86);
                var bg = row.gameObject.AddComponent<Image>();
                bg.color = isViewing ? new Color(0.14f, 0.16f, 0.24f, 0.95f) : KoeiUiKit.IndigoButton;
                KoeiUiKit.AddKoeiCorners(row, 10, 1.6f, isViewing ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine);
                if (isViewing) UiKit.AccentStripe(row, KoeiUiKit.GoldBright, 5);

                var tLbl = Label(row, label, 21, TextAnchor.MiddleLeft);
                tLbl.font = UiKit.Font("Names", font);
                tLbl.color = isViewing ? KoeiUiKit.GoldBright : KoeiUiKit.Ivory;
                Anchor(tLbl.rectTransform, new(0, 1), new(1, 1), new(18, -38), new(-310, -8));

                var dLbl = Label(row, $"已建屋舍 {bCount} 棟　｜　{(isViewing ? "目前正於此處院落" : "點擊可切入此處庭院興建或拆除屋舍")}", 17, TextAnchor.MiddleLeft);
                dLbl.color = KoeiUiKit.IvoryMuted;
                Anchor(dLbl.rectTransform, Vector2.zero, Vector2.one, new(18, 8), new(-310, -38));

                string captured = nodeId;
                if (!isViewing)
                {
                    var swBtn = Button(row, "進入庭院", () => onSwitchStronghold?.Invoke(captured));
                    StyleKoeiButton(swBtn, true);
                    Anchor(swBtn, new(1, 0.5f), new(1, 0.5f), new(-286, -22), new(-156, 22));
                }
                SectionHeader("在此城");
                var orders = CreationRow("移動_" + nodeId, 42);
                var move = Button(orders, "移動", () => ChooseAssignment(state, "選擇移動人員",
                    AssignmentSystem.MoveAction, state.People.Count(), ChooseDestination, Redisplay,
                    extraBlock: id => state.PersonNode(id) == captured ? null : "不在此城"));
                StyleKoeiButton(move, true);
                Anchor(move, new(1, 0), Vector2.one, new(-146, 1), new(-16, -1));
                foreach (string member in state.PeopleAt(captured))
                {
                    string weapon = member == GameState.HeroId ? state.Protagonist.weapon : state.Disciples.Find(d => d.id == member)?.weapon;
                    string rank = state.FighterRank(state.MemberLines(member), weapon);
                    var personRow = CreationRow("在此城_" + member, 42);
                    var text = Label(personRow, $"{state.SparName(member)}　{rank}", 18, TextAnchor.MiddleLeft);
                    text.color = KoeiUiKit.Ivory;
                    Anchor(text.rectTransform, Vector2.zero, Vector2.one, new(18, 0), new(-16, 0));
                }
            }

            void Redisplay() => ShowStrongholdsAndResources(state, onSwitchStronghold, onMove, onRaidResource, onViewOnMap, close);

            void ChooseDestination(string[] members)
            {
                ShowCreation("選擇目的地", Array.Empty<string>(), new[] { ("返回據點", (Action)Redisplay) }, null);
                foreach (string destination in state.OwnedStrongholds())
                {
                    string block = members.Select(id => state.MovePersonBlock(id, destination)).FirstOrDefault(reason => reason != null);
                    string details = block ?? string.Join("\n", members.Select(id => $"{state.SparName(id)}　路程 {state.SupportDays(id, destination)} 日"));
                    CreationChoice(mapData.NodeLabel(destination), details, null, block != null ? null : () =>
                    {
                        string message = state.MovePeople(members, destination);
                        onMove?.Invoke();
                        Refresh(state);
                        Redisplay();
                        Message(message);
                    });
                }
            }

            // ── Section 2: Regional Resource Nodes (#14 + proximity check + map jump) ──
            SectionHeader("◆ 江湖資源點（須率隊或據點鄰近 1 站內方可奇襲奪取；點「地圖查看」可定位位置）");
            foreach (var res in GameState.RegionalResources.OrderBy(r => state.PlayerOwnsResource(r.id) ? 0 : 1).ThenBy(r => state.ResourceHopDistance(r)))
            {
                bool mine = state.PlayerOwnsResource(res.id);
                bool inRange = state.CanRaidResource(res, out int hops);
                string ownerName = state.ResourceHolderLabel(res); // v1129 S2ECON: current holder or 無主
                string distTag = mine ? "已掌控" : (inRange ? (hops == 0 ? "同站・可奇襲" : "鄰近 1 站・可奇襲") : $"距 {hops} 站・須靠近");
                string yieldText = string.Join("・", new[]
                {
                    res.silverPerXun > 0 ? $"銀 +{res.silverPerXun}/旬" : null,
                    res.foodPerXun > 0 ? $"糧 +{res.foodPerXun}/旬" : null,
                    res.materialsPerXun > 0 ? $"建材 +{res.materialsPerXun}/旬" : null,
                    res.healBonus > 0 ? "自動加速療傷" : null,
                    res.neigongPct > 0 ? $"內功修習 +{res.neigongPct}%" : null
                }.Where(s => s != null));

                var row = CreationRow("資源點_" + res.id, 98);
                var bg = row.gameObject.AddComponent<Image>();
                bg.color = mine ? new Color(0.10f, 0.17f, 0.16f, 0.94f) : KoeiUiKit.IndigoButton;
                KoeiUiKit.AddKoeiCorners(row, 10, 1.5f, mine ? KoeiUiKit.Emerald : (inRange ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine));
                if (mine) UiKit.AccentStripe(row, KoeiUiKit.Emerald, 5);
                else if (inRange) UiKit.AccentStripe(row, KoeiUiKit.GoldBright, 4);

                var tLbl = Label(row, $"{res.name}　【{ownerName}】　（從屬：{mapData.NodeLabel(res.parentNode)}・{distTag}）", 19, TextAnchor.MiddleLeft);
                tLbl.font = UiKit.Font("Names", font);
                tLbl.color = mine ? KoeiUiKit.Emerald : (inRange ? KoeiUiKit.GoldBright : KoeiUiKit.Ivory);
                Anchor(tLbl.rectTransform, new(0, 1), new(1, 1), new(18, -36), new(-320, -6));

                var dLbl = Label(row, $"每旬效用：{yieldText}\n{res.desc}", 16, TextAnchor.UpperLeft);
                dLbl.color = KoeiUiKit.IvoryMuted;
                dLbl.resizeTextForBestFit = false;
                Anchor(dLbl.rectTransform, Vector2.zero, Vector2.one, new(18, 6), new(-320, -36));

                string capturedNode = res.parentNode;
                var mapBtn = Button(row, "地圖查看 ›", () => onViewOnMap?.Invoke(capturedNode));
                StyleKoeiButton(mapBtn, false);
                Anchor(mapBtn, new(1, 0.5f), new(1, 0.5f), new(-304, -22), new(-184, 22));

                if (!mine)
                {
                    var capturedRes = res;
                    bool canRaid = inRange && state.ActionPoints >= 1;
                    string btnText = !inRange ? $"距{hops}站未達" : (state.ActionPoints < 1 ? "行動力不足" : "奇襲奪取(行1)");
                    var raidBtn = Button(row, btnText, canRaid ? () => onRaidResource?.Invoke(capturedRes) : null);
                    StyleKoeiButton(raidBtn, canRaid);
                    Anchor(raidBtn, new(1, 0.5f), new(1, 0.5f), new(-174, -22), new(-14, 22));
                }
            }

            void SectionHeader(string title)
            {
                var hdr = CreationRow("分區標題", 38);
                var img = hdr.gameObject.AddComponent<Image>();
                img.color = KoeiUiKit.IndigoDeep;
                KoeiUiKit.AddKoeiCorners(hdr, 8, 1.5f, KoeiUiKit.GoldLine);
                var lbl = Label(hdr, title, 20, TextAnchor.MiddleLeft);
                lbl.font = UiKit.Font("Titles", font);
                lbl.color = KoeiUiKit.GoldBright;
                Anchor(lbl.rectTransform, Vector2.zero, Vector2.one, new(16, 0), new(-16, 0));
            }
        }
    }
}
