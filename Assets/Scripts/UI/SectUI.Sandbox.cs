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
            var owned = state.OwnedStrongholds();
            int shigao = state.StrongholdPopulationBonus();
            ShowCreation("據點分舵與資源點",
                new[] { $"目前庭院：{activeLabel}　｜　轄下共 {owned.Length} 城（石高編制 +{shigao}・全門床位 {state.Beds}）　｜　遠征隊：{partyLabel}" },
                new[] { ("關閉", close) }, null);

            // ── Section 1: Owned Strongholds (Switch Courtyard, Branch Governor & Per-City Delegation) ──
            SectionHeader("◆ 本門轄下據點（總舵維持六大專職；分城可派駐執行官並開啟單城委任自治）");
            foreach (string nodeId in owned)
            {
                bool isHome = nodeId == state.StartNode;
                string label = isHome ? $"{mapData.NodeLabel(nodeId)}（本門總舵）" : mapData.NodeLabel(nodeId);
                bool isViewing = nodeId == state.ActiveStrongholdId;
                var rec = state.GetOrCreateStronghold(nodeId, "player");
                int bCount = (nodeId == state.ActiveStrongholdId ? state.Buildings.Count(b => b != null) : rec.buildingIds.Count(id => !string.IsNullOrEmpty(id)));

                string govLine;
                if (isHome)
                {
                    govLine = "總舵政務由六大專職與委任內政統籌";
                }
                else
                {
                    bool activeGov = state.StrongholdHasActiveGovernor(nodeId, out string govName, out float govEff);
                    string govState = string.IsNullOrEmpty(rec.governorId)
                        ? "執行官：未指派（須先指派執行官方可委任）"
                        : activeGov
                            ? $"執行官：{govName}（在城內・產出 {Mathf.RoundToInt(govEff * 100)}%）"
                            : $"執行官：{govName}（赴任途中）";
                    string delState = rec.autoDelegate
                        ? $"委任：{GameState.BranchDelegatePolicies[Mathf.Clamp(rec.delegatePolicy, 0, GameState.BranchDelegatePolicies.Length - 1)].name}"
                        : "直轄手動";
                    govLine = $"{govState}　｜　{delState}";
                }

                var row = CreationRow("據點_" + nodeId, isHome ? 86 : 110);
                var bg = row.gameObject.AddComponent<Image>();
                bg.color = isViewing ? new Color(0.14f, 0.16f, 0.24f, 0.95f) : KoeiUiKit.IndigoButton;
                KoeiUiKit.AddKoeiCorners(row, 10, 1.6f, isViewing ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine);
                if (isViewing) UiKit.AccentStripe(row, KoeiUiKit.GoldBright, 5);

                int rightPad = isHome ? -170 : -430;
                var tLbl = Label(row, $"{label}　【屋舍 {bCount} 棟】", 21, TextAnchor.MiddleLeft);
                tLbl.font = UiKit.Font("Names", font);
                tLbl.color = isViewing ? KoeiUiKit.GoldBright : KoeiUiKit.Ivory;
                Anchor(tLbl.rectTransform, new(0, 1), new(1, 1), new(18, -40), new(rightPad, -8));

                var dLbl = Label(row, govLine + $"\n{(isViewing ? "目前正於此處院落" : "可點擊「進入庭院」獨立建設或拆除屋舍")}", 16, TextAnchor.UpperLeft);
                dLbl.color = KoeiUiKit.IvoryMuted;
                Anchor(dLbl.rectTransform, Vector2.zero, Vector2.one, new(18, 8), new(rightPad, -42));

                string captured = nodeId;
                if (!isViewing)
                {
                    var swBtn = Button(row, "進入庭院", () => onSwitchStronghold?.Invoke(captured));
                    StyleKoeiButton(swBtn, true);
                    Anchor(swBtn, new(1, 0.5f), new(1, 0.5f), new(-154, -22), new(-16, 22));
                }
                if (!isHome)
                {
                    float bx = isViewing ? -154f : -288f;
                    var govBtn = Button(row, string.IsNullOrEmpty(rec.governorId) ? "派執行官" : "換執行官",
                        () => ChooseGovernor(captured));
                    StyleKoeiButton(govBtn, false);
                    Anchor(govBtn, new(1, 0.5f), new(1, 0.5f), new(bx - 124f, -22), new(bx, 22));

                    string polLabel = rec.autoDelegate
                        ? "委任：" + GameState.BranchDelegatePolicies[Mathf.Clamp(rec.delegatePolicy, 0, GameState.BranchDelegatePolicies.Length - 1)].name
                        : "開啟委任";
                    var delBtn = Button(row, polLabel, () =>
                    {
                        if (string.IsNullOrEmpty(rec.governorId))
                        {
                            Message("請先為此分城指派一名「分城執行官」；開啟委任後，執行官人在城內時才會自動建設。");
                            return;
                        }
                        if (!rec.autoDelegate)
                        {
                            rec.autoDelegate = true;
                            rec.delegatePolicy = 0;
                        }
                        else if (rec.delegatePolicy + 1 < GameState.BranchDelegatePolicies.Length)
                        {
                            rec.delegatePolicy++;
                        }
                        else
                        {
                            rec.autoDelegate = false;
                        }
                        onMove?.Invoke();
                        Refresh(state);
                        Redisplay();
                    });
                    StyleKoeiButton(delBtn, rec.autoDelegate);
                    Anchor(delBtn, new(1, 0.5f), new(1, 0.5f), new(bx - 262f, -22), new(bx - 132f, 22));
                }
                SectionHeader("在此城");
                var orders = CreationRow("移動_" + nodeId, 42);
                var move = Button(orders, "移動", () => ChooseAssignment(state, "選擇移動人員",
                    AssignmentSystem.MoveAction, state.People.Count(), ChooseDestination, Redisplay,
                    rowDetail: state.LocationStatus));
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

            void ChooseGovernor(string targetNodeId)
            {
                var curRec = state.GetOrCreateStronghold(targetNodeId, "player");
                ShowCreation($"指派執行官・{mapData.NodeLabel(targetNodeId)}",
                    new[] { "分城執行官須人在城內，方能自動興建與加成產出；若選擇總舵或他城門人，任命後將即刻動身赴任。" },
                    new[] { ("返回據點", (Action)Redisplay) }, null);
                if (!string.IsNullOrEmpty(curRec.governorId))
                {
                    CreationChoice("卸任目前執行官（關閉單城委任）", $"目前執行官：{state.SparName(curRec.governorId)}", null, () =>
                    {
                        string msg = state.AssignStrongholdGovernor(targetNodeId, null);
                        onMove?.Invoke();
                        Refresh(state);
                        Redisplay();
                        Message(msg);
                    });
                }
                var candidates = state.Disciples
                    .Where(d => d != null && !state.IsDispatched(d.id) && !state.IsMoving(d.id))
                    .OrderByDescending(d => state.PersonNode(d.id) == targetNodeId ? 1 : 0)
                    .ThenByDescending(d => AssignmentSystem.Attribute(state, d.id, "wit") + AssignmentSystem.Attribute(state, d.id, "cha"))
                    .ToArray();
                foreach (var d in candidates)
                {
                    bool inCity = state.PersonNode(d.id) == targetNodeId;
                    string loc = state.LocationStatus(d.id);
                    int wit = AssignmentSystem.Attribute(state, d.id, "wit");
                    int cha = AssignmentSystem.Attribute(state, d.id, "cha");
                    string desc = $"{(inCity ? "【人在此城・即刻履職】" : loc)}　悟性 {wit}・魅力 {cha}";
                    string mid = d.id;
                    CreationChoice(d.name, desc, null, () =>
                    {
                        string msg = state.AssignStrongholdGovernor(targetNodeId, mid);
                        onMove?.Invoke();
                        Refresh(state);
                        Redisplay();
                        Message(msg);
                    });
                }
            }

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
