using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        private GameState resourceState;
        private readonly RectTransform[] resourceCells = new RectTransform[6];
        private RectTransform resourceTooltip;
        private Text resourceTooltipTitle, resourceTooltipBody;
        private static readonly string[] MonthlyResourceLabels = { "銀兩", "糧食", "材料", "聲望", "門人", "行動力" };

        private void BindResourceBreakdown(RectTransform cell, int index)
        {
            if (cell == null) return;
            if (index >= 0 && index < resourceCells.Length)
                resourceCells[index] = cell;
            if (cell.TryGetComponent<Graphic>(out var graphic))
                graphic.raycastTarget = true;
            if (index == 5 && cell.TryGetComponent<ApHud>(out var hud))
            {
                hud.UseExternalBreakdown = true;
                hud.Inspected += () => ShowResourceBreakdown(5);
                hud.Exited += HideResourceBreakdown;
                return;
            }
            var trigger = cell.gameObject.GetComponent<EventTrigger>() ?? cell.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => ShowResourceBreakdown(index));
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => HideResourceBreakdown());
            trigger.triggers.Add(enter);
            trigger.triggers.Add(exit);
        }

        internal void HideResourceBreakdown()
        {
            if (resourceTooltip != null)
                resourceTooltip.gameObject.SetActive(false);
        }

        internal void ShowResourceBreakdown(int index)
        {
            if (resourceState == null || index < 0 || index >= MonthlyResourceLabels.Length) return;
            var rows = resourceState.MonthlyResourceBreakdown(index);
            var flows = rows.Where(row => row.kind == ResourceBreakdownKind.Flow).ToArray();
            var lines = new List<string>();
            if (flows.Length > 0)
                lines.Add($"預估淨變動　{flows.Sum(row => row.value):+0;-0;0}");
            lines.AddRange(rows.Select(row => row.kind switch
            {
                ResourceBreakdownKind.Flow => $"{row.source}　{row.value:+0;-0;0}",
                ResourceBreakdownKind.Count => $"{row.source}　{row.value}",
                _ => row.source
            }));
            if (index == 3)
            {
                lines.InsertRange(0, new[]
                {
                    $"總聲望 {resourceState.Reputation}　{resourceState.FameSpectrum}",
                    $"善名 {resourceState.GoodFame}　惡名 {resourceState.EvilFame}",
                    $"中立名氣 {resourceState.NeutralFame}", ""
                });
            }
            if (index == 5 && !string.IsNullOrWhiteSpace(resourceState.ApDescription))
            {
                lines.Add("");
                lines.Add("每旬行動力來源");
                lines.Add(resourceState.ApDescription.Replace("代掌門", "總管"));
            }
            var cell = index < resourceCells.Length ? resourceCells[index] : null;
            ShowResourceTooltip(cell, $"{MonthlyResourceLabels[index]}・本旬收支", string.Join("\n", lines));
        }

        private void ShowResourceTooltip(RectTransform cell, string heading, string body)
        {
            if (canvas == null) return;
            const float width = 360f;
            if (resourceTooltip == null || resourceTooltip.parent != canvas)
            {
                if (resourceTooltip != null) UnityEngine.Object.Destroy(resourceTooltip.gameObject);
                resourceTooltip = Rect("資源收支提示", canvas);
                var bg = resourceTooltip.gameObject.AddComponent<Image>();
                bg.color = KoeiUiKit.IndigoDeep;
                bg.raycastTarget = false;
                KoeiUiKit.AddKoeiCorners(resourceTooltip, 10f, 1.5f, KoeiUiKit.GoldAntique);

                resourceTooltipTitle = Label(resourceTooltip, "", 20, TextAnchor.MiddleLeft);
                resourceTooltipTitle.font = UiKit.Font("Names", font);
                resourceTooltipTitle.fontStyle = FontStyle.Bold;
                resourceTooltipTitle.color = KoeiUiKit.GoldBright;
                resourceTooltipTitle.raycastTarget = false;
                Anchor(resourceTooltipTitle.rectTransform, Vector2.up, Vector2.one, new(14, -38), new(-14, -10));

                var rule = Rect("Rule", resourceTooltip);
                Anchor(rule, Vector2.up, Vector2.one, new(14, -42), new(-14, -41));
                var ruleImg = rule.gameObject.AddComponent<Image>();
                ruleImg.color = KoeiUiKit.GoldLine;
                ruleImg.raycastTarget = false;

                resourceTooltipBody = Label(resourceTooltip, "", 18, TextAnchor.UpperLeft);
                resourceTooltipBody.color = KoeiUiKit.Ivory;
                resourceTooltipBody.horizontalOverflow = HorizontalWrapMode.Wrap;
                resourceTooltipBody.verticalOverflow = VerticalWrapMode.Overflow;
                resourceTooltipBody.resizeTextForBestFit = false;
                resourceTooltipBody.lineSpacing = 1.14f;
                resourceTooltipBody.raycastTarget = false;
                Anchor(resourceTooltipBody.rectTransform, Vector2.zero, Vector2.one, new(14, 12), new(-14, -48));
            }

            resourceTooltipTitle.text = heading;
            resourceTooltipBody.text = body;
            float bodyH = PreferredHeight(resourceTooltipBody, width - 28f);
            float height = Mathf.Ceil(48f + bodyH + 14f);

            resourceTooltip.pivot = new Vector2(0, 1);
            resourceTooltip.anchorMin = resourceTooltip.anchorMax = new Vector2(.5f, .5f);
            resourceTooltip.sizeDelta = new Vector2(width, height);

            var bounds = canvas.rect;
            float x = -width * 0.5f;
            float y = bounds.yMax - 86f;
            if (cell != null)
            {
                var corners = new Vector3[4];
                cell.GetWorldCorners(corners);
                Vector2 belowLeft = canvas.InverseTransformPoint(corners[0]);
                Vector2 belowRight = canvas.InverseTransformPoint(corners[3]);
                float centerX = (belowLeft.x + belowRight.x) * 0.5f;
                x = Mathf.Clamp(centerX - width * 0.5f, bounds.xMin + 8f, bounds.xMax - width - 8f);
                y = Mathf.Clamp(belowLeft.y - 6f, bounds.yMin + height + 8f, bounds.yMax - 8f);
            }
            resourceTooltip.anchoredPosition = new Vector2(x, y) - bounds.center;
            resourceTooltip.SetAsLastSibling();
            resourceTooltip.gameObject.SetActive(true);
        }
    }
}
