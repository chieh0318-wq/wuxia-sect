using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    /// <summary>
    /// Koei Nobunaga's Ambition: Shinsei style 門派旬報 (10-day turn settlement):
    /// full-body transparent advisor standee breaking out on the left, translucent deep-indigo
    /// ledger panel with antique-gold L-corners, 3 KPI net cards, and high-contrast dark rows on the right.
    /// </summary>
    public sealed partial class SectUI
    {
        internal static readonly Color Income = new(.18f, .48f, .24f), Expense = new(.66f, .18f, .14f);

        internal void ShowMonthScroll(string title, IList<string> lines, (int silver, int food, int reputation)? net, Action closed,
            string advisorPortrait = null, string advisorGender = "女", string advisorName = "軍師")
        {
            ShowModal("", Array.Empty<string>(), new[] { ("收卷續行", (Action)(() => CloseModal())) }, closed: closed);
            Anchor(modalCard, Vector2.one * .5f, Vector2.one * .5f, new(-720, -445), new(720, 445));
            var modalImg = modalCard.GetComponent<Image>();
            modalImg.sprite = null;
            modalImg.color = new Color(0, 0, 0, 0);

            characterDecoration = MapUi.Rect(modalCard, "門派旬報", 0, 0, 1440, 810);
            var page = characterDecoration;

            // ── Right Deep-Indigo Koei Panel (placed first so left standee overlaps cleanly) ──
            var panel = MapUi.Panel(page, "旬報主框", 410, 18, 1012, 774, KoeiUiKit.IndigoDeep);
            KoeiUiKit.AddKoeiCorners(panel, 20, 2.5f, KoeiUiKit.GoldAntique);

            // Sweeping Top Banner
            var banner = MapUi.Rect(panel, "卷首橫幅", 18, 16, 976, 86);
            var bannerImg = banner.gameObject.AddComponent<Image>();
            bannerImg.sprite = KoeiUiKit.HGradient("month_banner", new Color(0.11f, 0.16f, 0.25f, 0.94f), new Color(0.055f, 0.078f, 0.118f, 0.10f));
            bannerImg.raycastTarget = false;
            MapUi.Panel(banner, "橫幅金線", 0, 84, 976, 2, KoeiUiKit.GoldLine);

            var seal = MapUi.Panel(banner, "旬報印", 14, 12, 62, 62, KoeiUiKit.CrimsonSeal);
            KoeiUiKit.AddKoeiCorners(seal, 8, 1.5f, KoeiUiKit.GoldBright);
            MapUi.Text(seal, "旬", 0, 0, 62, 62, 34, KoeiUiKit.GoldBright, TextAnchor.MiddleCenter, "Titles");

            string heading = lines.Count > 0 && lines[0].EndsWith("結算", StringComparison.Ordinal) ? lines[0] : "本旬結算";
            string displayTitle = title == "門派月報" ? "門派旬報" : title;
            MapUi.Text(banner, displayTitle, 94, 6, 560, 44, 36, KoeiUiKit.GoldBright, TextAnchor.MiddleLeft, "Titles");
            MapUi.Text(banner, heading + "　・　每旬十日一結", 94, 50, 660, 28, 19, KoeiUiKit.IvoryMuted, TextAnchor.MiddleLeft, "Names");

            // ── 3 Horizontal KPI Net Cards ──
            float contentTop = 116;
            if (net.HasValue)
            {
                KpiCard(panel, "hud_silver", "本旬銀兩", net.Value.silver, 18, contentTop, 314);
                KpiCard(panel, "hud_food",   "本旬糧食", net.Value.food,   349, contentTop, 314);
                KpiCard(panel, "hud_rep",    "本旬聲望", net.Value.reputation, 680, contentTop, 314);
                contentTop += 84;
            }

            // ── Scrollable Dark-Indigo Ledger Entries ──
            var listWrap = MapUi.Panel(panel, "卷右外框", 18, contentTop, 976, 756 - contentTop, new Color(0.035f, 0.050f, 0.080f, 0.65f));
            KoeiUiKit.AddKoeiCorners(listWrap, 10, 1.5f, KoeiUiKit.GoldLine);
            var viewport = MapUi.Panel(listWrap, "奏摺內文", 8, 8, 960, 740 - contentTop, new Color(0, 0, 0, 0));
            viewport.gameObject.AddComponent<RectMask2D>();
            var rows = MapUi.Rect(viewport, "條目", 0, 0, 944, 0);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = rows;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 45;

            float y = 6;
            int rowIdx = 0;
            SectionHeader("◆ 山門收支與內務");
            foreach (string raw in lines.Skip(heading == (lines.Count > 0 ? lines[0] : null) ? 1 : 0))
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (raw == "江湖大事")
                {
                    y += 10;
                    SectionHeader("◆ 江湖大事與風聞");
                    continue;
                }
                var (icon, tone) = ReportStyleDark(raw);
                const int minimumHeight = 46;
                var row = MapUi.Panel(rows, "條", 4, y, 936, minimumHeight,
                    rowIdx++ % 2 == 0 ? KoeiUiKit.IndigoRowAlt : new Color(0, 0, 0, 0));
                var text = MapUi.Text(row, raw, 56, 8, 870, minimumHeight - 16, 20, tone, TextAnchor.UpperLeft);
                text.lineSpacing = 1.15f;
                int height = Mathf.Max(minimumHeight, Mathf.CeilToInt(text.preferredHeight) + 16);
                row.sizeDelta = new Vector2(936, height);
                text.rectTransform.sizeDelta = new Vector2(870, height - 16);
                var mark = MapUi.Rect(row, icon, 14, (height - 30) / 2f, 30, 30).gameObject.AddComponent<RawImage>();
                mark.texture = UiKit.Icon(icon);
                mark.enabled = mark.texture != null;
                mark.raycastTarget = false;
                y += height + 4;
            }
            rows.sizeDelta = new Vector2(944, y + 12);

            // ── Left Breakout Full-Body Transparent Standee + Spoken Ribbon ──
            var standeeTex = KoeiUiKit.ResolveStandeeOrPortrait(advisorPortrait, advisorGender);
            var standeeBox = MapUi.Rect(page, "軍師立繪", -18, 0, 470, 796);
            var standeeImg = standeeBox.gameObject.AddComponent<RawImage>();
            standeeImg.texture = standeeTex;
            standeeImg.raycastTarget = false;
            if (standeeTex != null && standeeTex.height > 0)
            {
                var fitter = standeeBox.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fitter.aspectRatio = (float)standeeTex.width / standeeTex.height;
            }

            var speechCard = MapUi.Panel(page, "軍師語錄", 14, 622, 412, 168, KoeiUiKit.IndigoDeep);
            KoeiUiKit.AddKoeiCorners(speechCard, 12, 2f, KoeiUiKit.GoldAntique);
            MapUi.Text(speechCard, $"{advisorName}　・　門派軍師", 18, 12, 376, 34, 22, KoeiUiKit.GoldBright, TextAnchor.MiddleLeft, "Names");
            MapUi.Panel(speechCard, "語錄線", 18, 48, 376, 1, KoeiUiKit.GoldLine);
            string moodLine = !net.HasValue
                ? "「行旅途中的門中帳目已彙整於右，請掌門過目。」"
                : net.Value.silver < 0 || net.Value.food < 0
                    ? "「本旬銀糧略有入不敷出，還請掌門斟酌開源或派駐專職總管。」"
                    : "「本旬山門安泰、收支穩健，各項事務皆已妥帖記於卷右。」";
            var speech = MapUi.Text(speechCard, moodLine, 18, 56, 376, 102, 19, KoeiUiKit.Ivory, TextAnchor.UpperLeft, "Dialogue");
            speech.resizeTextForBestFit = false;

            FitModalButtons();
            StyleModalActionButtons();

            void SectionHeader(string label)
            {
                var hdr = MapUi.Panel(rows, label, 4, y, 936, 38, new Color(0.12f, 0.18f, 0.28f, 0.90f));
                MapUi.Panel(hdr, "線", 0, 36, 936, 2, KoeiUiKit.GoldLine);
                MapUi.Text(hdr, label, 14, 0, 900, 38, 21, KoeiUiKit.GoldBright, TextAnchor.MiddleLeft, "Titles");
                y += 44;
            }

            void KpiCard(Transform parent, string icon, string label, int value, float x, float top, float w)
            {
                var card = MapUi.Panel(parent, label, x, top, w, 68, KoeiUiKit.IndigoButton);
                KoeiUiKit.AddKoeiCorners(card, 10, 1.8f, KoeiUiKit.GoldLine);
                var image = MapUi.Rect(card, icon, 14, 16, 36, 36).gameObject.AddComponent<RawImage>();
                image.texture = UiKit.Icon(icon);
                image.enabled = image.texture != null;
                image.raycastTarget = false;
                MapUi.Text(card, label, 60, 0, 118, 68, 20, KoeiUiKit.IvoryMuted, TextAnchor.MiddleLeft, "Names");
                Color tone = value > 0 ? KoeiUiKit.Emerald : value < 0 ? KoeiUiKit.Coral : KoeiUiKit.GoldBright;
                MapUi.Text(card, $"{value:+0;−0;0}", 178, 0, w - 194, 68, 28, tone, TextAnchor.MiddleRight, "Numbers");
            }
        }

        private void StyleModalActionButtons()
        {
            if (modalButtons == null) return;
            for (int i = 0; i < modalButtons.childCount; i++)
            {
                var child = modalButtons.GetChild(i) as RectTransform;
                if (child != null) StyleKoeiButton(child, i == modalButtons.childCount - 1);
            }
        }

        /// <summary>High-contrast Koei dark-indigo entry colour: emerald gains, coral losses, ivory neutral.</summary>
        internal static (string icon, Color tone) ReportStyleDark(string line)
        {
            var (icon, lightTone) = ReportStyle(line);
            if (lightTone == Expense) return (icon, KoeiUiKit.Coral);
            if (lightTone == Income) return (icon, KoeiUiKit.Emerald);
            if (line.StartsWith("本月結餘", StringComparison.Ordinal) || line.StartsWith("本旬結餘", StringComparison.Ordinal))
                return (icon, KoeiUiKit.GoldBright);
            return (icon, KoeiUiKit.Ivory);
        }

        /// <summary>Icon and ink colour for one report entry: gains green, costs / losses red, totals dark ink.</summary>
        internal static (string icon, Color tone) ReportStyle(string line)
        {
            string icon = line.Contains("行動力") ? "hud_ap"
                : line.Contains("糧") && !line.Contains("銀") ? "hud_food"
                : line.Contains("聲望") && !line.Contains("銀") ? "hud_rep"
                : line.Contains("突破") || line.Contains("武學") || line.Contains("修練") ? "skill_sword"
                : line.Contains("弟子") || line.Contains("忠誠") ? "hud_disciple"
                : line.Contains("外交") || line.Contains("勢力") || line.Contains("朝貢") || line.Contains("盟") ? "faction_court"
                : line.Contains("堂") || line.Contains("建築") || line.Contains("施工") || line.Contains("工程") ? "skill_construction"
                : line.Contains("專責") ? "skill_farming"
                : line.Contains("傷") || line.Contains("藥") ? "skill_medicine"
                : line.Contains("銀") ? "hud_silver"
                : "act_skill";
            bool loss = line.Contains("−") || System.Text.RegularExpressions.Regex.IsMatch(line, @"-\d") ||
                line.Contains("下降") || line.Contains("短缺") || line.Contains("不敷") || line.Contains("拖欠") ||
                line.Contains("失敗") || line.Contains("維護") || line.Contains("口糧");
            bool gain = !loss && (line.Contains("+") || line.Contains("收入") || line.Contains("上升") || line.Contains("增加") ||
                line.Contains("恢復") || line.Contains("突破") || line.Contains("獲得") || line.Contains("落成") || line.Contains("晉升"));
            Color tone = loss ? Expense : gain ? Income : MapUi.Ink;
            if (line.StartsWith("本月結餘", StringComparison.Ordinal) || line.StartsWith("本旬結餘", StringComparison.Ordinal))
                tone = new Color(.42f, .30f, .12f);
            return (icon, tone);
        }
    }
}
