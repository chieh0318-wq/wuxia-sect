using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    /// <summary>One spoken line in a realm scene. side: "left" (our side), "right" (the other party) or "narrator".</summary>
    internal sealed class SceneLine
    {
        public string name, subtitle, text, side = "narrator";
        public Texture2D figure;
    }

    /// <summary>One answer card: label, flavour, tags (attribute / odds / cost) and the 「影響」 line.</summary>
    internal sealed class SceneChoice
    {
        public string label, desc, tags, impact, icon;
        public Action run;
        public string block;
    }

    /// <summary>
    /// v1124 C15–C18 scene stage: a full-screen page on the sect canvas with a painted background, large half-body
    /// standees on the left (our side) and right (the other party), a wide dialogue box with a name plate, answer cards
    /// that carry an 「影響」 line, and a reward page. Used by 山道巡訪, 秘境探尋, the fixed 寶物秘境, 山門演武 and 堂口.
    /// Layout is in the sect canvas' 1920×1080 reference space; P2 restyles it with the A3 dialogue kit.
    /// </summary>
    internal sealed class SceneStage
    {
        private const float W = 1920, H = 1080;
        private readonly RectTransform root;
        private RectTransform page;
        private RawImage backdropImage;
        private string title, subtitle, sceneId;
        private SceneLine left, right;

        internal bool IsOpen => root.gameObject.activeSelf;
        internal RectTransform Page => page;

        internal SceneStage(Canvas canvas)
        {
            root = MapUi.Rect(canvas.transform, "Realm scene", 0, 0, 0, 0);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.gameObject.AddComponent<Image>().color = Color.black;
            root.gameObject.SetActive(false);
        }

        /// <summary>Starts a scene: header text, background id (realms.json scenes) and the two standing figures.</summary>
        internal void Begin(string title, string subtitle, string scene, SceneLine leftFigure = null, SceneLine rightFigure = null)
        {
            this.title = title;
            this.subtitle = subtitle;
            sceneId = scene;
            left = leftFigure;
            right = rightFigure;
        }

        internal void SetFigures(SceneLine leftFigure, SceneLine rightFigure)
        {
            left = leftFigure;
            right = rightFigure;
        }

        internal void Hide() => root.gameObject.SetActive(false);

        internal void Close()
        {
            MapUi.Clear(root);
            page = null;
            root.gameObject.SetActive(false);
        }

        /// <summary>A fresh page: background, header; figures drawn with the speaking side lit.</summary>
        internal RectTransform NewPage(string speakingSide = null, bool figures = true)
        {
            MapUi.Clear(root);
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            page = MapUi.Rect(root, "Scene page", 0, 0, W, H);
            page.anchorMin = page.anchorMax = page.pivot = new Vector2(.5f, .5f);
            page.anchoredPosition = Vector2.zero;
            var backdrop = MapUi.Rect(page, "場景背景", 0, 0, W, H).gameObject.AddComponent<RawImage>();
            backdropImage = backdrop;
            var texture = RealmContent.Background(sceneId);
            backdrop.texture = texture;
            backdrop.raycastTarget = true;
            if (texture != null)
            {
                float crop = W * texture.height / (H * texture.width);
                backdrop.uvRect = crop <= 1 ? new Rect((1 - crop) / 2, 0, crop, 1) : new Rect(0, (1 - 1 / crop) / 2, 1, 1 / crop);
                backdrop.color = new Color(.80f, .78f, .74f);
            }
            else
                backdrop.color = new Color(.16f, .18f, .17f);
            var head = MapUi.Kit(page, "刊首", 0, 0, W, 86, "Wood");
            MapUi.Text(head, title ?? "", 36, 0, 1100, 86, 40, MapUi.Paper, TextAnchor.MiddleLeft, "Titles");
            MapUi.Text(head, subtitle ?? "", 1100, 0, 784, 86, 24, MapUi.Gold, TextAnchor.MiddleRight);
            if (figures && !RealmContent.Scene(sceneId).paintedCast)
            {
                Figure(left, false, speakingSide == null || speakingSide == "left");
                Figure(right, true, speakingSide == null || speakingSide == "right");
            }
            return page;
        }

        private void Figure(SceneLine who, bool onRight, bool lit)
        {
            if (who?.figure == null) return;
            var texture = who.figure;
            float boxW = 560, boxH = 860;
            float scale = Mathf.Min(boxW / texture.width, boxH / texture.height);
            float w = texture.width * scale, h = texture.height * scale;
            float x = onRight ? W - 40 - w : 40;
            var image = MapUi.Rect(page, onRight ? "右側立繪" : "左側立繪", x, H - 70 - h, w, h).gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            // Figures face the centre of the stage.
            bool faceRight = !onRight;
            if (CharacterFactory.FlipStandee(texture, faceRight))
                image.uvRect = new Rect(1, 0, -1, 1);
            image.color = lit ? Color.white : new Color(.48f, .46f, .44f);
        }

        /// <summary>Plays lines one by one (click the box or 繼續), then runs next.</summary>
        internal void Say(IList<SceneLine> lines, Action next, string lastLabel = "繼續")
        {
            var queue = (lines ?? Array.Empty<SceneLine>()).Where(line => line != null && !string.IsNullOrWhiteSpace(line.text)).ToList();
            void Draw(int index)
            {
                if (index >= queue.Count) { next?.Invoke(); return; }
                var line = queue[index];
                // A speaker that brings its own figure takes over that side of the stage.
                if (line.figure != null && line.side == "right") right = line;
                else if (line.figure != null && line.side == "left") left = line;
                NewPage(line.side);
                DialogueBox(line);
                var advance = MapUi.Button(page, index + 1 < queue.Count ? "繼續" : lastLabel, 1640, 990, 240, 64, () => Draw(index + 1),
                    MapUi.Red, 26);
                advance.name = "場景繼續";
            }
            Draw(0);
        }

        private void DialogueBox(SceneLine line, float y = 708, float height = 268)
        {
            var paper = MapUi.Kit(page, "對白", 300, y, 1320, height, "Lacquer");
            // v1126c PC3 #5 / #25: every speaker, 旁白 included, gets the shared compact plate and upright 32 px body.
            bool narrator = line.side == "narrator" || string.IsNullOrEmpty(line.name);
            string name = narrator ? "旁白" : line.name;
            string subtitle = narrator ? null : line.subtitle;
            float plateWidth = DialogueStyle.PlateWidth(name, subtitle);
            DialogueStyle.MapPlate(page, name, line.side == "right" && !narrator ? 1590 - plateWidth : 330,
                y - DialogueStyle.PlateLift, subtitle);
            float top = string.IsNullOrEmpty(subtitle) ? 44 : 60;
            var text = MapUi.Text(paper, DialogueStyle.Clean(line.text), 44, top, 1232, height - top - 16, DialogueStyle.BodySize,
                MapUi.Paper, TextAnchor.UpperLeft, DialogueStyle.BodyFont);
            text.lineSpacing = 1.1f;
            text.fontStyle = FontStyle.Normal;
        }

        /// <summary>
        /// The prompt stays in the dialogue box; answer cards stack in the middle, each with its tags and a 「影響」 line.
        /// notes are short status lines (score, injury) shown above the cards.
        /// </summary>
        internal void Choose(SceneLine prompt, IList<string> notes, IList<SceneChoice> choices, string leaveLabel, Action leave,
            IList<RealmRouteNode> routeNodes = null, int prevStage = -1,
            string extraBtnLabel = null, Action extraBtnRun = null)
        {
            NewPage(prompt?.side);
            int count = choices?.Count ?? 0;
            bool hasRoute = routeNodes != null && routeNodes.Count > 0;
            float cardH = count > 3 ? (hasRoute ? 102 : 118) : (hasRoute ? 120 : 138), gap = 12;
            float top = 104;
            float choiceX = RealmContent.Scene(sceneId).paintedCast ? 40 : 600;
            if (notes != null && notes.Count > 0)
            {
                string noteText = string.Join("　", notes);
                int lines = Mathf.Clamp(Mathf.CeilToInt(noteText.Length / 36f), 1, 3);
                float stripH = lines == 1 ? 44f : 22f + lines * 24f;
                var strip = MapUi.Kit(page, "狀態", choiceX, top, 720, stripH, "Wood", false);
                var status = MapUi.Text(strip, noteText, 16, 6, 688, stripH - 12, lines > 1 ? 18 : 21, MapUi.Gold, TextAnchor.MiddleCenter);
                status.horizontalOverflow = HorizontalWrapMode.Wrap;
                status.verticalOverflow = VerticalWrapMode.Truncate;
                status.resizeTextForBestFit = true;
                status.resizeTextMinSize = 13;
                status.resizeTextMaxSize = lines > 1 ? 18 : 21;
                top += stripH + 8f;
                if (stripH > 44f)
                    cardH = Mathf.Min(cardH, Mathf.Max(88f, (692f - top - (hasRoute ? 96f : 0f)) / Mathf.Max(1, count) - gap));
            }

            RectTransform partyMarker = null;
            float prevMarkerX = 0f, curMarkerX = 0f;
            int currentIdx = -1;
            if (hasRoute)
            {
                var routeBar = MapUi.Rect(page, "秘境路線圖", choiceX, top, 720, 88);
                var rbBg = routeBar.gameObject.AddComponent<Image>();
                rbBg.color = KoeiUiKit.IndigoDeep;
                rbBg.raycastTarget = false;
                KoeiUiKit.AddKoeiCorners(routeBar, 10, 1.5f, KoeiUiKit.GoldAntique);

                int n = routeNodes.Count;
                float padX = 52f;
                float span = n > 1 ? (720f - padX * 2f) / (n - 1) : 0f;
                float nodeY = 40f;
                for (int i = 0; i < n; i++)
                {
                    float nx = n == 1 ? 360f : padX + i * span;
                    var node = routeNodes[i];
                    if (node.Current) { currentIdx = i; curMarkerX = nx; }
                    if (i == prevStage) prevMarkerX = nx;

                    if (i < n - 1)
                    {
                        float nextX = padX + (i + 1) * span;
                        var seg = MapUi.Rect(routeBar, "連線", nx, nodeY - 2f, nextX - nx, 4f);
                        var segImg = seg.gameObject.AddComponent<Image>();
                        segImg.color = node.Completed ? KoeiUiKit.GoldAntique : new Color(0.28f, 0.34f, 0.45f, 0.85f);
                        segImg.raycastTarget = false;
                    }
                }

                for (int i = 0; i < n; i++)
                {
                    float nx = n == 1 ? 360f : padX + i * span;
                    var node = routeNodes[i];
                    float sz = node.Current ? 50f : 42f;
                    var cell = MapUi.Rect(routeBar, "節點_" + i, nx - sz * 0.5f, nodeY - sz * 0.5f, sz, sz);
                    var cImg = cell.gameObject.AddComponent<Image>();
                    cImg.color = node.IsBoss ? KoeiUiKit.CrimsonMid
                        : node.Current ? KoeiUiKit.IndigoButton
                        : node.IsMystery ? new Color(0.20f, 0.14f, 0.30f, 0.94f)
                        : node.Completed ? new Color(0.16f, 0.23f, 0.30f, 0.92f)
                        : new Color(0.08f, 0.11f, 0.17f, 0.90f);
                    cImg.raycastTarget = false;
                    KoeiUiKit.AddKoeiCorners(cell, node.Current ? 8 : 6, node.Current ? 1.8f : 1.2f,
                        node.Current ? KoeiUiKit.GoldBright : node.Completed ? KoeiUiKit.GoldAntique : KoeiUiKit.GoldLine);

                    if (node.IsMystery)
                    {
                        var q = MapUi.Text(cell, "?", 0, 0, sz, sz, 24, KoeiUiKit.GoldBright, TextAnchor.MiddleCenter);
                        q.fontStyle = FontStyle.Bold;
                    }
                    else
                    {
                        var icTex = UiKit.Icon(node.Icon ?? "realm_explore");
                        if (icTex != null)
                        {
                            var ic = MapUi.Rect(cell, "Icon", 6, 6, sz - 12, sz - 12).gameObject.AddComponent<RawImage>();
                            ic.texture = icTex;
                            ic.color = node.Completed ? new Color(0.75f, 0.82f, 0.78f, 0.90f) : Color.white;
                            ic.raycastTarget = false;
                        }
                    }

                    if (node.Completed)
                    {
                        var chk = MapUi.Text(cell, "✓", sz - 16, 0, 16, 16, 14, KoeiUiKit.Emerald, TextAnchor.UpperRight);
                        chk.fontStyle = FontStyle.Bold;
                    }

                    var lbl = MapUi.Text(routeBar, node.Label ?? "", nx - 36f, nodeY + sz * 0.5f + 1f, 72f, 20f, 13,
                        node.Current ? KoeiUiKit.GoldBright : node.Completed ? KoeiUiKit.Emerald : KoeiUiKit.IvoryMuted,
                        TextAnchor.UpperCenter);
                    lbl.resizeTextForBestFit = true;
                    lbl.resizeTextMinSize = 11;
                    lbl.resizeTextMaxSize = 13;
                }

                if (currentIdx >= 0)
                {
                    partyMarker = MapUi.Rect(routeBar, "隊伍標記", curMarkerX - 12f, 2f, 24f, 16f);
                    var pt = MapUi.Text(partyMarker, "▼", 0, 0, 24f, 16f, 15, KoeiUiKit.GoldBright, TextAnchor.MiddleCenter);
                    pt.fontStyle = FontStyle.Bold;
                }

                top += 96f;
            }

            var cardHeights = new float[count];
            float totalCardsH = 0f;
            for (int i = 0; i < count; i++)
            {
                var c = choices[i];
                float h = cardH;
                if (!string.IsNullOrEmpty(c.impact) && (c.impact.Contains("敗：") || c.impact.Length > 38))
                    h += 22f;
                cardHeights[i] = h;
                totalCardsH += h + (i > 0 ? gap : 0f);
            }
            float maxStackH = Math.Max(220f, 820f - top);
            if (totalCardsH > maxStackH && count > 0)
            {
                float ratio = (maxStackH - gap * (count - 1)) / Math.Max(1f, totalCardsH - gap * (count - 1));
                totalCardsH = 0f;
                for (int i = 0; i < count; i++)
                {
                    cardHeights[i] = Math.Max(84f, cardHeights[i] * ratio);
                    totalCardsH += cardHeights[i] + (i > 0 ? gap : 0f);
                }
            }

            var cardsHost = MapUi.Rect(page, "選項容器", choiceX, top, 720, totalCardsH);
            var cardsCg = cardsHost.gameObject.AddComponent<CanvasGroup>();
            float curY = 0f;
            for (int i = 0; i < count; i++)
            {
                var choice = choices[i];
                float h = cardHeights[i];
                var button = MapUi.Button(cardsHost, "", 0, curY, 720, h, () => choice.run?.Invoke(),
                    i == 0 ? MapUi.Red : null);
                curY += h + gap;
                button.name = "場景選項:" + choice.label;
                button.interactable = string.IsNullOrEmpty(choice.block) && choice.run != null;
                float x = 20;
                var icon = UiKit.Icon(choice.icon ?? "realm_explore");
                if (icon != null)
                {
                    var image = MapUi.Rect(button.transform, "icon", 18, 18, 56, 56).gameObject.AddComponent<RawImage>();
                    image.texture = icon;
                    image.raycastTarget = false;
                    x = 86;
                }
                MapUi.Text(button.transform, choice.label, x, 6, 700 - x, 40, 28, MapUi.Paper, TextAnchor.MiddleLeft, "Names");
                string detail = string.Join("　", new[] { choice.desc, choice.tags, choice.block }.Where(part => !string.IsNullOrEmpty(part)));
                var detailText = MapUi.Text(button.transform, detail, x, 42, 700 - x, 32, 18, MapUi.Gold);
                detailText.resizeTextForBestFit = true;
                detailText.resizeTextMinSize = 14;
                detailText.resizeTextMaxSize = 18;
                detailText.verticalOverflow = VerticalWrapMode.Truncate;
                if (!string.IsNullOrEmpty(choice.impact))
                {
                    // Keep signed numbers glued to their labels and place 敗： on its own line when paired with 勝：.
                    string impact = choice.impact
                        .Replace(" +", "\u00A0+").Replace(" -", "\u00A0-").Replace(" −", "\u00A0−").Replace(" ×", "\u00A0×")
                        .Replace("　敗：", "\n敗：");
                    var impactLabel = MapUi.Text(button.transform, "影響：" + impact, x, 72, 700 - x, h - 74, 18,
                        new Color(.80f, .93f, .82f), TextAnchor.UpperLeft);
                    impactLabel.resizeTextForBestFit = true;
                    impactLabel.resizeTextMinSize = 12;
                    impactLabel.resizeTextMaxSize = 18;
                    impactLabel.verticalOverflow = VerticalWrapMode.Truncate;
                }
            }

            if (hasRoute && prevStage >= 0 && currentIdx > prevStage && prevStage < routeNodes.Count)
            {
                var anim = page.gameObject.AddComponent<RealmStepAnim>();
                anim.Init(backdropImage != null ? backdropImage.rectTransform : null, partyMarker, prevMarkerX, curMarkerX,
                    cardsHost, cardsCg, choiceX, top);
            }

            if (prompt != null)
                DialogueBox(prompt, 760, 216);
            if (extraBtnLabel != null)
            {
                var restBtn = MapUi.Button(page, extraBtnLabel, 1468, 100, 220, 42,
                    () => extraBtnRun?.Invoke(), extraBtnRun != null ? new Color(0.14f, 0.36f, 0.28f, 0.96f) : MapUi.Wood, 19);
                restBtn.name = "秘境調息修整";
                restBtn.interactable = extraBtnRun != null;
            }
            if (leave != null)
                MapUi.Button(page, leaveLabel ?? "撤出秘境", 1700, 100, 180, 42,
                    () => ConfirmWithdraw(leave), MapUi.Wood, 20).name = "場景離開";
        }

        internal void ConfirmWithdraw(Action leave)
        {
            if (!page.TryGetComponent<CanvasGroup>(out var input))
                input = page.gameObject.AddComponent<CanvasGroup>();
            if (!input.interactable) return;
            input.interactable = false;
            var overlay = MapUi.Panel(page, "撤出確認", 0, 0, W, H, new Color(0, 0, 0, .55f));
            overlay.gameObject.AddComponent<CanvasGroup>().ignoreParentGroups = true;
            var card = MapUi.Kit(overlay, "確認", 700, 420, 520, 220, "Lacquer");
            MapUi.Text(card, "確定撤出？", 20, 20, 480, 82, 36, MapUi.Paper, TextAnchor.MiddleCenter, "Titles");

            void Dismiss()
            {
                overlay.gameObject.SetActive(false);
                input.interactable = true;
                if (Application.isPlaying) UnityEngine.Object.Destroy(overlay.gameObject);
                else UnityEngine.Object.DestroyImmediate(overlay.gameObject);
            }

            MapUi.Button(card, "取消", 50, 136, 192, 56, Dismiss);
            MapUi.Button(card, "確定撤出", 278, 136, 192, 56, () =>
            {
                Dismiss();
                leave();
            }, MapUi.Red);
        }

        /// <summary>Outcome / reward page: icon rows for what was gained, the log of what happened, and up to two buttons.</summary>
        internal void Result(string heading, IList<(string icon, string text)> rows, IList<string> log,
            string label, Action next, string label2 = null, Action next2 = null)
        {
            NewPage(null, figures: false);
            var sheet = MapUi.Docket(page, "結果", 360, 110, 1200, 860);
            MapUi.Text(sheet, heading, 40, 26, 1120, 60, 38, MapUi.Red, TextAnchor.MiddleCenter, "Titles");
            float y = 100;
            if (rows != null && rows.Count > 0)
            {
                MapUi.Text(sheet, "—— 所得 ——", 40, y, 1120, 34, 22, MapUi.Jade, TextAnchor.MiddleCenter);
                y += 40;
                foreach (var (iconName, text) in rows.Take(9))
                {
                    var icon = UiKit.Icon(iconName);
                    if (icon != null)
                    {
                        var image = MapUi.Rect(sheet, "icon", 120, y, 42, 42).gameObject.AddComponent<RawImage>();
                        image.texture = icon;
                        image.raycastTarget = false;
                    }
                    MapUi.Text(sheet, text, 176, y, 920, 42, 25, MapUi.Ink);
                    y += 48;
                }
                y += 8;
            }
            if (log != null && log.Count > 0)
            {
                var body = MapUi.Text(sheet, string.Join("\n", log), 80, y, 1040, 760 - y - 10, 22, new Color(.30f, .26f, .21f),
                    TextAnchor.UpperLeft, "Narration");
                body.resizeTextForBestFit = true;
                body.resizeTextMinSize = 16;
                body.resizeTextMaxSize = 22;
                body.verticalOverflow = VerticalWrapMode.Truncate;
            }
            if (label2 != null)
                MapUi.Button(page, label2, 1160, 990, 240, 64, next2, null, 24).name = "結果次選";
            MapUi.Button(page, label, 1420, 990, 240, 64, next, MapUi.Red, 26).name = "結果確定";
        }

        /// <summary>Icon name for a reward effect line.</summary>
        internal static string RewardIcon(GameEffect effect) => effect?.key switch
        {
            "silver" => "hud_silver", "food" => "hud_food", "reputation" => "hud_rep",
            "art" => (MartialArts.Find(effect.@ref)?.category) switch
            {
                "sword" => "item_manual_sword", "neigong" => "item_manual_qi", var c when !string.IsNullOrEmpty(c) => UiKit.SkillIcon(c),
                _ => "item_manual_sword"
            },
            "gear" => UiKit.SlotIcon(effect.@ref),
            "item" => effect.@ref == "item_jiuzhuan" ? "item_pill_hp" : "act_item",
            "cap" or "rank" or "progress" => "item_manual_qi",
            "relation" or "charRelation" => "hud_disciple",
            "str" => "attr_str", "agi" => "attr_agi", "con" => "attr_con", "qi" => "attr_qi", "wit" => "attr_wit",
            "cha" => "attr_cha", "luk" => "attr_luk",
            "injury" => "act_defend",
            _ => "act_item"
        };
    }

    internal sealed class RealmStepAnim : MonoBehaviour
    {
        private RectTransform backdrop, marker, cards;
        private CanvasGroup cardsCg;
        private float startX, endX, cardsX, cardsY, elapsed;
        private const float Duration = 0.42f;

        internal void Init(RectTransform backdrop, RectTransform marker, float startX, float endX,
            RectTransform cards, CanvasGroup cardsCg, float cardsX, float cardsY)
        {
            this.backdrop = backdrop;
            this.marker = marker;
            this.startX = startX;
            this.endX = endX;
            this.cards = cards;
            this.cardsCg = cardsCg;
            this.cardsX = cardsX;
            this.cardsY = cardsY;
            if (marker != null) marker.anchoredPosition = new Vector2(startX - 12f, marker.anchoredPosition.y);
            if (cardsCg != null) cardsCg.alpha = 0.35f;
        }

        private void Update()
        {
            elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float t = Mathf.Clamp01(elapsed / Duration);
            float ease = 1f - Mathf.Pow(1f - t, 3f);

            if (backdrop != null)
            {
                float scale = Mathf.Lerp(1f, 1.045f, ease);
                float bob = Mathf.Sin(t * Mathf.PI) * 10f;
                backdrop.localScale = new Vector3(scale, scale, 1f);
                backdrop.anchoredPosition = new Vector2(0f, bob);
            }
            if (marker != null)
            {
                float x = Mathf.Lerp(startX, endX, ease) - 12f;
                marker.anchoredPosition = new Vector2(x, marker.anchoredPosition.y);
            }
            if (cards != null)
            {
                cards.anchoredPosition = new Vector2(cardsX + Mathf.Lerp(32f, 0f, ease), -cardsY);
                if (cardsCg != null) cardsCg.alpha = Mathf.Lerp(0.35f, 1f, ease);
            }
            if (t >= 1f) enabled = false;
        }
    }

    public sealed partial class SectUI
    {
        private SceneStage sceneStage;
        /// <summary>v1124 C15–C18: the shared realm / sparring / hall scene page (created on first use).</summary>
        internal SceneStage Scene => sceneStage ??= new SceneStage(Canvas);
        internal bool SceneOpen => sceneStage != null && sceneStage.IsOpen;
    }
}
