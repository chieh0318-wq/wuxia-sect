using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    internal sealed class HierarchyTier
    {
        public string rankTitle;
        public int maxSeats;
        public int estimatedTotal;
        public readonly List<(string id, string name, string role, string portrait, string gender, string rank, Action inspect)> members = new();
    }

    internal sealed class SectHierarchyView
    {
        public string sectId, sectName, scaleLabel, subtitle;
        public readonly List<HierarchyTier> tiers = new();
    }

    public sealed partial class SectUI
    {
        /// <summary>
        /// v1129: displays the visual sect hierarchy tree (掌門 → 長老 → 堂主／執事 → 內門 → 外門) with seat counts
        /// scaled by sect size/tier. Supports both 本門 and all known 江湖門派.
        /// </summary>
        internal void ShowHierarchyTree(string[] filterNames, int activeFilter, Action<int> selectFilter,
            SectHierarchyView[] sects, int selectedSect, Action<int> selectSect, string heading, Action close)
        {
            ShowCreation(heading, Array.Empty<string>(), new[] { ("關閉", (Action)(() => { CloseModal(force: true); close?.Invoke(); })) }, null);
            var bar = CreationRow("名錄分類", 46);
            var barLayout = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            barLayout.spacing = 8;
            barLayout.childControlWidth = barLayout.childControlHeight = true;
            for (int i = 0; i < filterNames.Length; i++)
            {
                int idx = i;
                var tab = Button(bar, filterNames[i], () => selectFilter(idx));
                UiKit.Skin(tab.GetComponent<Image>(), i == activeFilter ? "Selected" : "Wood");
            }

            float bodyH = Mathf.Max(480f, ((RectTransform)modalList.parent).rect.height - 64f);
            var row = CreationRow("階級樹主區", bodyH);
            bool multi = sects != null && sects.Length > 1;
            float leftFrac = multi ? 0.28f : 0f;

            if (multi)
            {
                var leftPane = Panel("門派清單", row, Vector2.zero, new(leftFrac, 1), Vector2.zero, new(-10, 0));
                var list = ScrollList(leftPane, new(10, 10), new(-22, -10));
                for (int i = 0; i < sects.Length; i++)
                {
                    int idx = i;
                    var s = sects[i];
                    var btn = Button(list, $"{s.sectName}\n{s.scaleLabel}", () => selectSect(idx));
                    btn.GetComponent<LayoutElement>().preferredHeight = 64;
                    UiKit.Skin(btn.GetComponent<Image>(), i == selectedSect ? "Selected" : "Wood");
                    var txt = btn.GetComponentInChildren<Text>();
                    txt.fontSize = txt.resizeTextMaxSize = 18;
                    txt.color = i == selectedSect ? UiKit.HeaderGold : CardText;
                }
                AttachScrollbar((RectTransform)list.parent, leftPane, Vector2.right, new(-16, 10), new(-6, -10));
            }

            var rightPane = Panel("階級架構", row, new(leftFrac, 0), Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Skin(rightPane.GetComponent<Image>(), "Wood");
            var content = ScrollList(rightPane, new(18, 14), new(-30, -14));
            var view = sects != null && selectedSect >= 0 && selectedSect < sects.Length ? sects[selectedSect] : null;
            if (view == null)
            {
                AddLine(content, "暫無門派資料。", 22);
            }
            else
            {
                var titleLine = Label(content, $"{view.sectName}　【{view.scaleLabel}】", 26, TextAnchor.MiddleLeft);
                titleLine.color = UiKit.HeaderGold;
                titleLine.fontStyle = FontStyle.Bold;
                titleLine.gameObject.AddComponent<LayoutElement>().preferredHeight = 36;

                if (!string.IsNullOrEmpty(view.subtitle))
                {
                    var sub = Label(content, view.subtitle, 18, TextAnchor.MiddleLeft);
                    sub.color = CardMuted;
                    sub.gameObject.AddComponent<LayoutElement>().preferredHeight = 28;
                }

                for (int t = 0; t < view.tiers.Count; t++)
                {
                    var tier = view.tiers[t];
                    if (t > 0)
                    {
                        var conn = Label(content, "▼", 18, TextAnchor.MiddleCenter);
                        conn.color = new Color(.85f, .68f, .38f, .85f);
                        conn.gameObject.AddComponent<LayoutElement>().preferredHeight = 22;
                    }

                    var tierBox = Panel("層級_" + tier.rankTitle, content, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, false);
                    UiKit.Skin(tierBox.GetComponent<Image>(), "Lacquer");
                    int countShown = tier.members.Count;
                    int cols = Mathf.Clamp(Mathf.Max(countShown, Math.Min(tier.maxSeats, 4)), 1, 4);
                    int rowsNeeded = Math.Max(1, (Math.Max(countShown, Math.Min(tier.maxSeats, 4)) + cols - 1) / cols);
                    float boxH = 40f + rowsNeeded * 76f + (rowsNeeded - 1) * 8f + 14f;
                    tierBox.gameObject.AddComponent<LayoutElement>().preferredHeight = boxH;

                    bool overCapacity = tier.maxSeats >= 0 && countShown > tier.maxSeats;
                    string seatInfo = overCapacity
                        ? $"在任 {countShown}／編制 {tier.maxSeats} 席（超編）"
                        : tier.estimatedTotal > 0
                        ? $"編制：{tier.maxSeats} 席（推估門人約 {tier.estimatedTotal} 人）"
                        : tier.maxSeats < 0 ? $"在冊 {tier.members.Count} 人／不限名額" : $"在任 {tier.members.Count}／編制 {tier.maxSeats} 席";
                    var hdr = Label(tierBox, $"【{tier.rankTitle}】　{seatInfo}", 19, TextAnchor.MiddleLeft);
                    hdr.color = UiKit.HeaderGold;
                    Anchor(hdr.rectTransform, Vector2.up, Vector2.one, new(14, -34), new(-14, -6));

                    var gridObj = Rect("席位網格", tierBox);
                    Anchor(gridObj, Vector2.zero, Vector2.one, new(12, 10), new(-12, -38));
                    var grid = gridObj.gameObject.AddComponent<GridLayoutGroup>();
                    float availW = (creationListWidth * (1f - leftFrac)) - 86f;
                    grid.cellSize = new Vector2((availW - (cols - 1) * 10f) / cols, 74f);
                    grid.spacing = new Vector2(10f, 8f);
                    grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                    grid.constraintCount = cols;

                    foreach (var m in tier.members)
                    {
                        var member = m;
                        var node = Button(gridObj, "", member.inspect);
                        node.GetComponent<Button>().interactable = member.inspect != null;
                        UiKit.Skin(node.GetComponent<Image>(), "Wood");
                        var pic = Rect("Pic", node);
                        Anchor(pic, Vector2.zero, Vector2.up, new(6, 6), new(54, -6));
                        AddImage(pic, PortraitService.Resolve(member.portrait, member.gender));
                        var nm = Label(node, $"{member.name}  {member.rank}", 18, TextAnchor.MiddleLeft);
                        nm.color = CardGold;
                        Anchor(nm.rectTransform, Vector2.up, Vector2.one, new(62, -38), new(-8, -4));
                        var rl = Label(node, member.role ?? tier.rankTitle, 15, TextAnchor.MiddleLeft);
                        rl.color = CardMuted;
                        Anchor(rl.rectTransform, Vector2.zero, Vector2.right, new(62, 6), new(-8, 34));
                    }

                    int emptySlots = overCapacity ? 0 : Math.Min(tier.maxSeats, 4) - countShown;
                    for (int e = 0; e < emptySlots; e++)
                    {
                        var empty = Panel("空席", gridObj, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, false);
                        empty.GetComponent<Image>().color = new Color(.14f, .11f, .09f, .55f);
                        var lbl = Label(empty, tier.estimatedTotal > 0 ? $"門下{tier.rankTitle}（未詳名錄）" : "（虛位以待）", 16, TextAnchor.MiddleCenter);
                        lbl.color = new Color(.65f, .58f, .48f);
                        Fill(lbl.rectTransform, 6);
                    }
                }
            }
            AttachScrollbar((RectTransform)content.parent, rightPane, Vector2.right, new(-18, 12), new(-8, -12));
        }
    }
}
