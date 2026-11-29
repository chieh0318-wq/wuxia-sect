using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        /// <summary>
        /// Koei Nobunaga's Ambition: Shinsei style 事務稟報:
        /// full-body transparent reporting character standee breaking out on the left,
        /// translucent deep-indigo report panel with antique-gold L-corners, spoken line, and dark outcome rows on the right.
        /// </summary>
        internal void ShowActionReport(string heading, string speakerName, string speakerTitle,
            string portraitId, string gender, string spokenLine, string note, IList<string> changes, Action closed)
        {
            ShowModal("", Array.Empty<string>(), new[] { ("收卷", (Action)(() => { CloseModal(force: true); closed?.Invoke(); })) }, dismissible: false);
            Anchor(modalCard, Vector2.one * .5f, Vector2.one * .5f, new(-660, -365), new(660, 365));
            var modalImg = modalCard.GetComponent<Image>();
            modalImg.sprite = null;
            modalImg.color = new Color(0, 0, 0, 0);

            characterDecoration = MapUi.Rect(modalCard, "事務稟報", 0, 0, 1320, 650);
            var page = characterDecoration;

            // ── Right Deep-Indigo Koei Panel ──
            var panel = MapUi.Panel(page, "稟報主框", 384, 18, 916, 616, KoeiUiKit.IndigoDeep);
            KoeiUiKit.AddKoeiCorners(panel, 18, 2.2f, KoeiUiKit.GoldAntique);

            // Top Banner
            var topBar = MapUi.Rect(panel, "稟報標題", 18, 16, 880, 68);
            var topImg = topBar.gameObject.AddComponent<Image>();
            topImg.sprite = KoeiUiKit.HGradient("act_banner", new Color(0.11f, 0.16f, 0.25f, 0.94f), new Color(0.055f, 0.078f, 0.118f, 0.10f));
            topImg.raycastTarget = false;
            MapUi.Panel(topBar, "標題線", 0, 66, 880, 2, KoeiUiKit.GoldLine);

            var seal = MapUi.Panel(topBar, "印", 12, 10, 48, 48, KoeiUiKit.CrimsonSeal);
            KoeiUiKit.AddKoeiCorners(seal, 6, 1.5f, KoeiUiKit.GoldBright);
            MapUi.Text(seal, string.IsNullOrEmpty(heading) ? "報" : heading[0].ToString(), 0, 0, 48, 48, 26,
                KoeiUiKit.GoldBright, TextAnchor.MiddleCenter, "Titles");
            MapUi.Text(topBar, heading + "・稟報", 74, 0, 790, 68, 32, KoeiUiKit.GoldBright, TextAnchor.MiddleLeft, "Titles");

            // Speaker Nameplate + Spoken Line
            var speechWrap = MapUi.Panel(panel, "稟報對話", 18, 98, 880, 198, KoeiUiKit.IndigoButton);
            KoeiUiKit.AddKoeiCorners(speechWrap, 10, 1.6f, KoeiUiKit.GoldLine);
            string titleBadge = string.IsNullOrEmpty(speakerTitle) ? speakerName : $"{speakerName}　・　{speakerTitle}";
            MapUi.Text(speechWrap, titleBadge, 20, 14, 840, 36, 24, KoeiUiKit.GoldBright, TextAnchor.MiddleLeft, "Names");
            MapUi.Panel(speechWrap, "名牌線", 20, 54, 840, 1, KoeiUiKit.GoldLine);

            string speechText = string.IsNullOrWhiteSpace(spokenLine) ? "「此番事務已盡數辦妥，請過目。」" : $"「{spokenLine.Trim('「', '」')}」";
            var speech = MapUi.Text(speechWrap, speechText, 20, 64, 840, 82, 22, KoeiUiKit.Ivory, TextAnchor.UpperLeft, "Dialogue");
            speech.resizeTextForBestFit = false;

            if (!string.IsNullOrWhiteSpace(note))
            {
                var noteLabel = MapUi.Text(speechWrap, note.Trim(), 20, 148, 840, 42, 18, KoeiUiKit.GoldBright, TextAnchor.MiddleLeft);
                noteLabel.resizeTextForBestFit = false;
            }

            // Compact Dark-Indigo Outcome Rows
            var detailWrap = MapUi.Panel(panel, "明細區", 18, 310, 880, 286, new Color(0.035f, 0.050f, 0.080f, 0.65f));
            KoeiUiKit.AddKoeiCorners(detailWrap, 10, 1.5f, KoeiUiKit.GoldLine);
            var viewport = MapUi.Panel(detailWrap, "明細捲動", 8, 8, 864, 270, new Color(0, 0, 0, 0));
            viewport.gameObject.AddComponent<RectMask2D>();
            var rows = MapUi.Rect(viewport, "條目", 0, 0, 848, 0);
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = rows;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 45;

            float y = 4;
            int idx = 0;
            if (changes != null && changes.Count > 0)
            {
                foreach (string entry in changes)
                {
                    if (string.IsNullOrWhiteSpace(entry)) continue;
                    var (icon, tone) = ReportStyleDark(entry);
                    var row = MapUi.Panel(rows, "項", 4, y, 840, 42,
                        idx++ % 2 == 0 ? KoeiUiKit.IndigoRowAlt : new Color(0, 0, 0, 0));
                    var mark = MapUi.Rect(row, icon, 12, 7, 28, 28).gameObject.AddComponent<RawImage>();
                    mark.texture = UiKit.Icon(icon);
                    mark.enabled = mark.texture != null;
                    mark.raycastTarget = false;
                    var txt = MapUi.Text(row, entry.Replace(' ', ' '), 52, 0, 778, 42, 20, tone, TextAnchor.MiddleLeft);
                    txt.resizeTextForBestFit = false;
                    y += 45;
                }
            }
            else
            {
                MapUi.Text(rows, "此番事務已妥善入冊。", 16, 12, 810, 40, 20, KoeiUiKit.Ivory, TextAnchor.MiddleLeft);
                y = 56;
            }
            rows.sizeDelta = new Vector2(848, y + 8);

            // ── Left Breakout Full-Body Transparent Standee ──
            var standeeTex = KoeiUiKit.ResolveStandeeOrPortrait(portraitId, gender);
            var standeeBox = MapUi.Rect(page, "稟報立繪", -24, -10, 436, 670);
            var standeeImg = standeeBox.gameObject.AddComponent<RawImage>();
            standeeImg.texture = standeeTex;
            standeeImg.raycastTarget = false;
            if (standeeTex != null && standeeTex.height > 0)
            {
                var fitter = standeeBox.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                fitter.aspectRatio = (float)standeeTex.width / standeeTex.height;
            }

            FitModalButtons();
            StyleModalActionButtons();
        }
    }
}
