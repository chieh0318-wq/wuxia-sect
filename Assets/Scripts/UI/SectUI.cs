using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        private static readonly Color ButtonColor = new Color(0.43f, 0.20f, 0.15f, 1f);
        private static readonly Color Ink = new Color(.15f, .105f, .075f);
        private readonly RectTransform canvas;
        private readonly RectTransform labels;
        private readonly RectTransform commandList;
        private readonly RectTransform details;
        private readonly RectTransform detailsList;
        private readonly RectTransform modal;
        private readonly RectTransform modalList;
        private readonly RectTransform modalCard;
        private readonly RectTransform dialogue;
        private readonly Text dialogueText;
        private readonly Text speakerName;
        private readonly Text date;
        private readonly Text sectTitleLabel;
        private readonly Text sectScaleBadge;
        private readonly Text strongholdLabel;
        internal Action OnStrongholdSwitchClicked;
        private readonly RawImage heroCrestPortrait;
        private readonly RawImage apArcRing;
        private readonly Text[] resourceLabels = new Text[5];
        private RectTransform titleScreen;
        private readonly Text apDisplay;
        private readonly ApHud apHud;
        private readonly RawImage dialoguePortrait;
        private Action inspectDisciple;
        private string lastMessage;
        private readonly Font font;
        private readonly List<(Transform target, Vector3 offset, RectTransform tag, bool building)> worldLabels = new();
        private readonly List<Rect> visibleTags = new();

        public bool ModalOpen => modal.gameObject.activeSelf;
        public bool DialogueOpen => dialogue.gameObject.activeSelf;

        public SectUI(Action endMonth)
        {
            var screen = new GameObject("Sect UI", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            screen.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            screen.GetComponent<Canvas>().sortingOrder = 40;
            var scaler = screen.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvas = (RectTransform)screen.transform;
            font = Resources.Load<Font>("Fonts/Interface")
                ?? Font.CreateDynamicFontFromOSFont(new[] { "Noto Serif TC", "PMingLiU", "Microsoft JhengHei" }, 24)
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            labels = Rect("World labels", canvas);
            Fill(labels);

            // ── Koei Shinsei Top-Left: Floating Gradient Ink Ribbon + Circular Hero Portrait Crest ──
            var topLeft = Rect("Top left crest", canvas);
            Anchor(topLeft, new(0, 1), new(0, 1), new(0, -106), new(560, 0));
            var ribbon = Rect("Crest ribbon", topLeft);
            Anchor(ribbon, new(0, 0), new(1, 1), new(0, 6), new(0, 0));
            var ribbonImg = ribbon.gameObject.AddComponent<Image>();
            ribbonImg.sprite = KoeiUiKit.HGradient("crest_ribbon", KoeiUiKit.IndigoDeep, new Color(0.055f, 0.078f, 0.118f, 0f));
            ribbonImg.raycastTarget = false;
            var ribbonRule = Rect("Crest gold line", topLeft);
            Anchor(ribbonRule, new(0, 0), new(0.86f, 0), new(96, 6), new(0, 8));
            var ribbonRuleImg = ribbonRule.gameObject.AddComponent<Image>();
            ribbonRuleImg.sprite = KoeiUiKit.HGradient("crest_line", KoeiUiKit.GoldAntique, new Color(0.788f, 0.643f, 0.353f, 0f));
            ribbonRuleImg.raycastTarget = false;

            var crestRing = Rect("Hero crest ring", topLeft);
            Anchor(crestRing, new(0, 1), new(0, 1), new(18, -104), new(110, -12));
            var ringImg = crestRing.gameObject.AddComponent<Image>();
            ringImg.sprite = KoeiUiKit.CirclePlate("hero_crest_plate", 128, KoeiUiKit.IndigoButton, KoeiUiKit.IndigoDeep, KoeiUiKit.GoldAntique, 5f);
            ringImg.raycastTarget = false;

            var crestMaskObj = Rect("Hero crest mask", crestRing);
            Anchor(crestMaskObj, Vector2.zero, Vector2.one, new(6, 6), new(-6, -6));
            var maskImg = crestMaskObj.gameObject.AddComponent<Image>();
            maskImg.sprite = KoeiUiKit.CircleMask(128);
            maskImg.raycastTarget = false;
            var mask = crestMaskObj.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            var crestPortRect = Rect("Hero portrait", crestMaskObj);
            Anchor(crestPortRect, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            heroCrestPortrait = crestPortRect.gameObject.AddComponent<RawImage>();
            heroCrestPortrait.uvRect = new Rect(0.16f, 0.44f, 0.68f, 0.52f);
            heroCrestPortrait.raycastTarget = false;

            sectTitleLabel = Label(topLeft, "崤山劍門", 30, TextAnchor.MiddleLeft);
            sectTitleLabel.font = UiKit.Font("Titles", font);
            sectTitleLabel.color = KoeiUiKit.GoldBright;
            sectTitleLabel.fontStyle = FontStyle.Bold;
            Anchor(sectTitleLabel.rectTransform, new(0, 1), new(0, 1), new(126, -54), new(360, -12));

            var scalePill = Rect("Scale badge", topLeft);
            Anchor(scalePill, new(0, 1), new(0, 1), new(288, -48), new(412, -18));
            var scaleImg = scalePill.gameObject.AddComponent<Image>();
            scaleImg.color = new Color(0.14f, 0.20f, 0.30f, 0.88f);
            scaleImg.raycastTarget = false;
            KoeiUiKit.AddKoeiCorners(scalePill, 7, 1.5f, KoeiUiKit.GoldAntique);
            sectScaleBadge = Label(scalePill, "初創山門", 17, TextAnchor.MiddleCenter);
            sectScaleBadge.font = UiKit.Font("Names", font);
            sectScaleBadge.color = KoeiUiKit.Ivory;
            Fill(sectScaleBadge.rectTransform, 2);

            date = Label(topLeft, "", 21, TextAnchor.MiddleLeft);
            date.color = KoeiUiKit.Ivory;
            date.font = UiKit.Font("Names", font);
            Anchor(date.rectTransform, new(0, 1), new(0, 1), new(126, -90), new(284, -56));

            var shPill = Rect("Stronghold pill", topLeft);
            Anchor(shPill, new(0, 1), new(0, 1), new(288, -89), new(504, -57));
            var shImg = shPill.gameObject.AddComponent<Image>();
            shImg.color = new Color(0.16f, 0.22f, 0.34f, 0.92f);
            KoeiUiKit.AddKoeiCorners(shPill, 7, 1.5f, KoeiUiKit.GoldAntique);
            var shBtn = shPill.gameObject.AddComponent<Button>();
            shBtn.targetGraphic = shImg;
            shBtn.onClick.AddListener(() => { UiSfx.Play("click"); OnStrongholdSwitchClicked?.Invoke(); });
            strongholdLabel = Label(shPill, "所在：總舵", 16, TextAnchor.MiddleCenter);
            strongholdLabel.font = UiKit.Font("Names", font);
            strongholdLabel.color = KoeiUiKit.GoldBright;
            strongholdLabel.resizeTextForBestFit = true;
            strongholdLabel.resizeTextMinSize = 12;
            strongholdLabel.resizeTextMaxSize = 16;
            Fill(strongholdLabel.rectTransform, 4);

            // ── Koei Shinsei Top-Center: Frameless Deep-Indigo Resource Strip (5 resources incl. Materials) ──
            var counters = Rect("門派資源", canvas);
            Anchor(counters, new(0.5f, 1), new(0.5f, 1), new(-440, -80), new(440, -14));
            var countersBg = counters.gameObject.AddComponent<Image>();
            countersBg.color = KoeiUiKit.IndigoDeep;
            countersBg.raycastTarget = false;
            KoeiUiKit.AddKoeiCorners(counters, 14, 2f, KoeiUiKit.GoldAntique);

            string[] icons = { "Silver", "Food", "Materials", "Reputation", "Disciples" };
            for (int index = 0; index < icons.Length; index++)
            {
                var cell = Rect(icons[index], counters);
                Anchor(cell, new(index * .20f, 0), new((index + 1) * .20f, 1), new(5, 6), new(-5, -6));
                var cellHit = cell.gameObject.AddComponent<Image>();
                cellHit.color = new Color(0.12f, 0.17f, 0.25f, 0.38f);
                HudIcon(cell, icons[index], 8);
                var value = Label(cell, "", 19, TextAnchor.MiddleLeft);
                value.color = KoeiUiKit.Ivory;
                value.font = UiKit.Font("Numbers", font);
                value.supportRichText = true;
                value.resizeTextMinSize = 15;
                Anchor(value.rectTransform, Vector2.zero, Vector2.one, new(48, 0), new(-4, 0));
                resourceLabels[index] = value;
                BindResourceBreakdown(cell, index);
            }

            // ── Koei Shinsei Top-Right: Circular Crimson-Gold Turn Dial + Live Golden AP Arc Ring ──
            var dialRoot = Rect("Turn dial", canvas);
            Anchor(dialRoot, new(1, 1), new(1, 1), new(-174, -170), new(-16, -12));
            var arcObj = Rect("AP arc ring", dialRoot);
            Anchor(arcObj, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            apArcRing = arcObj.gameObject.AddComponent<RawImage>();
            apArcRing.texture = KoeiUiKit.ApArcRing(4, 4);
            apArcRing.raycastTarget = false;

            var end = Rect("結束本旬", dialRoot);
            Anchor(end, Vector2.zero, Vector2.one, new(14, 14), new(-14, -14));
            var endImg = end.gameObject.AddComponent<Image>();
            endImg.sprite = KoeiUiKit.CirclePlate("turn_dial_plate", 160, KoeiUiKit.CrimsonMid, KoeiUiKit.CrimsonDeep, KoeiUiKit.GoldAntique, 4.5f);
            var endBtn = end.gameObject.AddComponent<Button>();
            endBtn.targetGraphic = endImg;
            endBtn.onClick.AddListener(() => endMonth?.Invoke());
            targets["end_month"] = end;

            var endMain = Label(end, "結束本旬", 25, TextAnchor.MiddleCenter);
            endMain.font = UiKit.Font("Titles", font);
            endMain.color = KoeiUiKit.GoldBright;
            endMain.fontStyle = FontStyle.Bold;
            Anchor(endMain.rectTransform, new(0, 0.5f), new(1, 0.5f), new(6, 2), new(-6, 38));

            var endSub = Label(end, "過 10 日", 17, TextAnchor.MiddleCenter);
            endSub.font = UiKit.Font("Names", font);
            endSub.color = KoeiUiKit.Ivory;
            Anchor(endSub.rectTransform, new(0, 0.5f), new(1, 0.5f), new(6, -24), new(-6, 2));

            // Compact AP status plaque tucked beside the dial (preserves ApHud & hover breakdown)
            var ap = Rect("行動力", canvas);
            Anchor(ap, new(1, 1), new(1, 1), new(-384, -80), new(-184, -14));
            var apBg = ap.gameObject.AddComponent<Image>();
            apBg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(ap, 12, 1.8f, KoeiUiKit.GoldAntique);
            AddCardIcon(ap, "hud_ap", 10, 26);
            apDisplay = Label(ap, "", 20, TextAnchor.MiddleLeft);
            apDisplay.font = UiKit.Font("Names", font);
            apDisplay.color = KoeiUiKit.GoldBright;
            Anchor(apDisplay.rectTransform, Vector2.zero, Vector2.one, new(44, 18), new(-8, -2));
            apHud = ap.gameObject.AddComponent<ApHud>();
            var apSources = Panel("行動力來源", ap, Vector2.zero, Vector2.right, new(-70, -156), new(40, -6), false);
            var apSrcImg = apSources.GetComponent<Image>();
            apSrcImg.sprite = null;
            apSrcImg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(apSources, 10, 1.5f, KoeiUiKit.GoldAntique);
            var sourceList = Label(apSources, "", 19, TextAnchor.MiddleLeft);
            sourceList.color = KoeiUiKit.Ivory;
            Fill(sourceList.rectTransform, 14);
            var apTrack = Rect("本旬行動力", ap);
            Anchor(apTrack, Vector2.zero, Vector2.right, new(14, 7), new(-14, 19));
            var pipRow = apTrack.gameObject.AddComponent<HorizontalLayoutGroup>();
            pipRow.spacing = 4;
            pipRow.childControlWidth = pipRow.childControlHeight = true;
            pipRow.childForceExpandWidth = pipRow.childForceExpandHeight = true;
            apHud.Initialize(apDisplay, sourceList, apTrack);
            targets["ap"] = ap;
            BindResourceBreakdown(ap, 5);

            // ── Koei Shinsei Left Command Rail (floating translucent indigo) ──
            var commands = Panel("Commands", canvas, new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(18, -740), new Vector2(286, -120));
            var cmdImg = commands.GetComponent<Image>();
            cmdImg.sprite = null;
            cmdImg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(commands, 16, 2f, KoeiUiKit.GoldAntique);
            this.commands = commands;
            commandList = ScrollList(commands, new Vector2(14, 14), new Vector2(-14, -14));

            // ── Right Building Details Card (matching Koei indigo) ──
            details = Panel("Building details", canvas, Vector2.one, Vector2.one,
                new Vector2(-426, -720), new Vector2(-18, -182));
            var detImg = details.GetComponent<Image>();
            detImg.sprite = null;
            detImg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(details, 16, 2f, KoeiUiKit.GoldAntique);
            detailsList = ScrollList(details, new Vector2(18, 18), new Vector2(-18, -68));
            var closeDetails = Button(details, "關閉", CloseBuilding);
            StyleKoeiButton(closeDetails, false);
            Anchor(closeDetails, Vector2.one, Vector2.one, new Vector2(-114, -54), new Vector2(-14, -12));
            CloseBuilding();

            var help = Panel("Controls", canvas, Vector2.zero, Vector2.zero,
                new Vector2(18, 18), new Vector2(610, 68), false);
            var helpImg = help.GetComponent<Image>();
            helpImg.sprite = null;
            helpImg.color = KoeiUiKit.IndigoSoft;
            KoeiUiKit.AddKoeiCorners(help, 10, 1.5f, KoeiUiKit.GoldLine);
            var helpTxt = Label(help, "右鍵拖曳　轉向\n中鍵／WASD　移動", 16, TextAnchor.MiddleLeft); // V1169B: no mid-phrase wrap
            helpTxt.color = KoeiUiKit.IvoryMuted;
            Anchor(helpTxt.rectTransform, Vector2.zero, Vector2.one, new(12, 0), new(-340, 0));
            camControlsBar = help;

            // v1125 #21: notices are stacked, self-sizing slips that fade (Toast.cs).
            Toast.Initialize(canvas, font);

            dialogue = Panel("Dialogue", canvas, new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                new Vector2(-440, 102), new Vector2(440, 246));
            var dlgImg = dialogue.GetComponent<Image>();
            dlgImg.sprite = null;
            dlgImg.type = Image.Type.Simple;
            dlgImg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(dialogue, 14, 1.8f, KoeiUiKit.GoldAntique);
            var portrait = Rect("Portrait", dialogue);
            Anchor(portrait, Vector2.zero, Vector2.up, new(16, 12), new(110, -12));
            dialoguePortrait = portrait.gameObject.AddComponent<RawImage>();
            dialoguePortrait.raycastTarget = false;
            speakerName = Label(dialogue, "", 25);
            speakerName.font = UiKit.Font("Names", font);
            speakerName.color = KoeiUiKit.GoldBright;
            Anchor(speakerName.rectTransform, Vector2.zero, Vector2.one, new(126, 80), new(-120, -15));
            dialogueText = Label(dialogue, "", 24);
            dialogueText.font = UiKit.Font("Dialogue", font);
            dialogueText.color = KoeiUiKit.Ivory;
            Anchor(dialogueText.rectTransform, Vector2.zero, Vector2.one,
                new Vector2(126, 14), new Vector2(-120, -62));
            var inspect = Button(dialogue, "弟子", () => inspectDisciple?.Invoke());
            StyleKoeiButton(inspect, false);
            Anchor(inspect, Vector2.one, Vector2.one, new(-112, -124), new(-14, -73));
            var closeDialogue = Button(dialogue, "關閉", CloseDialogue);
            StyleKoeiButton(closeDialogue, false);
            Anchor(closeDialogue, Vector2.one, Vector2.one, new Vector2(-112, -65), new Vector2(-14, -14));
            CloseDialogue();

            modal = Panel("Modal blocker", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var backdrop = modal.GetComponent<Image>();
            backdrop.sprite = null;
            backdrop.type = Image.Type.Simple;
            backdrop.color = new Color(.08f, .055f, .034f, .40f);
            modalCard = Panel("Report", modal, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            UiKit.Skin(modalCard.GetComponent<Image>(), "Xuan");
            KoeiUiKit.AddKoeiCorners(modalCard, 16, 2f, KoeiUiKit.GoldAntique);
            modalList = ScrollList(modalCard, new Vector2(32, 84), new Vector2(-32, -28));
            modalButtons = Rect("Report actions", modalCard);
            Anchor(modalButtons, Vector2.zero, Vector2.right, new Vector2(30, 22), new Vector2(-30, 72));
            var actions = modalButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
            actions.spacing = 16;
            actions.childControlWidth = actions.childControlHeight = true;
            actions.childForceExpandWidth = actions.childForceExpandHeight = true;
            CloseModal(force: true);
            CreateObjective();
        }

        internal event Action ApInspected
        {
            add => apHud.Inspected += value;
            remove => apHud.Inspected -= value;
        }

        public bool BuildingOpen => details.gameObject.activeSelf;

        /// <summary>Dark lacquer badge on the top bar (date, each resource, action points).</summary>
        private static RectTransform HudPlaque(RectTransform parent, string name, Vector2 a, Vector2 b, Vector2 min, Vector2 max)
        {
            var rect = Rect(name, parent);
            Anchor(rect, a, b, min, max);
            var image = rect.gameObject.AddComponent<Image>();
            UiKit.Skin(image, "Wood");
            return rect;
        }

        private static void HudIcon(RectTransform parent, string icon, int offset)
        {
            var rect = Rect(icon + " icon", parent);
            Anchor(rect, new(0, .5f), new(0, .5f), new(offset, -19), new(offset + 38, 19));
            string mapped = icon switch
            {
                "Silver" => "hud_silver",
                "Food" => "hud_food",
                "Materials" => "skill_construction",
                "Reputation" => "hud_rep",
                "Disciples" => "hud_disciple",
                "Month" => "attr_luk",
                _ => null
            };
            var painted = mapped != null ? UiKit.IconSprite(mapped) : null;
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = painted ?? UiKit.Sprite(icon);
            image.enabled = image.sprite != null;
            image.raycastTarget = false;
        }

        private static void StyleKoeiButton(RectTransform btn, bool accent = false)
        {
            var img = btn.GetComponent<Image>();
            img.sprite = null;
            img.type = Image.Type.Simple;
            img.color = accent ? KoeiUiKit.CrimsonMid : KoeiUiKit.IndigoButton;
            KoeiUiKit.AddKoeiCorners(btn, 9, 1.5f, accent ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine);
            var t = btn.GetComponentInChildren<Text>();
            if (t != null)
            {
                t.color = accent ? KoeiUiKit.GoldBright : KoeiUiKit.Ivory;
                t.font = UiKit.Font("Names", t.font);
            }
        }

        public void Refresh(GameState state)
        {
            date.text = state.DateWithDay;
            if (sectTitleLabel != null)
                sectTitleLabel.text = state.SectName;
            if (sectScaleBadge != null)
                sectScaleBadge.text = GameState.Scales[state.SectScale].name;
            if (strongholdLabel != null)
            {
                string curNode = WorldMapData.Load().NodeLabel(state.ActiveStrongholdId);
                int totalOwned = state.OwnedStrongholds().Length;
                strongholdLabel.text = totalOwned > 1 ? $"所在：{curNode} ⇄ ({totalOwned}城)" : $"所在：{curNode}（總舵）";
            }
            if (heroCrestPortrait != null && state.Protagonist != null)
                heroCrestPortrait.texture = PortraitService.Resolve(state.Protagonist.portrait ?? state.Protagonist.lookId, state.Protagonist.gender);
            if (apArcRing != null)
                apArcRing.texture = KoeiUiKit.ApArcRing(state.ActionPoints, state.ApMax);
            apHud.Set(state.ActionPoints, state.ApMax, state.ApDescription);
            RefreshRaidAlert(state);
            resourceState = state;
            string NetTag(int idx)
            {
                int net = state.MonthlyResourceBreakdown(idx)
                    .Where(row => row.kind == ResourceBreakdownKind.Flow)
                    .Sum(row => row.value);
                return net > 0 ? $" <color=#6BDD8F>+{net}</color>"
                    : net < 0 ? $" <color=#FF7468>{net}</color>" : "";
            }
            resourceLabels[0].text = $"銀 {state.Silver}{NetTag(0)}";
            resourceLabels[1].text = $"糧 {state.Food}{NetTag(1)}";
            resourceLabels[2].text = $"材 {state.Materials}{NetTag(2)}";
            resourceLabels[3].text = $"聲望 {state.Reputation}{NetTag(3)}";
            resourceLabels[4].text = $"門人 {state.Disciples.Count}";
            int promoCount = state.Disciples.Count(d => AssignmentSystem.CanPromote(state, d.id))
                + (AssignmentSystem.ElevationCapacityBlock(state) == null ? AssignmentSystem.ElevationCandidates(state).Length : 0);
            int manualCount = (state.Story.inventory ?? Array.Empty<StoryValue>())
                .Count(e => e != null && e.value > 0 && e.id.StartsWith(GameState.StoredManualPrefix, StringComparison.Ordinal))
                + state.PendingShareBags.Length;
            int mapAlertCount = (state.Story.sectRaid != null ? 1 : 0) + (state.FactionWorld?.envoy != null ? 1 : 0);
            SetDockBadge("sect_roster", promoCount);
            SetDockBadge("inventory", manualCount);
            SetDockBadge("map", mapAlertCount);
            if (questPanel != null) { questState = state; RefreshQuestPanel(); } // v1126 #8
        }

        public void ShowCommands(string title, IEnumerable<(string label, Action run)> commands) =>
            ShowCommands(title, commands.Select(command => (command.label, (string)null, command.run, false)));

        /// <summary>
        /// Command / build menu of rich cards: a title-and-cost line plus a 1–2 line purpose / yield subtitle.
        /// A selected card (the building chosen for placement) is drawn with the highlighted frame.
        /// </summary>
        public void ShowCommands(string title, IEnumerable<(string label, string detail, Action run, bool selected)> commands)
        {
            Clear(commandList);
            commandsBack = null;
            SetCommandsPanelSize(442, title == "建造" ? 760 : 740);
            AddLine(commandList, title == "指令" ? "門派事務" : title, 26);
            var hdr = commandList.GetChild(commandList.childCount - 1).GetComponent<Text>();
            if (hdr != null) { hdr.color = KoeiUiKit.GoldBright; hdr.font = UiKit.Font("Titles", font); }
            targets.Remove("cmd_build");
            targets.Remove("cmd_recruit");
            int index = 0;
            foreach (var command in commands)
            {
                var rect = CommandCard(commandList, command.label, command.detail, command.run, command.selected);
                if (title == "指令" && index < 2)
                    targets[index == 0 ? "cmd_build" : "cmd_recruit"] = rect;
                index++;
            }
        }

        internal void ShowCommandCategories(
            (string name, string detail, (string label, string detail, Action run, bool selected)[] entries)[] categories)
        {
            DrawCategories();

            void DrawCategories()
            {
                Clear(commandList);
                SetCommandsPanelSize(276, 650);
                AddLine(commandList, "門派指令", 24);
                var hdr = commandList.GetChild(commandList.childCount - 1).GetComponent<Text>();
                if (hdr != null) { hdr.color = KoeiUiKit.GoldBright; hdr.font = UiKit.Font("Titles", font); hdr.alignment = TextAnchor.MiddleCenter; }
                foreach (var category in categories)
                {
                    int badgeCount = category.entries.Count(e => e.selected);
                    var entry = CategoryRailCard(commandList, category.name, category.detail, () => Expand(category), badgeCount);
                    if (category.name == "建造") targets["cmd_build"] = entry;
                    if (category.name == "人事") targets["cmd_recruit"] = entry;
                }
            }

            void Expand((string name, string detail, (string label, string detail, Action run, bool selected)[] entries) category)
            {
                ShowCommands("門派事務・" + category.name, new[] { ("‹ 返回分類", "查看其他門派事務（右鍵亦可返回）", (Action)DrawCategories, false) }
                    .Concat(category.entries));
                commandsBack = DrawCategories; // v1125 #16: right-click / Esc returns to the categories
                if (commandList.childCount > category.entries.Length)
                    targets["cmd_back"] = (RectTransform)commandList.GetChild(commandList.childCount - category.entries.Length - 1);
                if (category.name == "建造" && commandList.childCount > 2)
                    targets["cmd_build"] = (RectTransform)commandList.GetChild(commandList.childCount - category.entries.Length);
                if (category.name == "人事" && commandList.childCount > 2)
                    targets["cmd_recruit"] = (RectTransform)commandList.GetChild(commandList.childCount - category.entries.Length);
            }
        }

        /// <summary>Large Koei Shinsei left-rail category button (bold Songti title + crisp icon + subtle subtitle + optional alert badge).</summary>
        private RectTransform CategoryRailCard(RectTransform parent, string label, string detail, Action run, int badgeCount = 0)
        {
            var rect = Button(parent, label, run);
            rect.GetComponent<LayoutElement>().preferredHeight = 90;
            var img = rect.GetComponent<Image>();
            img.sprite = KoeiUiKit.HGradient("koei_rail_btn", KoeiUiKit.IndigoButton, new Color(0.065f, 0.095f, 0.148f, 0.92f));
            img.type = Image.Type.Simple;
            img.color = Color.white;
            KoeiUiKit.AddKoeiCorners(rect, 10, 1.5f, badgeCount > 0 ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine);

            string cmdIcon = CommandIconFor(label);
            var iconTex = UiKit.Icon(cmdIcon);
            int textLeft = iconTex != null ? 68 : 18;
            if (iconTex != null)
            {
                var ic = Rect("CmdIcon", rect);
                Anchor(ic, new(0, 0.5f), new(0, 0.5f), new(16, -22), new(60, 22));
                AddImage(ic, iconTex);
            }
            var caption = rect.GetComponentInChildren<Text>();
            caption.alignment = TextAnchor.MiddleLeft;
            caption.font = UiKit.Font("Titles", font);
            caption.fontSize = caption.resizeTextMaxSize = 27;
            caption.resizeTextMinSize = 22;
            caption.color = KoeiUiKit.GoldBright;
            caption.fontStyle = FontStyle.Bold;
            Anchor(caption.rectTransform, new(0, 0.5f), Vector2.one, new(textLeft, -2), new(badgeCount > 0 ? -42 : -12, -8));

            var sub = Label(rect, detail ?? "", 16, TextAnchor.UpperLeft);
            sub.color = KoeiUiKit.IvoryMuted;
            sub.resizeTextForBestFit = true;
            sub.resizeTextMinSize = 14;
            sub.resizeTextMaxSize = 16;
            Anchor(sub.rectTransform, Vector2.zero, new(1, 0.5f), new(textLeft, 8), new(-12, 2));

            UiKit.AccentStripe(rect, badgeCount > 0 ? KoeiUiKit.CrimsonSeal : KoeiUiKit.GoldAntique, 4);
            if (badgeCount > 0)
                AttachCornerBadge(rect, badgeCount, 26f);
            return rect;
        }

        private void AttachCornerBadge(RectTransform parent, int count, float size = 24f)
        {
            var existing = parent.Find("CornerBadge");
            if (existing != null) UnityEngine.Object.Destroy(existing.gameObject);
            if (count <= 0) return;
            var badge = Rect("CornerBadge", parent);
            Anchor(badge, Vector2.one, Vector2.one, new(-size - 6, -size - 6), new(-6, -6));
            var bImg = badge.gameObject.AddComponent<Image>();
            bImg.color = KoeiUiKit.CrimsonSeal;
            bImg.raycastTarget = false;
            KoeiUiKit.AddKoeiCorners(badge, 5, 1.2f, KoeiUiKit.GoldBright);
            var num = Label(badge, count > 9 ? "9+" : count.ToString(), 15, TextAnchor.MiddleCenter);
            num.color = KoeiUiKit.GoldBright;
            num.fontStyle = FontStyle.Bold;
            num.resizeTextMinSize = 12;
            num.resizeTextMaxSize = 15;
            Fill(num.rectTransform, 1);
        }

        private void SetDockBadge(string targetKey, int count)
        {
            if (targets.TryGetValue(targetKey, out var btn) && btn != null)
                AttachCornerBadge(btn, count, 22f);
        }

        internal void OpenCommandCategoryForCapture(string category)
        {
            var button = commandList.GetComponentsInChildren<Button>()
                .FirstOrDefault(entry => entry.name == category);
            button?.onClick.Invoke();
        }

        private RectTransform CommandCard(RectTransform parent, string label, string detail, Action run, bool selected)
        {
            var rect = Button(parent, label, run);
            rect.GetComponent<Button>().interactable = run != null;
            var img = rect.GetComponent<Image>();
            img.sprite = null;
            img.type = Image.Type.Simple;
            img.color = selected ? KoeiUiKit.CrimsonMid : run == null ? new Color(0.08f, 0.10f, 0.14f, 0.72f) : KoeiUiKit.IndigoButton;
            KoeiUiKit.AddKoeiCorners(rect, 9, 1.5f, selected ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine);
            if (selected)
            {
                var glow = rect.gameObject.AddComponent<Outline>();
                glow.effectColor = new Color(.95f, .80f, .42f, .85f);
                glow.effectDistance = new Vector2(2, 2);
            }
            if (string.IsNullOrEmpty(detail))
                return rect;
            string cmdIcon = CommandIconFor(label);
            var iconTex = UiKit.Icon(cmdIcon);
            int textLeft = iconTex != null ? 72 : 20;
            // v1125 #1: caption and body heights follow their wrapped text so nothing overlaps or is cut off.
            float cardWidth = Mathf.Max(200, parent.rect.width > 1 ? parent.rect.width : 396);
            if (iconTex != null)
            {
                var ic = Rect("CmdIcon", rect);
                Anchor(ic, Vector2.up, Vector2.up, new(16, -64), new(60, -20));
                AddImage(ic, iconTex);
            }
            var caption = rect.GetComponentInChildren<Text>();
            caption.alignment = TextAnchor.MiddleLeft;
            caption.font = UiKit.Font("Names", font);
            caption.fontSize = caption.resizeTextMaxSize = 22;
            caption.resizeTextMinSize = UiKit.MinBody;
            caption.resizeTextForBestFit = false;
            caption.horizontalOverflow = HorizontalWrapMode.Wrap;
            caption.color = run == null ? KoeiUiKit.GoldMuted : KoeiUiKit.GoldBright;
            caption.text = label.Replace(' ', ' ');
            float captionHeight = Mathf.Max(36, PreferredHeight(caption, cardWidth - textLeft - 10) + 10);
            Anchor(caption.rectTransform, Vector2.up, Vector2.one, new(textLeft, -captionHeight), new(-10, -6));
            var divider = Rect("Card rule", rect);
            Anchor(divider, Vector2.up, Vector2.one, new(textLeft, -captionHeight - 3), new(-14, -captionHeight - 2));
            var rule = divider.gameObject.AddComponent<Image>();
            rule.color = KoeiUiKit.GoldLine;
            rule.raycastTarget = false;
            // No-break spaces: legacy Text only wraps at spaces, which strands "+10，解鎖…" runs on one line.
            var body = Label(rect, detail.Replace(' ', ' '), 18);
            body.color = run == null ? KoeiUiKit.GoldMuted : KoeiUiKit.Ivory;
            body.alignment = TextAnchor.UpperLeft;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.resizeTextForBestFit = false;
            body.lineSpacing = 1.05f;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            float bodyHeight = PreferredHeight(body, cardWidth - textLeft - 10);
            rect.GetComponent<LayoutElement>().preferredHeight = Mathf.Max(82 + Mathf.Min(captionHeight, 56),
                captionHeight + bodyHeight + 20);
            Anchor(body.rectTransform, Vector2.zero, Vector2.one, new(textLeft, 6), new(-10, -captionHeight - 6));
            bool isFreeDirect = run != null && !label.StartsWith("‹", StringComparison.Ordinal)
                && !label.Contains("行動力") && !label.TrimEnd().EndsWith("›", StringComparison.Ordinal);
            UiKit.AccentStripe(rect, selected ? KoeiUiKit.GoldBright
                : run == null ? new Color(.35f, .38f, .44f)
                : isFreeDirect ? KoeiUiKit.Emerald : KoeiUiKit.CrimsonSeal, 5);
            if (isFreeDirect)
            {
                var tag = Rect("FreeTag", rect);
                Anchor(tag, Vector2.one, Vector2.one, new(-72, -26), new(-8, -6));
                var tagImg = tag.gameObject.AddComponent<Image>();
                tagImg.color = new Color(0.11f, 0.34f, 0.22f, 0.92f);
                tagImg.raycastTarget = false;
                var tagTxt = Label(tag, "免行動", 13, TextAnchor.MiddleCenter);
                tagTxt.color = KoeiUiKit.Emerald;
                tagTxt.fontStyle = FontStyle.Bold;
                tagTxt.resizeTextMinSize = 12;
                tagTxt.resizeTextMaxSize = 13;
                Fill(tagTxt.rectTransform, 1);
            }
            return rect;
        }

        private static string CommandIconFor(string label)
        {
            if (string.IsNullOrEmpty(label)) return null;
            if (label == "人事") return "hud_disciple";
            if (label.Contains("探險")) return "realm_explore";
            if (label.Contains("外交")) return "faction_court";
            if (label.Contains("征伐") || label.Contains("地圖")) return "faction_sect";
            if (label.Contains("主角")) return "attr_cha";
            if (label.Contains("建造") || label.Contains("興建") || label.Contains("議事堂") || label.Contains("廂房")) return "skill_construction";
            if (label.Contains("招") || label.Contains("弟子")) return "hud_disciple";
            if (label.Contains("演武") || label.Contains("比武") || label.Contains("實戰") || label.Contains("戰鬥")) return "act_attack";
            if (label.Contains("練") || label.Contains("修習") || label.Contains("武學")) return "skill_sword";
            if (label.Contains("藏經") || label.Contains("研習") || label.Contains("功法")) return "item_manual_sword";
            if (label.Contains("藥") || label.Contains("療傷") || label.Contains("丹")) return "skill_medicine";
            if (label.Contains("鍛") || label.Contains("兵器")) return "skill_forging";
            if (label.Contains("伙房") || label.Contains("糧")) return "hud_food";
            if (label.Contains("茶寮") || label.Contains("打聽") || label.Contains("情報")) return "attr_wit";
            if (label.Contains("秘境")) return "realm_treasure";
            if (label.Contains("山道") || label.Contains("奇遇") || label.Contains("探索")) return "realm_explore";
            if (label.Contains("商") || label.Contains("銀")) return "hud_silver";
            return "act_skill";
        }

        private RectTransform camControlsBar;
        private bool camControlsBound;

        internal void BindCameraControls(Action rotLeft, Action rotRight, Action resetView, Action toggleOverview)
        {
            if (camControlsBar == null || camControlsBound) return;
            camControlsBound = true;
            var btns = new (string label, Action act, float x0, float x1)[]
            {
                ("⟲ Q", rotLeft, -334, -264),
                ("⟳ E", rotRight, -258, -188),
                ("歸位 R", resetView, -182, -100),
                ("鳥瞰 V", toggleOverview, -94, -10)
            };
            foreach (var (label, act, x0, x1) in btns)
            {
                var b = Button(camControlsBar, label, act);
                StyleKoeiButton(b, false);
                Anchor(b, new(1, 0), new(1, 1), new(x0, 7), new(x1, -7));
                var t = b.GetComponentInChildren<Text>();
                if (t != null) { t.fontSize = t.resizeTextMaxSize = 15; t.resizeTextMinSize = 12; }
            }
        }

        private RectTransform mapButtons;
        private Action commandsBack;

        /// <summary>v1125 #16: steps the 門派事務 menu back to its categories. False when already at the top.</summary>
        internal bool CommandsBack()
        {
            if (commandsBack == null) return false;
            var back = commandsBack;
            commandsBack = null;
            back();
            return true;
        }

        internal bool CommandsInSubmenu => commandsBack != null;

        private static readonly string[] BackLabels = { "取消", "關閉", "收卷", "繼續遊戲", "繼續引導", "確定", "知道了" };

        /// <summary>
        /// v1125 #16: right-click / Esc on a modal page. Presses the page's own 「返回…」 button when it has one
        /// (one level up), otherwise its cancel / close / 收卷 button, otherwise closes a dismissible modal.
        /// Returns false when the page offers no way back (story choices, creation steps without 返回).
        /// </summary>
        internal bool ModalBack()
        {
            if (!ModalOpen) return false;
            var buttons = modalButtons.GetComponentsInChildren<Button>(false)
                .Where(button => button.interactable && button.gameObject.activeInHierarchy).ToArray();
            var pick = buttons.FirstOrDefault(button => button.name.TrimStart('‹', ' ').StartsWith("返回", StringComparison.Ordinal));
            foreach (string label in BackLabels)
                pick ??= buttons.FirstOrDefault(button => button.name == label);
            // Full-page panels (堂口, 演武, 政務) draw their own 返回 / 關閉 buttons on the card itself.
            pick ??= modalCard.GetComponentsInChildren<Button>(false).Where(button => button.interactable)
                .FirstOrDefault(button => Caption(button).StartsWith("返回", StringComparison.Ordinal) ||
                    button.name.EndsWith("返回", StringComparison.Ordinal));
            pick ??= modalCard.GetComponentsInChildren<Button>(false).Where(button => button.interactable)
                .FirstOrDefault(button => Caption(button) is "關閉" or "收卷" or "離開");
            if (pick != null)
            {
                pick.onClick.Invoke();
                return true;
            }
            if (!modalDismissible) return false;
            CloseModal();
            return true;

            static string Caption(Button button) =>
                (button.GetComponentInChildren<Text>()?.text ?? button.name).TrimStart('‹', ' ', '「');
        }

        /// <summary>Koei Shinsei enlarged bottom-right command dock (本門 / 江湖地圖 / 情報 / 人物 / 庫房 / 任務 / 系統).</summary>
        internal void ShowMapButtons(Action openMap, Action openIntel, Action openCharacters, Action openSystem, Action openSect = null, Action openInventory = null)
        {
            if (mapButtons != null)
                return;
            float dockW = (openSect != null ? 1140 : 960) + (openInventory != null ? 150 : 0);
            mapButtons = Panel("江湖", canvas, Vector2.right, Vector2.right, new(-dockW - 18, 18), new(-18, 100));
            var dockImg = mapButtons.GetComponent<Image>();
            dockImg.sprite = null;
            dockImg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(mapButtons, 14, 2f, KoeiUiKit.GoldAntique);
            var row = mapButtons.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(12, 12, 10, 10);
            row.spacing = 10;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;
            void StyleDock(RectTransform btn, bool accent = false)
            {
                StyleKoeiButton(btn, accent);
                var t = btn.GetComponentInChildren<Text>();
                t.fontSize = t.resizeTextMaxSize = 22;
                t.resizeTextMinSize = 18;
                t.fontStyle = accent ? FontStyle.Bold : FontStyle.Normal;
            }
            if (openSect != null) { targets["sect_roster"] = Button(mapButtons, "本門　B", openSect); StyleDock(targets["sect_roster"]); }
            var mapButton = Button(mapButtons, "江湖地圖　M", openMap); StyleDock(mapButton, accent: true);
            var intelButton = Button(mapButtons, "情報", openIntel); StyleDock(intelButton);
            StyleDock(Button(mapButtons, "江湖人物　C", openCharacters));
            if (openInventory != null)
            {
                var invBtn = Button(mapButtons, "庫房", openInventory);
                StyleDock(invBtn);
                targets["inventory"] = invBtn;
            }
            targets["quests"] = Button(mapButtons, "任務　J", ToggleQuestBook); StyleDock(targets["quests"]);
            StyleDock(Button(mapButtons, "系統　Esc", openSystem));
            targets["map"] = mapButton;
            targets["intel"] = intelButton;
        }

        private void SetCommandsPanelSize(float width, float height)
        {
            commands.offsetMin = new Vector2(18, -120 - height);
            commands.offsetMax = new Vector2(18 + width, -120);
        }

        private void SetCommandsPanelHeight(float height) => SetCommandsPanelSize(442, height);

        public void ShowBuilding(BuildingData building, IEnumerable<(string label, Action run)> actions, int level = 1) =>
            ShowBuilding(building, actions.Select(action => (action.label, (string)null, action.run)), level);

        public void ShowBuilding(BuildingData building, IEnumerable<(string label, string detail, Action run)> actions, int level = 1, string quality = null)
        {
            Clear(detailsList);
            void DetailLine(string text, int size, Color color, bool bold = false)
            {
                AddLine(detailsList, text, size);
                var lbl = detailsList.GetChild(detailsList.childCount - 1).GetComponent<Text>();
                if (lbl != null) { lbl.color = color; if (bold) lbl.fontStyle = FontStyle.Bold; }
            }
            DetailLine(building.name, 26, UiKit.HeaderGold, bold: true);
            DetailLine($"等級 {level}", 18, CardGold);
            DetailLine(building.description, 18, CardText);
            if (quality != null) DetailLine(quality, 18, new Color(.94f, .86f, .68f));
            if (!string.IsNullOrEmpty(building.summary))
                DetailLine("【用途】" + building.summary, 18, CardMuted);
            foreach (var action in actions)
                CommandCard(detailsList, action.label, action.detail, action.run, false);
            details.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(detailsList);
            float height = Mathf.Clamp(LayoutUtility.GetPreferredHeight(detailsList) + 86, 155, 720);
            Anchor(details, Vector2.one, Vector2.one, new Vector2(-426, -182 - height), new Vector2(-18, -182));
            detailsList.anchoredPosition = Vector2.zero;
        }

        /// <summary>What the 門派政務 page needs from the bootstrap to make its slips act (v1125 #9).</summary>
        internal sealed class LedgerHooks
        {
            public string incomeLine, apLine, netLine;
            public Action<BuildingData> openBuilding;
            public Action<DiscipleData> openDisciple;
            public Func<DiscipleData, string> status, life;
            public Action openHalls, openRoster;
        }

        /// <summary>
        /// v1125 #9: 門派政務 you can act on. Top: this month's income / upkeep and where the action points come
        /// from. Left: every building as a button that opens its card (upgrade / functions). Right: the disciple
        /// register — click a disciple to open their page (talk, 委任總管, assign to a hall, arrange training).
        /// </summary>
        internal void ShowSectLedger(GameState state, LedgerHooks hooks = null)
        {
            hooks ??= new LedgerHooks();
            var buttons = new List<(string, Action)>();
            if (hooks.openHalls != null) buttons.Add(("山門堂口　›", hooks.openHalls));
            if (hooks.openRoster != null) buttons.Add(("本門名冊　›", hooks.openRoster));
            buttons.Add(("收卷", () => CloseModal()));
            ShowModal("", Array.Empty<string>(), buttons);
            Anchor(modalCard, Vector2.one * .5f, Vector2.one * .5f, new(-700, -440), new(700, 440));
            characterDecoration = MapUi.Docket(modalCard, "門派政務", 0, 0, 1400, 794, false);
            var page = characterDecoration;
            MapUi.Text(page, $"{state.SectLabel}　門派政務", 38, 18, 760, 60, 40, MapUi.Gold);
            MapUi.Text(page, state.Date, 960, 24, 400, 50, 23, MapUi.Paper, TextAnchor.MiddleRight);

            // Monthly budget and action-point strip.
            var budget = MapUi.Kit(page, "每月收支", 30, 86, 1340, 96, "Wood", false);
            AddIconAt(budget, "hud_silver", 16, 12, 34);
            MapUi.Text(budget, hooks.incomeLine ?? $"銀兩 {state.Silver}　糧食 {state.Food}", 60, 6, 860, 42, 21, MapUi.Paper);
            MapUi.Text(budget, hooks.netLine ?? "", 60, 48, 860, 42, 21, MapUi.Gold);
            AddIconAt(budget, "hud_ap", 930, 12, 34);
            MapUi.Text(budget, hooks.apLine ?? $"行動力 {state.ActionPoints}／{state.ApMax}", 972, 6, 352, 84, 20, MapUi.Paper,
                TextAnchor.UpperLeft);

            var affairs = MapUi.Docket(page, "門務", 30, 194, 470, 572);
            MapUi.Text(affairs, "門務簿", 24, 14, 250, 56, 30, MapUi.Red);
            MapUi.Text(affairs, "點建築開啟功能", 230, 22, 216, 44, 18, MapUi.Ink, TextAnchor.MiddleRight);
            MapUi.Text(affairs, $"外門以上床位 {AssignmentSystem.RankedCount(state)}／{state.Beds}　聲望 {state.Reputation}",
                24, 72, 422, 40, 21, MapUi.Ink);
            var works = LedgerScroll(affairs, 22, 120, 426, 432);
            int workY = 0;
            foreach (var building in state.Buildings.Where(b => b != null).GroupBy(b => b.id))
            {
                var entry = building.First();
                var slip = MapUi.Button(works, "", 0, workY, 420, 58, () => hooks.openBuilding?.Invoke(entry));
                slip.name = entry.name;
                slip.interactable = hooks.openBuilding != null;
                MapUi.Text(slip.transform, entry.name, 15, 0, 240, 58, 22, MapUi.Paper);
                MapUi.Text(slip.transform, $"等級 {state.BuildingLevel(entry.id)}・{building.Count()} 處　›", 230, 0, 176, 58, 19,
                    MapUi.Gold, TextAnchor.MiddleRight);
                workY += 64;
            }
            works.sizeDelta = new Vector2(426, workY);

            var registry = MapUi.Docket(page, "弟子", 520, 194, 850, 572);
            MapUi.Text(registry, "弟子名冊", 24, 14, 300, 56, 30, MapUi.Red);
            MapUi.Text(registry, "點弟子：談話・委任總管・指派堂口・安排修練", 300, 22, 520, 44, 18, MapUi.Ink, TextAnchor.MiddleRight);
            var roster = LedgerScroll(registry, 20, 78, 810, 474);
            int memberY = 0;
            foreach (var member in state.Disciples)
            {
                var person = member;
                var slip = MapUi.Button(roster, "", 0, memberY, 804, 110, () => hooks.openDisciple?.Invoke(person));
                slip.name = member.name;
                slip.interactable = hooks.openDisciple != null;
                var rect = (RectTransform)slip.transform;
                MapUi.Portrait(rect, PortraitService.Resolve(PortraitService.IdOrDefault(member.portrait, member.id), member.gender),
                    12, 8, 72, 94);
                MapUi.Text(rect, member.name + "　" + member.title, 100, 6, 420, 36, 24, MapUi.Paper, role: "Names");
                MapUi.Text(rect, hooks.life?.Invoke(member) ?? member.trait, 100, 42, 450, 30, 18, new Color(.78f, .88f, .74f));
                string status = hooks.status?.Invoke(member);
                MapUi.Text(rect, string.IsNullOrEmpty(status) ? member.trait : status, 100, 72, 450, 30, 18,
                    string.IsNullOrEmpty(status) ? MapUi.Gold : new Color(.95f, .62f, .48f));
                var affinity = MapUi.Rect(rect, "好感", 580, 40, 26, 26).gameObject.AddComponent<RawImage>();
                affinity.texture = UiKit.Icon("hud_affinity");
                affinity.raycastTarget = false;
                MapUi.Text(rect, $"好感 {CastDialogue.Score(state, member)}", 612, 24, 120, 60, 21, MapUi.Paper);
                MapUi.Text(rect, "›", 748, 24, 40, 60, 30, MapUi.Gold, TextAnchor.MiddleCenter);
                memberY += 118;
            }
            roster.sizeDelta = new Vector2(810, memberY);
            FitModalButtons();

            RectTransform LedgerScroll(Transform parent, float x, float y, float width, float height)
            {
                var viewport = MapUi.Panel(parent, "卷內", x, y, width, height, new Color(.27f, .19f, .13f, .10f));
                viewport.gameObject.AddComponent<RectMask2D>();
                var contents = MapUi.Rect(viewport, "卷頁", 0, 0, width, 0);
                var scroll = viewport.gameObject.AddComponent<ScrollRect>();
                scroll.viewport = viewport;
                scroll.content = contents;
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                scroll.scrollSensitivity = 45;
                return contents;
            }

            void AddIconAt(Transform parent, string icon, float x, float y, float size)
            {
                var image = MapUi.Rect(parent, icon, x, y, size, size).gameObject.AddComponent<RawImage>();
                image.texture = UiKit.Icon(icon);
                image.enabled = image.texture != null;
                image.raycastTarget = false;
            }
        }

        public void ShowModal(string title, IEnumerable<string> lines,
            IEnumerable<(string label, Action run)> buttons = null, bool dismissible = true, Action closed = null)
        {
            HideResourceBreakdown();
            HideAttributeTip();
            CloseTalk(false); // v1125 #4: a page never opens under a lingering portrait talk
            ResetCreationLayout();
            UiKit.Skin(modalCard.GetComponent<Image>(), "Xuan");
            Anchor(modalButtons, Vector2.zero, Vector2.right, new(30, 22), new(-30, 72)); // v1125 #1
            var actionsLayout = modalButtons.GetComponent<HorizontalLayoutGroup>();
            actionsLayout.enabled = true;
            actionsLayout.padding = new RectOffset(); // v1126c PF: undo the pinned 繼續 gap
            Clear(modalList);
            foreach (Transform child in modalButtons)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
            if (!string.IsNullOrEmpty(title))
                AddLine(modalList, title, 30);
            foreach (string line in lines)
                AddLine(modalList, line);
            Vector2 center = dismissible ? Vector2.one * .5f : new Vector2(.5f, .24f);
            Vector2 extent = dismissible ? new Vector2(352, 185) : new Vector2(420, 103);
            Anchor(modalCard, center, center, -extent, extent);
            modal.GetComponent<Image>().color = new Color(.08f, .055f, .034f, dismissible ? .38f : .21f);
            modalDismissible = dismissible;
            modalClosed = closed;
            foreach (var action in buttons ?? new[] { ("確定", (Action)(() => CloseModal())) })
                Button(modalButtons, action.Item1, action.Item2);
            if (modalCard.GetComponent<InkPanelMotion>() == null)
                modalCard.gameObject.AddComponent<InkPanelMotion>();
            modal.transform.SetAsLastSibling();
            modal.gameObject.SetActive(true);
        }

        public void ShowTitle(string title, Action start, Action resume)
        {
            CloseTitle();
            titleScreen = Panel("Title", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var background = titleScreen.GetComponent<Image>();
            background.sprite = null;
            background.type = Image.Type.Simple;
            background.color = new Color(.08f, .15f, .16f);
            var image = Rect("Title art", titleScreen);
            Fill(image);
            AddImage(image, PortraitService.Story("v1169_title") ?? PortraitService.Story("title_bg") ?? UiKit.Backdrop());
            var shade = Rect("Ink vignette", titleScreen);
            Fill(shade);
            AddImage(shade, UiKit.Vignette()).color = new Color(1, 1, 1, .85f);
            // Left-side ink wash so the banner reads against any illustration.
            var wash = Rect("Ink wash", titleScreen);
            Anchor(wash, Vector2.zero, new(.48f, 1), Vector2.zero, Vector2.zero);
            AddImage(wash, InkWash()).color = new Color(1, 1, 1, .9f);

            // Zongmen-Origin style vertical banner: dark ink lacquer, double antique-gold trim, seal, calligraphy.
            var banner = Panel("Title banner", titleScreen, new(.24f, .5f), new(.24f, .5f),
                new(-300, -430), new(300, 430));
            var bannerImage = banner.GetComponent<Image>();
            UiKit.Skin(bannerImage, "Lacquer");
            bannerImage.color = new Color(1, 1, 1, .93f);
            GoldFrame(banner, 16, 2, UiKit.TitleGold);
            GoldFrame(banner, 22, 1, new Color(.78f, .66f, .42f, .6f));

            var seal = Panel("Title seal", banner, new(.5f, 1), new(.5f, 1), new(-130, -104), new(130, -54), false);
            UiKit.Skin(seal.GetComponent<Image>(), "Seal");
            var sealText = Label(seal, "【開元武林錄】", 24, TextAnchor.MiddleCenter);
            sealText.color = new Color(1f, .91f, .74f);
            sealText.font = UiKit.Font("Names", font, sealText.text);
            Fill(sealText.rectTransform, 4);

            var heading = Label(banner, string.Join(" ", title.ToCharArray()), 48, TextAnchor.MiddleCenter);
            heading.fontStyle = FontStyle.Bold;
            heading.font = UiKit.Font("Titles", font, title);
            heading.color = new Color(.97f, .90f, .72f);
            heading.resizeTextForBestFit = false;
            var headingShadow = heading.gameObject.AddComponent<Shadow>();
            headingShadow.effectColor = new Color(0, 0, 0, .85f);
            headingShadow.effectDistance = new Vector2(2, -3);
            var headingGlow = heading.gameObject.AddComponent<Outline>();
            headingGlow.effectColor = new Color(.78f, .60f, .30f, .45f);
            Anchor(heading.rectTransform, new(0, 1), Vector2.one, new(30, -196), new(-30, -118));

            var subtitle = Label(banner, "「崤函風雲起・一劍開宗門」", 20, TextAnchor.MiddleCenter);
            subtitle.color = UiKit.TitleGold;
            subtitle.font = UiKit.Font("Narration", font, subtitle.text);
            Anchor(subtitle.rectTransform, new(0, 1), Vector2.one, new(30, -238), new(-30, -204));

            var divider = Rect("Divider", banner);
            Anchor(divider, new(0, 1), Vector2.one, new(70, -262), new(-70, -250));
            var dividerImage = divider.gameObject.AddComponent<Image>();
            dividerImage.sprite = UiKit.Sprite("Divider");
            dividerImage.color = UiKit.TitleGold;
            dividerImage.raycastTarget = false;

            AddTitleButton("踏入江湖", "新遊戲", start, 0);
            AddTitleButton("再續前緣", "繼續遊玩", resume, 1);
            AddTitleButton("百器天工", "系統設定", ShowAudioOptions, 2);
            AddTitleButton("歸隱山林", "退出遊戲", () => ConfirmExit(CloseModalFromMenu), 3);

            var footer = Label(banner, "開元元年・崤函之間", 18, TextAnchor.MiddleCenter);
            footer.color = new Color(.70f, .60f, .44f);
            Anchor(footer.rectTransform, Vector2.zero, Vector2.right, new(30, 34), new(-30, 64));

            void AddTitleButton(string text, string note, Action run, int index)
            {
                float top = -310 - index * 84;
                var item = Button(banner, text, run);
                item.name = text;
                Anchor(item, new(0, 1), Vector2.one, new(64, top - 56), new(-64, top));
                var plate = item.GetComponent<Image>();
                UiKit.Skin(plate, "TitleMenu");
                var button = item.GetComponent<Button>();
                button.interactable = run != null;
                var colors = button.colors;
                colors.highlightedColor = Color.white;
                colors.selectedColor = Color.white;
                colors.pressedColor = new Color(.85f, .78f, .70f);
                colors.disabledColor = new Color(.55f, .52f, .50f, .85f);
                button.colors = colors;
                var caption = item.GetComponentInChildren<Text>();
                caption.supportRichText = true;
                caption.text = $"{text}<color=#B99D6B>　（{note}）</color>";
                caption.fontSize = caption.resizeTextMaxSize = 26;
                caption.resizeTextMinSize = UiKit.MinTitle;
                caption.color = new Color(.98f, .91f, .76f);
                caption.alignment = TextAnchor.MiddleLeft;
                caption.font = UiKit.Font("Names", font, text + note + "（）　");
                Anchor(caption.rectTransform, Vector2.zero, Vector2.one, new(46, 2), new(-16, -2));
                var glow = Rect("Hover glow", item);
                glow.SetAsFirstSibling();
                Fill(glow, -6);
                var glowImage = glow.gameObject.AddComponent<Image>();
                glowImage.sprite = null;
                glowImage.color = new Color(.95f, .76f, .38f, 0);
                glowImage.raycastTarget = false;
                item.gameObject.AddComponent<HoverGlow>().Initialize(glowImage, caption);
            }
        }

        /// <summary>Rectangular gold rule inset inside <paramref name="parent"/> (four thin bars).</summary>
        private static void GoldFrame(RectTransform parent, float inset, float thickness, Color color)
        {
            for (int side = 0; side < 4; side++)
            {
                var bar = Rect("Gold rule", parent);
                if (side < 2)
                    Anchor(bar, new(0, side), new(1, side), new(inset, side == 0 ? inset : -inset - thickness),
                        new(-inset, side == 0 ? inset + thickness : -inset));
                else
                    Anchor(bar, new(side - 2, 0), new(side - 2, 1), new(side == 2 ? inset : -inset - thickness, inset),
                        new(side == 2 ? inset + thickness : -inset, -inset));
                var image = bar.gameObject.AddComponent<Image>();
                image.color = color;
                image.raycastTarget = false;
            }
        }

        private static Texture2D inkWash;

        /// <summary>Horizontal ink gradient: deep ink on the left fading to clear, behind the title banner.</summary>
        private static Texture2D InkWash()
        {
            if (inkWash != null) return inkWash;
            inkWash = new Texture2D(64, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < 64; x++)
                inkWash.SetPixel(x, 0, new Color(.04f, .035f, .03f, Mathf.SmoothStep(.78f, 0, x / 63f)));
            inkWash.Apply(false, true);
            return inkWash;
        }

        public void CloseTitle()
        {
            if (titleScreen == null)
                return;
            titleScreen.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(titleScreen.gameObject);
            titleScreen = null;
        }

        private void CloseModalFromMenu() => CloseModal();

        internal Action ReturnToTitleFromSystem;
        internal Func<bool> SaveFromSystem;
        internal Action LoadFromSystem;

        internal void ShowSystemMenu() => ShowAudioOptions(true);

        public void ShowAudioOptions() => ShowAudioOptions(false);

        private void ShowAudioOptions(bool system)
        {
            ShowModal(system ? "系統選單" : "系統設定", Array.Empty<string>(), system
                ? new (string, Action)[]
                {
                    ("繼續遊戲", CloseModalFromMenu),
                    ("儲存遊戲", () => { if (OpenSaveSlotsMenu != null) OpenSaveSlotsMenu(); else SaveFromSystem?.Invoke(); }),
                    ("讀取存檔", () => { if (OpenLoadSlotsMenu != null) OpenLoadSlotsMenu(); else ConfirmLoadSave(ShowSystemMenu); }),
                    ("門派志向 ›", GoalsFromSystem),
                    ("回到主選單", () => ConfirmReturnToTitle(ShowSystemMenu)),
                    ("退出遊戲", () => ConfirmExit(ShowSystemMenu))
                }
                : null);
            Anchor(modalCard, Vector2.one * .5f, Vector2.one * .5f,
                system ? new(-410, -264) : new(-352, -234), system ? new(410, 264) : new(352, 234));
            Anchor((RectTransform)modalList.parent, Vector2.zero, Vector2.one,
                new(30, system ? 146 : 82), new(-30, -26));
            if (system)
            {
                AddLine(modalList, "音量", 24);
                Anchor(modalButtons, Vector2.zero, Vector2.right, new(30, 22), new(-30, 134));
                modalButtons.GetComponent<HorizontalLayoutGroup>().enabled = false;
                Button loadButton = null;
                var buttons = new List<RectTransform>();
                foreach (Transform action in modalButtons)
                {
                    if (!action.gameObject.activeSelf) continue;
                    buttons.Add((RectTransform)action);
                    if (action.name is "繼續遊戲" or "回到主選單")
                        UiKit.Skin(action.GetComponent<Image>(), "Wood");
                    if (action.name == "讀取存檔")
                    {
                        loadButton = action.GetComponent<Button>();
                        if (loadButton != null) loadButton.interactable = GameState.HasSave;
                    }
                }
                for (int i = 0; i < buttons.Count; i++)
                {
                    int col = i % 3, row = i / 3;
                    Anchor(buttons[i], new(col / 3f, row == 0 ? 0.54f : 0f), new((col + 1) / 3f, row == 0 ? 1f : 0.46f),
                        new(col == 0 ? 0 : 8, 0), new(col == 2 ? 0 : -8, 0));
                }
                if (buttons.Count >= 2)
                {
                    var saveBtn = buttons[1].GetComponent<Button>();
                    if (saveBtn != null)
                        saveBtn.onClick.AddListener(() =>
                        {
                            if (loadButton != null) loadButton.interactable = GameState.HasSave;
                        });
                }
            }
            AddVolume("主音量", GameAudioPrefs.MasterVolume, value => GameAudioPrefs.Master = value);
            AddVolume("音樂", GameAudioPrefs.Music, value => GameAudioPrefs.Music = value);
            AddVolume("音效", GameAudioPrefs.Sfx, value => GameAudioPrefs.Sfx = value);
            var options = Rect("遊戲設定", modalList);
            options.gameObject.AddComponent<LayoutElement>().preferredHeight = 46;
            var mute = Button(options, GameAudioPrefs.Muted ? "取消靜音" : "靜音", () =>
            {
                GameAudioPrefs.Muted = !GameAudioPrefs.Muted;
                ShowAudioOptions(system);
            });
            Anchor(mute, Vector2.zero, new(.5f, 1), Vector2.zero, new(-5, 0));
            var cinema = Button(options, DiplomacyAudience.Enabled ? "外交過場：開啟" : "外交過場：關閉", () =>
            {
                DiplomacyAudience.Enabled = !DiplomacyAudience.Enabled;
                ShowAudioOptions(system);
            });
            Anchor(cinema, new(.5f, 0), Vector2.one, new(5, 0), Vector2.zero);

            void AddVolume(string caption, float value, Action<float> changed)
            {
                var row = Rect(caption, modalList);
                row.gameObject.AddComponent<LayoutElement>().preferredHeight = 42;
                var label = Label(row, "", 22, TextAnchor.MiddleLeft);
                Anchor(label.rectTransform, Vector2.zero, Vector2.up, Vector2.zero, new(170, 0));
                var sliderRect = Rect("音量", row);
                Anchor(sliderRect, Vector2.zero, Vector2.one, new(180, 0), Vector2.zero);
                var track = Rect("Track", sliderRect);
                Anchor(track, new(0, .5f), new(1, .5f), new(0, -3), new(0, 3));
                track.gameObject.AddComponent<Image>().color = new Color(.34f, .25f, .17f);
                var range = Rect("Handle range", sliderRect);
                Fill(range, 15);
                var handle = Rect("Handle", range);
                handle.sizeDelta = new Vector2(22, 24);
                var ink = handle.gameObject.AddComponent<Image>();
                ink.color = ButtonColor;
                var slider = sliderRect.gameObject.AddComponent<Slider>();
                slider.handleRect = handle;
                slider.targetGraphic = ink;
                slider.value = value;
                SetCaption(value);
                slider.onValueChanged.AddListener(next =>
                {
                    SetCaption(next);
                    changed(next);
                });
                void SetCaption(float current) => label.text = $"{caption} {current:P0}";
            }
        }

        internal void ConfirmExit(Action cancel)
        {
            ShowModal("退出遊戲", new[] { "確定要離開江湖？尚未儲存的進度將會遺失。" },
                new (string, Action)[] { ("取消", CloseModalFromMenu), ("確認退出", QuitGame) }, closed: cancel);
            Anchor(modalCard, Vector2.one * .5f, Vector2.one * .5f, new(-338, -146), new(338, 146));
            foreach (Transform action in modalButtons)
                if (action.gameObject.activeSelf && action.name == "取消") UiKit.Skin(action.GetComponent<Image>(), "Wood");
        }

        internal void ConfirmReturnToTitle(Action cancel)
        {
            ShowModal("回到主選單", new[] { "確定要回到主選單？尚未儲存的進度將會遺失。" },
                new (string, Action)[]
                {
                    ("取消", CloseModalFromMenu),
                    ("確認返回", () =>
                    {
                        modalClosed = null;
                        CloseModal(force: true);
                        ReturnToTitleFromSystem?.Invoke();
                    })
                }, closed: cancel);
            Anchor(modalCard, Vector2.one * .5f, Vector2.one * .5f, new(-338, -146), new(338, 146));
            foreach (Transform action in modalButtons)
                if (action.gameObject.activeSelf && action.name == "取消") UiKit.Skin(action.GetComponent<Image>(), "Wood");
        }

        internal void ConfirmLoadSave(Action cancel)
        {
            ShowModal("讀取存檔", new[] { "未儲存的進度將遺失，確定讀取？" },
                new (string, Action)[]
                {
                    ("取消", CloseModalFromMenu),
                    ("確認讀取", () =>
                    {
                        modalClosed = null;
                        CloseModal(force: true);
                        LoadFromSystem?.Invoke();
                    })
                }, closed: cancel);
            Anchor(modalCard, Vector2.one * .5f, Vector2.one * .5f, new(-338, -146), new(338, 146));
            foreach (Transform action in modalButtons)
                if (action.gameObject.activeSelf && action.name == "取消") UiKit.Skin(action.GetComponent<Image>(), "Wood");
        }

        internal bool ActivateMenuAction(string label)
        {
            foreach (Transform action in modalButtons)
            {
                if (!action.gameObject.activeInHierarchy || action.name != label) continue;
                action.GetComponent<Button>().onClick.Invoke();
                return true;
            }
            return false;
        }

        private static void QuitGame()
        {
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        public void ShowDialogue(DiscipleData disciple, string line, Action inspect = null)
        {
            inspectDisciple = inspect;
            dialoguePortrait.texture = PortraitService.Resolve(string.IsNullOrEmpty(disciple.portrait) ? disciple.id : disciple.portrait, disciple.gender);
            speakerName.text = $"{disciple.name}　{disciple.title}／{disciple.trait}";
            dialogueText.text = line;
            dialogue.gameObject.SetActive(true);
        }

        public bool IsInDialogue(Vector2 screenPoint) =>
            RectTransformUtility.RectangleContainsScreenPoint(dialogue, screenPoint);

        public void CloseBuilding() => details.gameObject.SetActive(false);
        public void CloseModal(bool force = false)
        {
            if (ModalOpen && !modalDismissible && !force)
                return;
            HideResourceBreakdown();
            HideAttributeTip();
            modal.gameObject.SetActive(false);
            var callback = modalClosed;
            modalClosed = null;
            callback?.Invoke();
        }
        public void CloseDialogue() => dialogue.gameObject.SetActive(false);
        public void Destroy()
        {
            if (canvas)
                UnityEngine.Object.Destroy(canvas.gameObject);
            UnityEngine.Object.Destroy(paper);
            UnityEngine.Object.Destroy(paperTexture);
        }

        /// <summary>v1125 #21: shows a fading notice slip; an empty message is ignored (slips expire on their own).</summary>
        public void Message(string message)
        {
            if (string.IsNullOrWhiteSpace(message) || message == lastMessage && Toast.Count > 0) return;
            lastMessage = message;
            Toast.Show(message);
        }

        /// <summary>Notice with an explicit icon and quality colour (0 凡品 … 3 神兵).</summary>
        internal void Message(string message, string icon, int quality = 0)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            lastMessage = message;
            Toast.Show(message, icon, Toast.QualityColor(quality));
        }

        public void AddWorldLabel(Transform target, Vector3 offset, string name, bool building = true)
        {
            var tag = Panel("Name tag", labels, Vector2.one * .5f, Vector2.one * .5f,
                Vector2.zero, Vector2.zero, false);
            var tagImg = tag.GetComponent<Image>();
            tagImg.sprite = null;
            tagImg.type = Image.Type.Simple;
            bool constructing = building && name.Contains("施工中");
            tagImg.color = building ? new Color(0.068f, 0.095f, 0.142f, 0.90f) : new Color(0.075f, 0.105f, 0.155f, 0.84f);
            if (building)
                KoeiUiKit.AddKoeiCorners(tag, 6, 1.4f, constructing ? new Color(0.95f, 0.72f, 0.35f, 1f) : KoeiUiKit.GoldAntique);
            int size = building ? 21 : 16;
            tag.sizeDelta = new Vector2(Mathf.Max(72, name.Length * (size + 1) + 24), size + 14);
            var ink = Label(tag, name, size, TextAnchor.MiddleCenter);
            ink.font = UiKit.Font("Names", font);
            ink.color = building ? (constructing ? new Color(0.98f, 0.78f, 0.42f, 1f) : KoeiUiKit.GoldBright) : KoeiUiKit.Ivory;
            Fill(ink.rectTransform, 3);
            worldLabels.Add((target, offset, tag, building));
            tag.gameObject.SetActive(building);
        }

        internal void RemoveWorldLabel(Transform target)
        {
            int index = worldLabels.FindIndex(entry => entry.target == target);
            if (index < 0) return;
            var tag = worldLabels[index].tag;
            if (tag != null) UnityEngine.Object.Destroy(tag.gameObject);
            worldLabels.RemoveAt(index);
        }

        public void PositionLabels(Camera camera, Transform hovered = null, Transform selected = null)
        {
            Camera projection = Canvas.renderMode == RenderMode.ScreenSpaceCamera ? camera : null;
            visibleTags.Clear();
            foreach (var entry in worldLabels.OrderBy(entry => entry.target == selected ? 0 : entry.target == hovered ? 1 : 2))
            {
                Vector3 screen = camera.WorldToScreenPoint(entry.target.position + entry.offset);
                bool showTag = entry.building ? screen.z < (entry.offset.y < 2.7f ? 39 : 57) :
                    entry.target == hovered || entry.target == selected;
                bool visible = entry.target.gameObject.activeInHierarchy && showTag && screen.z > 0 &&
                    camera.pixelRect.Contains(screen);
                if (visible)
                {
                    float scale = Canvas.scaleFactor;
                    var rect = new Rect((Vector2)screen - entry.tag.sizeDelta * scale * .5f, entry.tag.sizeDelta * scale);
                    foreach (var other in visibleTags)
                        if (rect.Overlaps(other))
                        {
                            visible = false;
                            break;
                        }
                    if (visible)
                    {
                        visibleTags.Add(rect);
                        RectTransformUtility.ScreenPointToLocalPointInRectangle(labels, screen, projection, out var local);
                        entry.tag.anchoredPosition = local;
                    }
                }
                entry.tag.gameObject.SetActive(visible);
            }
        }

        private RectTransform ScrollList(RectTransform parent, Vector2 min, Vector2 max)
        {
            var view = Rect("Scroll viewport", parent);
            Anchor(view, Vector2.zero, Vector2.one, min, max);
            view.gameObject.AddComponent<Image>().color = Color.clear;
            view.gameObject.AddComponent<RectMask2D>();
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = view;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 35;

            var content = Rect("Content", view);
            Anchor(content, Vector2.up, Vector2.one, Vector2.zero, Vector2.zero);
            content.pivot = new Vector2(0.5f, 1);
            var stack = content.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.padding = new RectOffset(0, 0, 0, 8);
            stack.spacing = 9;
            stack.childControlWidth = true;
            stack.childControlHeight = true;
            stack.childForceExpandWidth = true;
            stack.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            return content;
        }

        private void AddLine(RectTransform parent, string text, int size = 23)
        {
            var line = Label(parent, text, size);
            line.gameObject.AddComponent<LayoutElement>().minHeight = size + 8;
            line.horizontalOverflow = HorizontalWrapMode.Wrap;
            line.resizeTextForBestFit = false;
            line.verticalOverflow = VerticalWrapMode.Overflow;
        }

        private RectTransform Button(RectTransform parent, string text, Action action)
        {
            var rect = Panel(text, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var image = rect.GetComponent<Image>();
            image.sprite = null;
            image.type = Image.Type.Simple;
            image.color = ButtonColor;
            UiKit.Skin(image, "Vermilion");
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(1, .86f, .75f);
            colors.pressedColor = new Color(.72f, .63f, .56f);
            button.colors = colors;
            rect.gameObject.AddComponent<UiHoverSound>();
            button.onClick.AddListener(() =>
            {
                UiSfx.Play("click");
                action?.Invoke();
            });
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = 53;
            var label = Label(rect, text, 22, TextAnchor.MiddleCenter);
            label.color = new Color(.98f, .92f, .81f);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = UiKit.MinBody;
            label.resizeTextMaxSize = 22;
            Fill(label.rectTransform, 4);
            return rect;
        }

        private Text Label(RectTransform parent, string content, int size, TextAnchor alignment = TextAnchor.UpperLeft)
        {
            size = UiKit.Readable(size);
            var text = Rect("Text", parent).gameObject.AddComponent<Text>();
            text.font = UiKit.Font(size >= 28 ? "Titles" : "Interface", font, content);
            text.fontSize = size;
            text.alignment = alignment;
            text.color = Ink;
            text.raycastTarget = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = UiKit.MinBody;
            text.resizeTextMaxSize = size;
            // With the 18px floor a label may not shrink to fit; let it draw rather than silently truncate.
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = content;
            CjkKinsoku.Attach(text);
            return text;
        }

        private static void Clear(RectTransform parent)
        {
            foreach (Transform child in parent)
            {
                child.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(child.gameObject);
            }
            parent.anchoredPosition = Vector2.zero;
        }

        private RectTransform Panel(string name, RectTransform parent, Vector2 a, Vector2 b,
            Vector2 min, Vector2 max, bool blocksClicks = true)
        {
            var rect = Rect(name, parent);
            Anchor(rect, a, b, min, max);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = UiKit.Sprite("Paper") ?? Paper();
            image.type = Image.Type.Sliced;
            image.color = Color.white;
            image.raycastTarget = blocksClicks;
            return rect;
        }

        private static RectTransform Rect(string name, RectTransform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Fill(RectTransform rect, float padding = 0) =>
            Anchor(rect, Vector2.zero, Vector2.one, Vector2.one * padding, Vector2.one * -padding);

        private static void Anchor(RectTransform rect, Vector2 a, Vector2 b, Vector2 min, Vector2 max)
        {
            rect.anchorMin = a;
            rect.anchorMax = b;
            rect.offsetMin = min;
            rect.offsetMax = max;
        }
    }
}
