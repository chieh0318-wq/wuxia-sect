using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    /// <summary>Row payload for the full-width Koei-style Excel roster table.</summary>
    internal sealed class RosterTableRow
    {
        public StoryCharacter person;
        public int kind;
        public string roleText, martialRank, loyaltyText, lifeSummary, statusText, bottomSummary;
        public int power;
        public int[] attrs;
        public bool acted;
    }

    /// <summary>Everything the 江湖人物 dossier shows for the selected character.</summary>
    internal sealed class CharacterDossier
    {
        public StoryCharacter person;
        public string faction, stance, arts, biography, bond, talents, study;
        public string[] artIds;
        public GameState artState;
        public string[] talentIds; // v1126e #3: hover / click the 天賦 lines for exact effects
        public SkillLine[] lines;
        public SkillProgress[] skillLevels;
        public int relation, kind = 2;
        public int[] attrs;
        public bool estimated;
        public (string label, System.Action run)[] actions;
    }

    public sealed partial class SectUI
    {
        private void CharacterEquipment(string portrait, string gender, string weapon, string[] gear = null,
            GameState state = null, string memberId = null, Action<string> onSlotClick = null, string flashSlot = null)
        {
            var row = CreationRow("裝備", 316);
            var member = state == null || string.IsNullOrEmpty(memberId) || memberId == GameState.HeroId
                ? null : state.Disciples.Find(d => d?.id == memberId);

            int maxGrade = 0, wornCount = 0;
            var wornBySlot = new GearItem[GameState.GearSlots.Length];
            var availBySlot = new int[GameState.GearSlots.Length];
            for (int i = 0; i < GameState.GearSlots.Length; i++)
            {
                string s = GameState.GearSlots[i];
                wornBySlot[i] = state?.Equipped(s, member);
                if (wornBySlot[i] != null)
                {
                    wornCount++;
                    maxGrade = Mathf.Max(maxGrade, GameState.GearGradeIndex(wornBySlot[i].grade));
                }
                if (state?.Story?.armoury != null)
                    availBySlot[i] = state.Story.armoury.Count(item => item != null && item.slot == s);
            }

            // Quality aura halo behind the central portrait frame (Option A paper-doll showcase).
            Color auraColor = maxGrade switch
            {
                4 => new Color(0.96f, 0.78f, 0.33f, 0.90f),
                3 => new Color(0.78f, 0.55f, 1.00f, 0.85f),
                2 => new Color(0.36f, 0.72f, 1.00f, 0.80f),
                1 => new Color(0.42f, 0.87f, 0.56f, 0.75f),
                _ => UiKit.AntiqueGold
            };
            if (maxGrade >= 1 || !string.IsNullOrEmpty(flashSlot))
            {
                var halo = Rect("靈韻光環", row);
                Anchor(halo, new(.5f, .5f), new(.5f, .5f), new(-122, -160), new(122, 160));
                var hImg = halo.gameObject.AddComponent<Image>();
                hImg.color = new Color(auraColor.r, auraColor.g, auraColor.b, maxGrade >= 3 ? 0.30f : 0.18f);
                hImg.raycastTarget = false;
                if (!string.IsNullOrEmpty(flashSlot))
                    halo.gameObject.AddComponent<EquipFlashAnim>();
            }

            // Gold silk connector lines from each of the 6 slots inward to the portrait frame.
            for (int i = 0; i < 6; i++)
            {
                bool right = i >= 3;
                int idx = i % 3;
                float centerY = -55f - 99f * idx;
                var line = Rect("部位連線_" + i, row);
                if (right)
                    Anchor(line, new(.5f, 1), new(.5f, 1), new(114, centerY - 1f), new(134, centerY + 1f));
                else
                    Anchor(line, new(.5f, 1), new(.5f, 1), new(-134, centerY - 1f), new(-114, centerY + 1f));
                var lImg = line.gameObject.AddComponent<Image>();
                lImg.color = wornBySlot[i] != null ? auraColor : new Color(0.55f, 0.45f, 0.28f, 0.38f);
                lImg.raycastTarget = false;
            }

            var frame = Rect("肖像裱框", row);
            // Exact 3:4 portrait frame (228 x 304) — eliminates squishing & dark letterboxing
            Anchor(frame, new(.5f, .5f), new(.5f, .5f), new(-114, -152), new(114, 152));
            var backing = frame.gameObject.AddComponent<Image>();
            backing.color = auraColor;
            backing.raycastTarget = false;
            var inset = Rect("肖像內框", frame);
            Fill(inset, 4);
            var art = Rect("人物肖像", inset);
            Fill(art);
            var texture = PortraitService.Resolve(portrait, gender);
            var raw = AddImage(art, texture);
            FitCover(raw, texture, 220f / 296f);

            var countTag = Rect("穿戴數", frame);
            Anchor(countTag, new(0, 0), new(1, 0), new(16, 6), new(-16, 28));
            var ctImg = countTag.gameObject.AddComponent<Image>();
            ctImg.color = new Color(0.055f, 0.078f, 0.118f, 0.86f);
            ctImg.raycastTarget = false;
            int availTotal = availBySlot != null ? availBySlot.Sum() : 0;
            var ctLbl = Label(countTag,
                availTotal > 0 ? $"已裝 {wornCount}／6・點部位換裝（庫存 {availTotal}）" : $"已裝 {wornCount}／6・點部位可卸下",
                13, TextAnchor.MiddleCenter);
            ctLbl.color = maxGrade >= 1 ? auraColor : KoeiUiKit.IvoryMuted;
            ctLbl.resizeTextForBestFit = true;
            ctLbl.resizeTextMinSize = 11;
            ctLbl.resizeTextMaxSize = 13;
            Fill(ctLbl.rectTransform, 1);

            string weaponName = RankSystem.Catalog.breakthroughs?.FirstOrDefault(
                entry => entry.id == weapon && entry.type == "weapon")?.name ?? weapon;
            string Worn(int index) => gear != null && index < gear.Length ? gear[index] : null;
            Slot("武器", Worn(0) ?? weaponName, false, 0, wornBySlot[0], availBySlot[0]);
            Slot("護腕", Worn(1), false, 1, wornBySlot[1], availBySlot[1]);
            Slot("飾品", Worn(2), false, 2, wornBySlot[2], availBySlot[2]);
            Slot("冠帽", Worn(3), true, 0, wornBySlot[3], availBySlot[3]);
            Slot("衣袍", Worn(4), true, 1, wornBySlot[4], availBySlot[4]);
            Slot("履靴", Worn(5), true, 2, wornBySlot[5], availBySlot[5]);

            void Slot(string label, string item, bool right, int index, GearItem wornItem, int availCount)
            {
                float top = -8 - 99 * index;
                var slot = onSlotClick != null ? Button(row, "", () => onSlotClick(label)) : Rect(label, row);
                slot.name = "裝備槽_" + label;
                if (right)
                    Anchor(slot, new(.5f, 1), Vector2.one, new(134, top - 94), new(-18, top));
                else
                    Anchor(slot, Vector2.up, new(.5f, 1), new(18, top - 94), new(-134, top));

                var slotImg = slot.GetComponent<Image>() ?? slot.gameObject.AddComponent<Image>();
                slotImg.sprite = null;
                slotImg.type = Image.Type.Simple;
                slotImg.color = wornItem != null ? KoeiUiKit.IndigoDeep : new Color(0.08f, 0.09f, 0.12f, 0.78f);
                Color gradeColor = wornItem != null ? GameState.GearGradeColor(wornItem.grade) : KoeiUiKit.GoldLine;
                KoeiUiKit.AddKoeiCorners(slot, 8, wornItem != null ? 1.8f : 1.2f, gradeColor);
                UiKit.AccentStripe(slot, wornItem != null ? gradeColor : new Color(0.35f, 0.32f, 0.28f, 0.55f), 4);
                if (label == flashSlot)
                    slot.gameObject.AddComponent<EquipFlashAnim>();

                var slotTex = UiKit.Icon(GameState.GearIconFor(wornItem, label));
                if (slotTex != null)
                {
                    var ic = Rect("SlotIcon", slot);
                    Anchor(ic, new(0, .5f), new(0, .5f), new(14, -32), new(78, 32));
                    var icRaw = AddImage(ic, slotTex);
                    if (wornItem == null && string.IsNullOrEmpty(item))
                        icRaw.color = new Color(0.60f, 0.56f, 0.48f, 0.50f);
                }
                int textLeft = slotTex != null ? 88 : 8;
                string titleStr = wornItem != null ? $"{label} 【{wornItem.grade}】" : label;
                var heading = Label(slot, titleStr, 21, slotTex != null ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
                heading.color = wornItem != null ? gradeColor : KoeiUiKit.GoldMuted;
                heading.fontStyle = FontStyle.Bold;
                heading.resizeTextMinSize = 15;
                heading.resizeTextMaxSize = 21;
                Anchor(heading.rectTransform, Vector2.up, Vector2.one, new(textLeft, -40), new(availCount > 0 ? -74 : -10, -8));

                string valueText = string.IsNullOrEmpty(item) ? (onSlotClick != null ? "未裝備（點擊穿戴）" : "未裝備") : item;
                if (label == "武器" && wornItem != null && wornItem.EffectiveWeaponKind is string wk)
                {
                    string majorLine = state == null ? null
                        : (memberId == GameState.HeroId ? state.Protagonist.major
                            : RankSystem.BestCombat(state.MemberLines(memberId))?.id);
                    string studyLine = state?.CurrentStudyLine(memberId)?.id;
                    bool hasMatchingLine = state != null && (majorLine == wk || studyLine == wk);
                    string wildArt = (majorLine == "qinggong" || studyLine == "qinggong") ? "輕功"
                        : (majorLine == "neigong" || studyLine == "neigong") ? "內功" : null;
                    string affTag = hasMatchingLine
                        ? $"<color=#F2D27A>★稱手：{GearItem.WeaponKindLabel(wk)}威力+15%・命中+5%</color>"
                        : wildArt != null
                            ? $"<color=#8BE0A8>★百搭：{wildArt}威力+8%</color>"
                            : $"<color=#A9A49A>契合：{GearItem.WeaponKindLabel(wk)}（此人僅享基礎能力）</color>";
                    valueText = $"{wornItem.name}\n{wornItem.BaseStats}\n{affTag}";
                }
                var value = Label(slot, valueText,
                    18, slotTex != null ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter);
                value.supportRichText = true;
                value.color = string.IsNullOrEmpty(item) ? KoeiUiKit.IvoryMuted : KoeiUiKit.Ivory;
                value.resizeTextMinSize = 11;
                value.resizeTextMaxSize = label == "武器" && wornItem != null ? 15 : 18;
                Anchor(value.rectTransform, Vector2.zero, Vector2.right,
                    new(textLeft, label == "武器" && wornItem != null ? 4 : 8),
                    new(-10, label == "武器" && wornItem != null ? 56 : 52));
                if (wornItem != null)
                {
                    var capturedWorn = wornItem;
                    TalentChip(slot, () =>
                    {
                        string tip = $"【{capturedWorn.grade}】{capturedWorn.name}（{capturedWorn.slot}）\n{capturedWorn.Stats}";
                        if (capturedWorn.slot == "武器")
                            tip += "\n軟契合說明：基礎屬性全武學通用；對應兵器系招式額外威力 +15%、命中 +5%；輕功／內功招式任意武器皆享威力 +8%。";
                        return tip;
                    }, clickable: false);
                }

                if (availCount > 0 && onSlotClick != null)
                {
                    var pill = Rect("AvailPill", slot);
                    Anchor(pill, Vector2.one, Vector2.one, new(-72, -32), new(-8, -10));
                    var pImg = pill.gameObject.AddComponent<Image>();
                    pImg.color = new Color(0.11f, 0.36f, 0.23f, 0.94f);
                    pImg.raycastTarget = false;
                    var pLbl = Label(pill, $"可換 {availCount}", 13, TextAnchor.MiddleCenter);
                    pLbl.color = KoeiUiKit.Emerald;
                    pLbl.fontStyle = FontStyle.Bold;
                    pLbl.resizeTextMinSize = 11;
                    pLbl.resizeTextMaxSize = 13;
                    Fill(pLbl.rectTransform, 1);
                }
            }
        }

        private sealed class EquipFlashAnim : MonoBehaviour
        {
            private float elapsed;
            private const float Duration = 0.45f;

            private void Update()
            {
                elapsed += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                float t = Mathf.Clamp01(elapsed / Duration);
                float pulse = 1f + Mathf.Sin(t * Mathf.PI) * 0.07f;
                transform.localScale = new Vector3(pulse, pulse, 1f);
                if (t >= 1f)
                {
                    transform.localScale = Vector3.one;
                    Destroy(this);
                }
            }
        }

        private float rosterScroll = 1;
        private int rosterFilter = -1;

        /// <summary>
        /// 江湖人物 — Koei-style master/detail view: category tabs on top, a scrollable two-column roster on the
        /// left (44%) and an always-visible dossier of the selected character on the right (56%).
        /// </summary>
        internal void ShowDirectory(string[] filters, int selected, Action<int> filter,
            StoryCharacter[] people, int[] kinds, string[] factionNames, int focus, Action<int> choose, CharacterDossier dossier,
            string heading = "江湖人物", string[] lifeSkills = null, Action closed = null, GameState rosterState = null,
            string[] sortLabels = null, int sortIndex = 0, bool sortDesc = true, Action<int> onSort = null, string[] statSummaries = null,
            RosterTableRow[] tableRows = null, Action openDossier = null)
        {
            bool sameFilter = rosterFilter == selected && rosterHeading == heading;
            float keepScroll = sameFilter ? rosterScroll : 1;
            rosterFilter = selected;
            rosterHeading = heading;
            ShowCreation(heading, Array.Empty<string>(),
                new[] { ("關閉", (Action)(() => { rosterFilter = -1; closed?.Invoke(); CloseModal(force: true); })) }, null);
            Anchor(modalCard, tableRows != null ? new(.02f, .02f) : new(.03f, .025f),
                tableRows != null ? new(.98f, .98f) : new(.97f, .975f), Vector2.zero, Vector2.zero);
            characterDecoration = Rect("人物總覽", modalCard);
            Fill(characterDecoration);
            var tabs = Rect("人物分類", characterDecoration);
            Anchor(tabs, Vector2.up, Vector2.one, new(32, -158), new(-32, -106));
            var tabsLayout = tabs.gameObject.AddComponent<HorizontalLayoutGroup>();
            tabsLayout.spacing = 10;
            tabsLayout.childControlWidth = tabsLayout.childControlHeight = true;
            tabsLayout.childForceExpandWidth = tabsLayout.childForceExpandHeight = true;
            for (int index = 0; index < filters.Length; index++)
            {
                int category = index;
                var tab = Button(tabs, filters[index], () => filter(category));
                bool active = index == selected;
                UiKit.Skin(tab.GetComponent<Image>(), active ? "Selected" : "Wood");
                var caption = tab.GetComponentInChildren<Text>();
                caption.fontSize = caption.resizeTextMaxSize = 20;
                caption.color = active ? UiKit.HeaderGold : new Color(.88f, .80f, .66f);
                if (active) caption.fontStyle = FontStyle.Bold;
            }

            if (tableRows != null)
            {
                RenderExcelRoster(tableRows, focus, choose, dossier, sortLabels, sortIndex, sortDesc, onSort, openDossier, keepScroll);
                return;
            }

            bool hasSort = sortLabels?.Length > 0 && onSort != null;
            if (hasSort)
            {
                var sortBar = Rect("名冊排序", characterDecoration);
                Anchor(sortBar, Vector2.up, new(.44f, 1), new(36, -234), new(-8, -172));
                var sortCol = sortBar.gameObject.AddComponent<VerticalLayoutGroup>();
                sortCol.spacing = 4;
                sortCol.childControlWidth = sortCol.childControlHeight = true;
                sortCol.childForceExpandWidth = sortCol.childForceExpandHeight = true;
                int split = Mathf.Min(6, sortLabels.Length);
                for (int r = 0; r < (sortLabels.Length > split ? 2 : 1); r++)
                {
                    int start = r == 0 ? 0 : split;
                    int end = r == 0 ? split : sortLabels.Length;
                    var rowBar = Rect($"排序列_{r}", sortBar);
                    var rowLay = rowBar.gameObject.AddComponent<HorizontalLayoutGroup>();
                    rowLay.spacing = 4;
                    rowLay.childControlWidth = rowLay.childControlHeight = true;
                    rowLay.childForceExpandWidth = rowLay.childForceExpandHeight = true;
                    for (int sIdx = start; sIdx < end; sIdx++)
                    {
                        int captured = sIdx;
                        bool active = sIdx == sortIndex;
                        string arrow = active && sIdx > 0 ? (sortDesc ? "▼" : "▲") : "";
                        var chip = Button(rowBar, sortLabels[sIdx] + arrow, () =>
                        {
                            rosterScroll = 1;
                            onSort(captured);
                        });
                        UiKit.Skin(chip.GetComponent<Image>(), active ? "Selected" : "Wood");
                        var lbl = chip.GetComponentInChildren<Text>();
                        lbl.fontSize = 15;
                        lbl.resizeTextForBestFit = true;
                        lbl.resizeTextMinSize = 11;
                        lbl.resizeTextMaxSize = 15;
                        lbl.color = active ? UiKit.HeaderGold : new Color(.88f, .80f, .66f);
                        if (active) lbl.fontStyle = FontStyle.Bold;
                    }
                }
            }

            float listTop = hasSort ? -242 : -176;
            float inner = modalCard.rect.width - 72;
            float rosterWidth = inner * .44f - 26;
            var viewport = (RectTransform)modalList.parent;
            Anchor(viewport, Vector2.zero, new(.44f, 1), new(36, 88), new(-8, listTop));
            AttachScrollbar(viewport, characterDecoration, new(.44f, 0), new(-4, 88), new(8, listTop));
            creationListWidth = rosterWidth;
            if (people.Length == 0)
                AddLine(modalList, "此類人物暫無紀錄。");
            else
            {
                int columns = kinds?.Any(kind => kind is 0 or 3) == true ? 1 : 2;
                int cardH = columns == 1 ? 236 : 170;
                CreationGrid(columns, (people.Length + columns - 1) / columns, cardH);
                for (int index = 0; index < people.Length; index++)
                    RosterCard(people[index], kinds != null && index < kinds.Length ? kinds[index] : 2, index == focus, index,
                        factionNames != null && index < factionNames.Length ? factionNames[index] : people[index].faction,
                        lifeSkills != null && index < lifeSkills.Length ? lifeSkills[index] : null,
                        statSummaries != null && index < statSummaries.Length ? statSummaries[index] : null);
                Canvas.ForceUpdateCanvases();
                viewport.GetComponent<ScrollRect>().verticalNormalizedPosition = Mathf.Clamp01(keepScroll);
            }
            var sheet = Panel("人物卷宗", characterDecoration, new(.44f, 0), Vector2.one, new(22, 88), new(-36, -176), false);
            UiKit.Skin(sheet.GetComponent<Image>(), "Lacquer");
            if (dossier?.person == null)
            {
                var none = Label(sheet, "請於左側名冊點選人物。", 24, TextAnchor.MiddleCenter);
                none.color = CardMuted;
                Fill(none.rectTransform, 30);
                return;
            }
            Dossier(sheet, dossier);

            void RosterCard(StoryCharacter person, int kind, bool active, int index, string factionName, string life, string statLine)
            {
                var card = Button(creationGrid, "", () =>
                {
                    rosterScroll = viewport.GetComponent<ScrollRect>().verticalNormalizedPosition;
                    choose(index);
                });
                card.name = person.name ?? person.id;
                UiKit.Skin(card.GetComponent<Image>(), active ? "Selected" : "Wood");
                if (active)
                {
                    var glow = card.gameObject.AddComponent<Outline>();
                    glow.effectColor = new Color(.93f, .76f, .40f, .95f);
                    glow.effectDistance = new Vector2(3, 3);
                }
                UiKit.AccentStripe(card, KindColor(kind));
                if (kind == 3)
                {
                    // v1125 #13: the hero's own card wears a double gold frame so it stands out in 師門 / 本門.
                    var frame = card.gameObject.GetComponent<Outline>() ?? card.gameObject.AddComponent<Outline>();
                    frame.effectColor = new Color(1f, .82f, .36f, 1f);
                    frame.effectDistance = new Vector2(4, 4);
                    GoldFrame(card, 3, 2, new Color(1f, .84f, .42f));
                }
                var texture = PortraitService.Resolve(person.portrait ?? person.id, person.gender);
                MapUi.Portrait(card, texture, 18, 12, 84, 108);
                var name = Label(card, person.name ?? person.id, 22, TextAnchor.MiddleLeft);
                name.font = UiKit.Font("Names", font, name.text);
                name.fontStyle = FontStyle.Bold;
                name.color = active ? UiKit.HeaderGold : CardText;
                Anchor(name.rectTransform, Vector2.up, Vector2.one, new(114, -46), new(-82, -10));
                string role = person.title ?? person.role ?? "";
                var badge = Panel("身分", card, Vector2.up, Vector2.one, new(114, -84), new(-12, -52), false);
                UiKit.Skin(badge.GetComponent<Image>(), "Jade");
                var roleText = Label(badge, string.IsNullOrEmpty(role) ? "江湖人士" : role, 18, TextAnchor.MiddleLeft);
                roleText.color = new Color(.86f, .93f, .86f);
                Anchor(roleText.rectTransform, Vector2.zero, Vector2.one, new(10, 0), new(-6, 0));
                // Key-stat summary strip (power / potential / standout attributes).
                bool own = kind is 0 or 3 && !string.IsNullOrEmpty(life);
                if (!string.IsNullOrEmpty(statLine))
                {
                    var keyStat = Label(card, statLine, 16, TextAnchor.MiddleLeft);
                    keyStat.supportRichText = true;
                    keyStat.color = CardText;
                    keyStat.resizeTextForBestFit = true;
                    keyStat.resizeTextMinSize = 12;
                    keyStat.resizeTextMaxSize = 16;
                    if (own)
                        Anchor(keyStat.rectTransform, Vector2.up, Vector2.one, new(18, -148), new(-12, -120));
                    else
                        Anchor(keyStat.rectTransform, Vector2.zero, Vector2.right, new(18, 8), new(-12, 34));
                }
                // The full martial and life lists wrap below the portrait.
                var faction = Label(card, own ? life : factionName ?? "", own ? 17 : 18, own ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft);
                faction.color = own ? new Color(.78f, .88f, .74f) : CardMuted;
                faction.resizeTextMinSize = 14;
                if (own)
                    Anchor(faction.rectTransform, Vector2.zero, Vector2.right, new(18, 6), new(-12, string.IsNullOrEmpty(statLine) ? 102 : 84));
                else
                    Anchor(faction.rectTransform, Vector2.zero, Vector2.right, new(114, string.IsNullOrEmpty(statLine) ? 8 : 34), new(-12, string.IsNullOrEmpty(statLine) ? 40 : 62));
                RankSeal(card, person.rank, person.cap, new(-76, -48), new(-10, -10), 22);
                card.GetComponentInChildren<Text>().text = "";
                if (rosterState != null &&
                    (person.id == GameState.HeroId || rosterState.Disciples.Any(member => member?.id == person.id)))
                {
                    bool used = AssignmentSystem.Remaining(rosterState, person.id) == 0;
                    string tags = string.Join("・", new[] { rosterState.LocationStatus(person.id), used ? ActedTag : null }
                        .Where(tag => tag != null));
                    if (tags.Length > 0)
                    {
                        var status = Label(card, tags, 18, TextAnchor.MiddleRight);
                        status.color = used ? UiKit.HeaderGold : CardMuted;
                        Anchor(status.rectTransform, Vector2.up, Vector2.one, new(114, -118), new(-12, -90));
                    }
                    if (used) MarkActedRow(card);
                }
            }
        }

        private const string ActedTag = "本旬已行動";

        private static void MarkActedRow(RectTransform row) => UiKit.AccentStripe(row, UiKit.HeaderGold, 4).name = "本旬已行動標記";

        private string rosterHeading;

        private static Color KindColor(int kind) => kind switch
        {
            3 => UiKit.HeaderGold,
            0 => UiKit.JadeAccent,
            1 => UiKit.Crimson,
            _ => UiKit.GoldAccent
        };

        /// <summary>Colored martial rank seal (e.g. "SS") anchored to the top-right of <paramref name="parent"/>.</summary>
        private void RankSeal(RectTransform parent, string rank, string cap, Vector2 min, Vector2 max, int size)
        {
            bool known = RankSystem.Order(rank) >= 0;
            var seal = Rect("武學印", parent);
            Anchor(seal, Vector2.one, Vector2.one, min, max);
            var ink = seal.gameObject.AddComponent<Image>();
            var tint = known ? RankSystem.Color(rank) : new Color(.45f, .40f, .34f);
            ink.color = Color.Lerp(tint, Color.black, .45f);
            ink.raycastTarget = false;
            var rim = seal.gameObject.AddComponent<Outline>();
            rim.effectColor = Color.Lerp(tint, Color.white, .25f);
            rim.effectDistance = new Vector2(2, 2);
            var text = Label(seal, known ? rank : "？", size, TextAnchor.MiddleCenter);
            text.color = Color.Lerp(tint, Color.white, .55f);
            text.font = UiKit.Font("Numbers", font, text.text);
            text.fontStyle = FontStyle.Bold;
            Fill(text.rectTransform, 2);
        }

        private static void AttachScrollbar(RectTransform viewport, RectTransform parent, Vector2 anchor, Vector2 min, Vector2 max)
        {
            var track = Rect("名冊捲軸", parent);
            Anchor(track, anchor, new(anchor.x, 1), min, max);
            track.gameObject.AddComponent<Image>().color = new Color(.36f, .27f, .18f, .30f);
            var slide = Rect("捲軸範圍", track);
            Fill(slide);
            var thumb = Rect("捲軸滑塊", slide);
            Fill(thumb);
            var grip = thumb.gameObject.AddComponent<Image>();
            grip.color = UiKit.Crimson;
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.targetGraphic = grip;
            bar.handleRect = thumb;
            var scroll = viewport.GetComponent<ScrollRect>();
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
        }

        /// <summary>Right-hand dossier: large framed portrait, identity, seven attributes, arts, biography and actions.</summary>
        private void Dossier(RectTransform sheet, CharacterDossier info)
        {
            var person = info.person;
            const float pad = 30, portraitW = 240, portraitH = 320;
            var frame = Rect("卷宗肖像框", sheet);
            Anchor(frame, Vector2.up, Vector2.up, new(pad - 6, -pad - portraitH - 6), new(pad + portraitW + 6, -pad + 6));
            frame.gameObject.AddComponent<Image>().color = UiKit.AntiqueGold;
            var texture = PortraitService.Resolve(person.portrait ?? person.id, person.gender);
            MapUi.Portrait(frame, texture, 3, 3, portraitW + 6, portraitH + 6);

            float x = pad + portraitW + 28;
            float y = -pad + 2;
            var name = Label(sheet, person.name ?? person.id, 32, TextAnchor.MiddleLeft);
            name.font = UiKit.Font("Names", font, name.text);
            name.fontStyle = FontStyle.Bold;
            name.color = UiKit.HeaderGold;
            Anchor(name.rectTransform, Vector2.up, Vector2.one, new(x, y - 44), new(-150, y));
            RankSeal(sheet, person.rank, person.cap, new(-136, -pad - 50), new(-pad, -pad - 2), 26);
            var capLabel = Label(sheet, "武學品階", 18, TextAnchor.MiddleRight);
            capLabel.color = CardMuted;
            Anchor(capLabel.rectTransform, Vector2.one, Vector2.one, new(-300, -pad - 84), new(-pad, -pad - 56));
            y -= 50;
            string courtesy = string.Join("　", new[]
            {
                string.IsNullOrEmpty(person.courtesy) ? null : "字 " + person.courtesy, person.title ?? person.role
            }.Where(value => !string.IsNullOrWhiteSpace(value)));
            Line(string.IsNullOrEmpty(courtesy) ? "江湖人士" : courtesy, 22, CardGold, 32);
            Line(string.Join("　", new[]
            {
                person.gender, person.age > 0 ? $"{person.age} 歲" : "年歲不詳", info.relation == 0 ? null : $"好感 {info.relation:+0;-0}"
            }.Where(value => !string.IsNullOrWhiteSpace(value))), 18, CardText, 28);
            var badges = Rect("勢力立場", sheet);
            Anchor(badges, Vector2.up, Vector2.one, new(x, y - 36), new(-pad, y));
            var badgeRow = badges.gameObject.AddComponent<HorizontalLayoutGroup>();
            badgeRow.spacing = 10;
            badgeRow.childControlWidth = badgeRow.childControlHeight = true;
            badgeRow.childForceExpandWidth = false;
            badgeRow.childForceExpandHeight = true;
            Pill(badges, string.IsNullOrEmpty(info.faction) ? "無門無派" : info.faction, UiKit.GoldAccent);
            if (!string.IsNullOrEmpty(info.stance)) Pill(badges, info.stance, KindColor(info.kind));
            y -= 50;

            // Seven-attribute bar grid in two columns beside the portrait.
            var attrs = AttributeSystem.Normalize(info.attrs);
            for (int index = 0; index < AttributeSystem.Count; index++)
            {
                int column = index % 2, attrRow = index / 2;
                var cell = Rect(AttributeSystem.Names[index], sheet);
                float top = y - attrRow * 34;
                Anchor(cell, Vector2.up, Vector2.one, new(x, top - 30), new(-pad, top));
                var half = Rect("欄", cell);
                Anchor(half, new(column * .5f, 0), new((column + 1) * .5f, 1), new(column == 0 ? 0 : 10, 0), new(column == 0 ? -10 : 0, 0));
                var label = Label(half, AttributeSystem.Names[index], 18, TextAnchor.MiddleLeft);
                label.color = CardMuted;
                Anchor(label.rectTransform, Vector2.zero, new(0, 1), Vector2.zero, new(48, 0));
                var value = Label(half, attrs[index].ToString(), 20, TextAnchor.MiddleRight);
                value.color = attrs[index] >= 15 ? CardGold : attrs[index] < AttributeSystem.Base ? CardLow : CardText;
                value.font = UiKit.Font("Numbers", font, value.text);
                Anchor(value.rectTransform, new(1, 0), Vector2.one, new(-34, 0), Vector2.zero);
                CardBar(half, 54, -11, -40, 9, attrs[index] / (float)AttributeSystem.Max,
                    Color.Lerp(AttributeSystem.Tints[index], Color.white, .2f));
                // v1126b 決定 1: hovering lists every per-point effect (a clear image catches the pointer).
                half.gameObject.AddComponent<Image>().color = Color.clear;
                int slot = index, shown = attrs[index];
                AttributeHover(half, slot, () => shown);
            }
            if (info.estimated)
            {
                var note = Label(sheet, "屬性係據江湖傳聞推估", 18, TextAnchor.MiddleRight);
                note.color = new Color(.62f, .55f, .44f);
                float noteTop = y - 4 * 34 + 4;
                Anchor(note.rectTransform, Vector2.up, Vector2.one, new(x, noteTop - 28), new(-pad, noteTop));
            }

            // Lower half (v1126 #18): one scrolling column — arts and life skills (all of them), talents, biography
            // and the tie to the sect — so a long skill list can never sit on top of the 生平列傳 heading.
            float lower = -pad - portraitH - 20;
            Rule(lower - 2);
            var bio = ScrollList(sheet, new Vector2(pad, 84), new Vector2(-pad - 14, lower - 8));
            if (!string.IsNullOrEmpty(info.study)) BioLine(info.study, 21, CardGold);
            BioLine("拿手武學與技藝（移入或點擊看升級所需經驗）", 22, CardGold);
            foreach (string id in info.artIds ?? Array.Empty<string>())
                MartialArtListEntry(bio, id, info.lines, info.artState, info.person.id, CardText);
            var artsLine = BioLine(string.IsNullOrEmpty(info.arts) ? "尚無記載" : info.arts, 18, CardText);
            if (info.lines?.Length > 0)
            {
                var capturedLines = info.lines;
                var capturedSkillLevels = info.skillLevels;
                TalentChip(artsLine.rectTransform, () =>
                {
                    var rows = new List<string> { "【武學與生活技藝・升級／上限進度】" };
                    foreach (var l in capturedLines)
                    {
                        if (l == null) continue;
                        bool martial = RankSystem.IsCombat(l.id);
                        int r = RankSystem.Index(l.rank), c = RankSystem.Index(l.cap);
                        float prog = martial ? l.progress : info.artState?.WorkPractice(info.person.id, l.id)?.xp ?? 0;
                        int rNeed = martial ? BalanceV1126c.ProgressMaxFor(r) : BalanceV1126c.LifeProgressMaxFor(r);
                        int cNeed = martial ? RankSystem.CapProgressMaxFor(c) : RankSystem.LifeCapProgressMaxFor(c);
                        string rText = r < c ? $"升階 {prog:0.#}/{rNeed}"
                            : r < RankSystem.Count - 1 ? $"蘊蓄 {prog:0.#}" : "已達極境";
                        string cText = c < RankSystem.Count - 1 ? $"上限進度 {l.capProgress:0.#}/{cNeed}" : "上限已極";
                        rows.Add($"・{EffectText.LineName(l.id)} {l.rank}／{l.cap}　{rText}　{cText}");
                    }
                    if (capturedSkillLevels?.Length > 0)
                    {
                        rows.Add("── 已習 1～10 級功法 ──");
                        foreach (var sp in capturedSkillLevels)
                        {
                            var opt = SkillMastery.Find(sp?.id);
                            if (opt == null) continue;
                            string lvText = sp.level >= SkillMastery.MaxLevel
                                ? "第 10／10 級（圓滿）"
                                : $"第 {sp.level}／{SkillMastery.MaxLevel} 級（{sp.xp:0}/{SkillMastery.XpForNextLevel(sp.level, opt.cost)}）";
                            rows.Add($"・{opt.name}：{lvText}");
                        }
                    }
                    return string.Join("\n", rows);
                });
            }
            BioLine("天賦", 22, CardGold);
            var talentLine = BioLine(string.IsNullOrEmpty(info.talents) ? "尚無天賦記載。" : info.talents, 18, CardText);
            if (info.talentIds?.Length > 0)
            {
                talentLine.name = "天賦_卷宗";
                var ids = info.talentIds;
                TalentChip(talentLine.rectTransform, () => TalentTips.Text(ids));
            }
            BioLine("生平列傳", 22, CardGold);
            BioLine(string.IsNullOrWhiteSpace(info.biography) ? "生平未詳。" : info.biography, 18, CardText);
            BioLine("與本門淵源", 22, CardGold);
            BioLine(string.IsNullOrWhiteSpace(info.bond) ? "與本門尚無往來。" : info.bond, 18, CardText);
            var bottomPad = Rect("Bottom pad", bio);
            bottomPad.gameObject.AddComponent<LayoutElement>().minHeight = 20;

            var actions = Rect("卷宗行動", sheet);
            Anchor(actions, Vector2.zero, Vector2.right, new(pad, 18), new(-pad, 70));
            var row = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 10;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = true;
            foreach (var (label, run) in info.actions ?? Array.Empty<(string, Action)>())
            {
                var button = Button(actions, label, run);
                button.GetComponent<Button>().interactable = run != null;
                var caption = button.GetComponentInChildren<Text>();
                caption.fontSize = 18;
                caption.resizeTextForBestFit = true;
                caption.resizeTextMinSize = 13;
                caption.resizeTextMaxSize = 18;
                caption.color = UiKit.HeaderGold;
            }

            void Line(string text, int size, Color color, float height)
            {
                var line = Label(sheet, text, size, TextAnchor.MiddleLeft);
                line.color = color;
                Anchor(line.rectTransform, Vector2.up, Vector2.one, new(x, y - height), new(-pad, y));
                y -= height + 2;
            }
            void Rule(float top)
            {
                var rule = Rect("Rule", sheet);
                Anchor(rule, Vector2.up, Vector2.one, new(pad, top - 1), new(-pad, top));
                var ink = rule.gameObject.AddComponent<Image>();
                ink.color = new Color(.78f, .63f, .35f, .55f);
                ink.raycastTarget = false;
            }
            Text BioLine(string text, int size, Color color)
            {
                var line = Label(bio, text, size);
                line.color = color;
                line.gameObject.AddComponent<LayoutElement>().minHeight = size + 8;
                line.horizontalOverflow = HorizontalWrapMode.Wrap;
                line.verticalOverflow = VerticalWrapMode.Overflow;
                line.resizeTextForBestFit = false;
                line.lineSpacing = 1.15f;
                return line;
            }
        }

        private static readonly (float min, float max, TextAnchor align)[] ExcelCols =
        {
            (0.000f, 0.145f, TextAnchor.MiddleLeft),   // 0 人物
            (0.145f, 0.275f, TextAnchor.MiddleLeft),   // 1 身分／勢力
            (0.275f, 0.335f, TextAnchor.MiddleCenter), // 2 武學
            (0.335f, 0.400f, TextAnchor.MiddleCenter), // 3 戰力
            (0.400f, 0.444f, TextAnchor.MiddleCenter), // 4 武
            (0.444f, 0.488f, TextAnchor.MiddleCenter), // 5 身
            (0.488f, 0.532f, TextAnchor.MiddleCenter), // 6 骨
            (0.532f, 0.576f, TextAnchor.MiddleCenter), // 7 內
            (0.576f, 0.620f, TextAnchor.MiddleCenter), // 8 悟
            (0.620f, 0.664f, TextAnchor.MiddleCenter), // 9 魅
            (0.664f, 0.708f, TextAnchor.MiddleCenter), // 10 運
            (0.708f, 0.770f, TextAnchor.MiddleCenter), // 11 忠／好
            (0.770f, 0.900f, TextAnchor.MiddleLeft),   // 12 專長生活
            (0.900f, 1.000f, TextAnchor.MiddleCenter)  // 13 狀態
        };

        private void RenderExcelRoster(RosterTableRow[] rows, int focus, Action<int> choose, CharacterDossier dossier,
            string[] sortLabels, int sortIndex, bool sortDesc, Action<int> onSort, Action openDossier, float keepScroll)
        {
            var headerBar = Rect("表格表頭", characterDecoration);
            Anchor(headerBar, Vector2.up, Vector2.one, new(32, -206), new(-46, -166));
            var hBg = headerBar.gameObject.AddComponent<Image>();
            hBg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(headerBar, 6, 1.4f, KoeiUiKit.GoldAntique);

            string[] headers = sortLabels ?? new[] { "人物", "身分", "武學", "戰力", "武", "身", "骨", "內", "悟", "魅", "運", "忠／好", "專長生活", "狀態" };
            for (int c = 0; c < ExcelCols.Length && c < headers.Length; c++)
            {
                int colIdx = c;
                bool active = c == sortIndex;
                string arrow = active ? (sortDesc ? "▼" : "▲") : "";
                var colBtn = Button(headerBar, headers[c] + arrow, () =>
                {
                    rosterScroll = 1;
                    onSort?.Invoke(colIdx);
                });
                Anchor(colBtn, new(ExcelCols[c].min, 0), new(ExcelCols[c].max, 1), new(1, 2), new(-1, -2));
                var btnImg = colBtn.GetComponent<Image>();
                btnImg.sprite = null;
                btnImg.color = active ? new Color(0.36f, 0.16f, 0.14f, 0.94f) : new Color(0.08f, 0.11f, 0.18f, 0.80f);
                var lbl = colBtn.GetComponentInChildren<Text>();
                lbl.alignment = TextAnchor.MiddleCenter;
                lbl.fontSize = 17;
                lbl.resizeTextForBestFit = true;
                lbl.resizeTextMinSize = 12;
                lbl.resizeTextMaxSize = 17;
                lbl.color = active ? UiKit.HeaderGold : CardGold;
                lbl.fontStyle = FontStyle.Bold;
            }

            var viewport = (RectTransform)modalList.parent;
            Anchor(viewport, Vector2.zero, Vector2.one, new(32, 212), new(-46, -210));
            AttachScrollbar(viewport, characterDecoration, Vector2.right, new(-42, 212), new(-28, -210));
            creationListWidth = modalCard.rect.width - 78;

            if (rows.Length == 0)
            {
                AddLine(modalList, "此類人物暫無紀錄。");
            }
            else
            {
                CreationGrid(1, rows.Length, 50);
                for (int i = 0; i < rows.Length; i++)
                {
                    int rowIdx = i;
                    var r = rows[i];
                    bool selected = i == focus;
                    var rowBtn = Button(creationGrid, "", () =>
                    {
                        rosterScroll = viewport.GetComponent<ScrollRect>().verticalNormalizedPosition;
                        if (selected) openDossier?.Invoke();
                        else choose(rowIdx);
                    });
                    rowBtn.name = r.person.name ?? r.person.id;
                    rowBtn.GetComponentInChildren<Text>().text = "";
                    var rowImg = rowBtn.GetComponent<Image>();
                    rowImg.sprite = null;
                    rowImg.color = selected
                        ? new Color(0.38f, 0.18f, 0.14f, 0.96f)
                        : r.kind == 3
                            ? new Color(0.18f, 0.15f, 0.10f, 0.92f)
                            : i % 2 == 0
                                ? new Color(0.08f, 0.10f, 0.15f, 0.92f)
                                : new Color(0.11f, 0.13f, 0.19f, 0.92f);
                    UiKit.AccentStripe(rowBtn, KindColor(r.kind), 4);
                    if (selected)
                    {
                        var glow = rowBtn.gameObject.AddComponent<Outline>();
                        glow.effectColor = new Color(.95f, .78f, .40f, .98f);
                        glow.effectDistance = new Vector2(2, 2);
                    }
                    else if (r.kind == 3)
                    {
                        GoldFrame(rowBtn, 2, 1, new Color(0.92f, 0.75f, 0.36f, 0.75f));
                    }

                    // Col 0: mini portrait + name
                    var tex = PortraitService.Resolve(r.person.portrait ?? r.person.id, r.person.gender);
                    MapUi.Portrait(rowBtn, tex, 10, 4, 34, 42);
                    CellText(0, r.person.name ?? r.person.id, selected ? UiKit.HeaderGold : CardText, 18, bold: true, padLeft: 50, fontName: "Names");
                    // Col 1: role / faction
                    CellText(1, r.roleText ?? "", CardMuted, 15, padLeft: 6);
                    // Col 2: martial rank pill
                    var rankCell = Rect("RankCol", rowBtn);
                    Anchor(rankCell, new(ExcelCols[2].min, 0), new(ExcelCols[2].max, 1), new(8, 8), new(-8, -8));
                    bool known = RankSystem.Order(r.martialRank) >= 0;
                    var tint = known ? RankSystem.Color(r.martialRank) : new Color(.45f, .40f, .34f);
                    rankCell.gameObject.AddComponent<Image>().color = Color.Lerp(tint, Color.black, .42f);
                    var rLbl = Label(rankCell, known ? r.martialRank : "？", 16, TextAnchor.MiddleCenter);
                    rLbl.color = Color.Lerp(tint, Color.white, .6f);
                    rLbl.font = UiKit.Font("Numbers", font, rLbl.text);
                    rLbl.fontStyle = FontStyle.Bold;
                    Fill(rLbl.rectTransform, 1);
                    // Col 3: combat power
                    CellText(3, r.power.ToString(), sortIndex == 3 ? UiKit.HeaderGold : CardText, 17, bold: sortIndex == 3, fontName: "Numbers");
                    // Cols 4..10: 7 attributes
                    var attrs = AttributeSystem.Normalize(r.attrs);
                    for (int a = 0; a < AttributeSystem.Count; a++)
                    {
                        int val = attrs[a];
                        bool sortedCol = sortIndex == 4 + a;
                        Color cColor = sortedCol ? UiKit.HeaderGold
                            : val >= 15 ? CardGold
                            : val < AttributeSystem.Base ? CardLow : CardText;
                        CellText(4 + a, val.ToString(), cColor, 17, bold: sortedCol || val >= 15, fontName: "Numbers");
                    }
                    // Col 11: loyalty / relation
                    CellText(11, r.loyaltyText ?? "", sortIndex == 11 ? UiKit.HeaderGold : CardText, 15);
                    // Col 12: top production skill(s)
                    CellText(12, r.lifeSummary ?? "—", sortIndex == 12 ? UiKit.HeaderGold : new Color(.78f, .88f, .74f), 14, padLeft: 6);
                    // Col 13: status
                    CellText(13, r.statusText ?? "", r.acted ? UiKit.HeaderGold : CardGold, 16, bold: r.acted);
                    if (r.acted) MarkActedRow(rowBtn);

                    void CellText(int col, string text, Color color, int size, bool bold = false, int padLeft = 2, string fontName = null)
                    {
                        var cell = Rect($"C{col}", rowBtn);
                        Anchor(cell, new(ExcelCols[col].min, 0), new(ExcelCols[col].max, 1), new(padLeft, 2), new(-2, -2));
                        var lbl = Label(cell, text, size, ExcelCols[col].align);
                        lbl.color = color;
                        if (bold) lbl.fontStyle = FontStyle.Bold;
                        if (fontName != null) lbl.font = UiKit.Font(fontName, font, text);
                        lbl.resizeTextForBestFit = true;
                        lbl.resizeTextMinSize = 11;
                        lbl.resizeTextMaxSize = size;
                        Fill(lbl.rectTransform);
                    }
                }
                Canvas.ForceUpdateCanvases();
                viewport.GetComponent<ScrollRect>().verticalNormalizedPosition = Mathf.Clamp01(keepScroll);
            }

            // Bottom bar for the currently selected character.
            var bar = Panel("選中人物列", characterDecoration, Vector2.zero, Vector2.right, new(32, 82), new(-32, 202), false);
            UiKit.Skin(bar.GetComponent<Image>(), "Lacquer");
            bar.gameObject.AddComponent<RectMask2D>();
            KoeiUiKit.AddKoeiCorners(bar, 8, 1.5f, KoeiUiKit.GoldAntique);
            if (dossier?.person == null)
            {
                var empty = Label(bar, "請點選上方名冊列查看詳情與執行指令。", 20, TextAnchor.MiddleCenter);
                empty.color = CardMuted;
                Fill(empty.rectTransform, 12);
                return;
            }
            var sel = dossier.person;
            var selTex = PortraitService.Resolve(sel.portrait ?? sel.id, sel.gender);
            MapUi.Portrait(bar, selTex, 14, 12, 72, 96);
            var selTitle = Label(bar, $"{sel.name}　{sel.title ?? sel.role ?? ""}", 22, TextAnchor.MiddleLeft);
            selTitle.font = UiKit.Font("Names", font, selTitle.text);
            selTitle.fontStyle = FontStyle.Bold;
            selTitle.color = UiKit.HeaderGold;
            Anchor(selTitle.rectTransform, new(0, 1), new(.56f, 1), new(98, -42), new(-10, -10));

            string selDetail = rows.Length > focus && focus >= 0 ? rows[focus].bottomSummary : "";
            var selDesc = Label(bar, selDetail, 16, TextAnchor.UpperLeft);
            selDesc.color = CardText;
            selDesc.supportRichText = true;
            selDesc.verticalOverflow = VerticalWrapMode.Truncate;
            selDesc.resizeTextForBestFit = true;
            selDesc.resizeTextMinSize = 12;
            selDesc.resizeTextMaxSize = 16;
            Anchor(selDesc.rectTransform, new(0, 0), new(.56f, 1), new(98, 10), new(-10, -44));
            if (dossier.talentIds?.Length > 0)
            {
                var ids = dossier.talentIds;
                TalentChip(selDesc.rectTransform, () => TalentTips.Text(ids), clickable: false);
            }

            var actRow = Rect("快捷操作", bar);
            Anchor(actRow, new(.57f, 0), new(1, 1), new(6, 22), new(-16, -22));
            var actLayout = actRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            actLayout.spacing = 10;
            actLayout.childControlWidth = actLayout.childControlHeight = true;
            actLayout.childForceExpandWidth = actLayout.childForceExpandHeight = true;
            foreach (var (label, run) in dossier.actions ?? Array.Empty<(string, Action)>())
            {
                string btnLabel = label == "「列傳詳情」" ? "「完整卷宗」›" : label;
                Action btnRun = label == "「列傳詳情」" ? (openDossier ?? run) : run;
                var btn = Button(actRow, btnLabel, btnRun);
                btn.GetComponent<Button>().interactable = btnRun != null;
                var cap = btn.GetComponentInChildren<Text>();
                cap.fontSize = 18;
                cap.resizeTextForBestFit = true;
                cap.resizeTextMinSize = 13;
                cap.resizeTextMaxSize = 18;
                cap.color = UiKit.HeaderGold;
            }
        }

        internal void AddCharacterSwitcher(RectTransform parent, Vector2 minOff, Vector2 maxOff,
            (string label, Action run)? prevChar, (string label, Action run)? nextChar, string counterText)
        {
            if (!prevChar.HasValue && !nextChar.HasValue) return;
            var bar = Rect("人物切換列", parent);
            Anchor(bar, Vector2.one, Vector2.one, minOff, maxOff);
            var lay = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            lay.spacing = 6;
            lay.childControlWidth = lay.childControlHeight = true;
            lay.childForceExpandWidth = lay.childForceExpandHeight = true;

            if (prevChar.HasValue)
            {
                var pBtn = Button(bar, $"‹ {prevChar.Value.label}", prevChar.Value.run);
                UiKit.Skin(pBtn.GetComponent<Image>(), "Wood");
                var pLbl = pBtn.GetComponentInChildren<Text>();
                pLbl.fontSize = 15;
                pLbl.resizeTextForBestFit = true;
                pLbl.resizeTextMinSize = 11;
                pLbl.resizeTextMaxSize = 15;
                pLbl.color = CardGold;
            }
            if (!string.IsNullOrEmpty(counterText))
            {
                var cntBox = Rect("切換序號", bar);
                cntBox.gameObject.AddComponent<LayoutElement>().flexibleWidth = 0.5f;
                var cnt = Label(cntBox, counterText, 16, TextAnchor.MiddleCenter);
                cnt.color = CardText;
                cnt.font = UiKit.Font("Numbers", font, cnt.text);
                Fill(cnt.rectTransform);
            }
            if (nextChar.HasValue)
            {
                var nBtn = Button(bar, $"{nextChar.Value.label} ›", nextChar.Value.run);
                UiKit.Skin(nBtn.GetComponent<Image>(), "Wood");
                var nLbl = nBtn.GetComponentInChildren<Text>();
                nLbl.fontSize = 15;
                nLbl.resizeTextForBestFit = true;
                nLbl.resizeTextMinSize = 11;
                nLbl.resizeTextMaxSize = 15;
                nLbl.color = CardGold;
            }
        }

        internal void ShowDossierModal(CharacterDossier dossier, Action back,
            (string label, Action run)? prevChar = null, (string label, Action run)? nextChar = null, string counterText = null)
        {
            ShowCreation((dossier?.person?.name ?? "人物") + "・完整卷宗", Array.Empty<string>(),
                new[] { ("← 返回名錄總表", back) }, null);
            Anchor(modalCard, new(.10f, .03f), new(.90f, .97f), Vector2.zero, Vector2.zero);
            characterDecoration = Rect("完整卷宗殼", modalCard);
            Fill(characterDecoration);
            AddCharacterSwitcher(characterDecoration, new(-410, -78), new(-30, -32), prevChar, nextChar, counterText);
            var sheet = Panel("人物卷宗", characterDecoration, Vector2.zero, Vector2.one, new(30, 84), new(-30, -106), false);
            UiKit.Skin(sheet.GetComponent<Image>(), "Lacquer");
            if (dossier?.person != null)
                Dossier(sheet, dossier);
        }

        private void Pill(RectTransform parent, string text, Color accent)
        {
            var pill = Rect(text, parent);
            var image = pill.gameObject.AddComponent<Image>();
            image.color = Color.Lerp(accent, Color.black, .55f);
            image.raycastTarget = false;
            var rim = pill.gameObject.AddComponent<Outline>();
            rim.effectColor = accent;
            rim.effectDistance = new Vector2(1.5f, 1.5f);
            var label = Label(pill, text, 18, TextAnchor.MiddleCenter);
            label.color = Color.Lerp(accent, Color.white, .6f);
            label.resizeTextForBestFit = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            Fill(label.rectTransform);
            pill.gameObject.AddComponent<LayoutElement>().preferredWidth = text.Length * 19 + 28;
        }

        internal void ShowCharacterProfile(StoryCharacter person, string faction, int relation,
            Questline[] quests, Func<string, QuestProgress> progress, Action back)
        {
            ShowCreation("人物小傳", Array.Empty<string>(), new[] { ("返回", back),
                ("關閉", (Action)(() => CloseModal(force: true))) }, null);
            characterDecoration = Rect("人物小傳裝飾", modalCard);
            Fill(characterDecoration);
            var portraitCard = Panel("人物肖像", characterDecoration, Vector2.zero, Vector2.up,
                new(36, 89), new(410, -112));
            var art = Rect("人物肖像", portraitCard);
            Anchor(art, Vector2.up, Vector2.one, new(21, -463), new(-21, -21));
            AddImage(art, PortraitService.Resolve(person.portrait ?? person.id, person.gender));
            var rank = Label(portraitCard, "武學　" + RankSystem.FormatKnown(person.rank, person.cap),
                28, TextAnchor.MiddleCenter);
            rank.color = RankTextColor(person.rank, dark: false);
            Anchor(rank.rectTransform, Vector2.up, Vector2.one, new(12, -530), new(-12, -475));

            var viewport = (RectTransform)modalList.parent;
            Anchor(viewport, Vector2.zero, Vector2.one, new(440, 88), new(-62, -112));
            var scroll = viewport.GetComponent<ScrollRect>();
            scroll.StopMovement();
            var track = Rect("人物小傳捲軸", characterDecoration);
            Anchor(track, Vector2.right, Vector2.one, new(-55, 88), new(-41, -112));
            track.gameObject.AddComponent<Image>().color = new Color(.36f, .27f, .18f, .24f);
            var slide = Rect("捲軸範圍", track);
            Fill(slide);
            var thumb = Rect("捲軸滑塊", slide);
            Fill(thumb);
            var grip = thumb.gameObject.AddComponent<Image>();
            grip.color = new Color(.56f, .26f, .19f);
            var bar = track.gameObject.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.targetGraphic = grip;
            bar.handleRect = thumb;
            scroll.verticalScrollbar = bar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            AddLine(modalList, string.IsNullOrEmpty(person.courtesy) ? person.name :
                $"{person.name}　字 {person.courtesy}", 36);
            Info(string.Join("　", new[] { person.title ?? person.role, faction, person.gender,
                person.age > 0 ? $"{person.age} 歲" : "" }.Where(value => !string.IsNullOrWhiteSpace(value))));
            Field("性情", person.personality);
            Field("身世", person.background ?? person.desc);
            Field("與主角的關係", person.relation);
            Field("好感", $"{relation:+0;-0;0}");
            if (person.signatureSkills?.Length > 0)
            {
                AddLine(modalList, "拿手絕藝");
                foreach (string id in person.signatureSkills) MartialArtListEntry(modalList, id, person.lines);
            }
            foreach (var quest in quests)
            {
                AddLine(modalList, quest.title ?? "人物逸事", 28);
                Info(quest.summary);
                var status = progress(quest.id);
                foreach (var beat in quest.beats)
                {
                    string state = status?.completed?.Contains(beat.id) == true ? "已完成" :
                        !beat.HasScene ? "後續待續" : status?.next == beat.id || status == null && beat == quest.beats[0]
                            ? "待觸發" : "未解鎖";
                    AddLine(modalList, $"{state}　{beat.title ?? beat.id}");
                    Info(beat.HasScene ? beat.summary : beat.outline ?? beat.summary);
                }
            }

            if (person.lines?.Any(line => line != null) == true)
                SkillColumns(person.lines, knownOnly: true);

            void Info(string text)
            {
                if (!string.IsNullOrWhiteSpace(text)) AddLine(modalList, text);
            }
            void Field(string heading, string text)
            {
                if (!string.IsNullOrWhiteSpace(text)) Info($"{heading}　{text}");
            }
        }

        internal bool VerifyCharacterProfileScroll()
        {
            var scroll = modalList.parent.GetComponent<ScrollRect>();
            Canvas.ForceUpdateCanvases();
            if (scroll.verticalScrollbar == null || !scroll.verticalScrollbar.gameObject.activeInHierarchy ||
                scroll.verticalNormalizedPosition < .99f)
                return false;
            scroll.OnScroll(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
            {
                scrollDelta = Vector2.down * 100
            });
            bool reachedBottom = scroll.verticalNormalizedPosition <= .01f;
            scroll.verticalNormalizedPosition = 1;
            if (reachedBottom) Debug.Log("[Capture] Character profile wheel reached the bottom.");
            return reachedBottom;
        }

        internal void ShowGearAssignModal(GearItem item,
            IList<(string id, string name, string role, string portrait, string gender, string matchBadge, bool matchStrong, GearItem current, string diff)> candidates,
            Action<string> onPick, Action back)
        {
            ShowCreation("庫房・分配裝備", Array.Empty<string>(),
                new (string, Action)[] { ("‹ 返回庫房", back) }, null);

            Color gradeColor = GameState.GearGradeColor(item.grade);
            var banner = CreationRow("待分配裝備", 88);
            var bImg = banner.gameObject.AddComponent<Image>();
            bImg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(banner, 10, 1.8f, gradeColor);
            UiKit.AccentStripe(banner, gradeColor, 5);
            var gIcon = UiKit.Icon(GameState.GearIconFor(item, item.slot));
            if (gIcon != null)
            {
                var ic = Rect("裝備圖", banner);
                Anchor(ic, new(0, 0.5f), new(0, 0.5f), new(18, -32), new(82, 32));
                AddImage(ic, gIcon);
            }
            float bx = gIcon != null ? 96 : 20;
            var bTitle = Label(banner, $"[{item.slot}]【{item.grade}】{item.name}", 24, TextAnchor.MiddleLeft);
            bTitle.font = UiKit.Font("Names", font);
            bTitle.color = gradeColor;
            bTitle.fontStyle = FontStyle.Bold;
            Anchor(bTitle.rectTransform, new(0, 1), new(1, 1), new(bx, -42), new(-16, -8));

            var bSub = Label(banner, item.Stats, 17, TextAnchor.MiddleLeft);
            bSub.color = KoeiUiKit.Ivory;
            bSub.resizeTextForBestFit = true;
            bSub.resizeTextMinSize = 13;
            bSub.resizeTextMaxSize = 17;
            Anchor(bSub.rectTransform, Vector2.zero, Vector2.right, new(bx, 8), new(-16, 44));

            for (int i = 0; i < candidates.Count; i += 2)
            {
                var row = CreationRow("門人列", 124);
                var hLayout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                hLayout.spacing = 12;
                hLayout.childControlWidth = hLayout.childControlHeight = true;
                hLayout.childForceExpandWidth = hLayout.childForceExpandHeight = true;

                for (int col = 0; col < 2; col++)
                {
                    if (i + col >= candidates.Count)
                    {
                        var spacer = Rect("空位", row);
                        spacer.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                        continue;
                    }
                    var c = candidates[i + col];
                    var captured = c;
                    var cardBtn = Button(row, "", () => onPick(captured.id));
                    cardBtn.name = "分配對象_" + captured.name;
                    var bg = cardBtn.GetComponent<Image>();
                    bg.sprite = null;
                    bg.type = Image.Type.Simple;
                    bg.color = captured.matchStrong ? new Color(0.145f, 0.130f, 0.195f, 0.94f) : KoeiUiKit.IndigoButton;
                    KoeiUiKit.AddKoeiCorners(cardBtn, 10, 1.5f, captured.matchStrong ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine);
                    if (captured.matchStrong) UiKit.AccentStripe(cardBtn, KoeiUiKit.GoldBright, 4);

                    var portFrame = Rect("頭像", cardBtn);
                    Anchor(portFrame, new(0, 0.5f), new(0, 0.5f), new(12, -52), new(90, 52));
                    var pfImg = portFrame.gameObject.AddComponent<Image>();
                    pfImg.color = new Color(0.06f, 0.08f, 0.12f, 0.9f);
                    pfImg.raycastTarget = false;
                    var pic = Rect("肖像圖", portFrame);
                    Fill(pic, 2);
                    var tex = PortraitService.Resolve(captured.portrait, captured.gender);
                    var raw = AddImage(pic, tex);
                    if (tex != null) FitCover(raw, tex, 74f / 100f);

                    var nameLbl = Label(cardBtn, $"{captured.name}　<color=#B9B09E><size=15>{captured.role}</size></color>", 20, TextAnchor.MiddleLeft);
                    nameLbl.font = UiKit.Font("Names", font);
                    nameLbl.supportRichText = true;
                    nameLbl.color = KoeiUiKit.Ivory;
                    nameLbl.resizeTextMinSize = 14;
                    nameLbl.resizeTextMaxSize = 20;
                    Anchor(nameLbl.rectTransform, new(0, 1), new(1, 1), new(104, -38), new(string.IsNullOrEmpty(captured.matchBadge) ? -12 : -184, -8));

                    if (!string.IsNullOrEmpty(captured.matchBadge))
                    {
                        var badge = Label(cardBtn, captured.matchBadge, 14, TextAnchor.MiddleRight);
                        badge.fontStyle = FontStyle.Bold;
                        badge.color = captured.matchStrong ? KoeiUiKit.GoldBright : KoeiUiKit.Emerald;
                        Anchor(badge.rectTransform, new(1, 1), new(1, 1), new(-180, -38), new(-12, -8));
                    }

                    string curText = captured.current == null ? "目前此部位未裝備" : $"現裝：【{captured.current.grade}】{captured.current.name}";
                    var curLbl = Label(cardBtn, curText, 16, TextAnchor.MiddleLeft);
                    curLbl.color = captured.current == null ? KoeiUiKit.IvoryMuted : new Color(0.84f, 0.80f, 0.72f);
                    curLbl.resizeTextMinSize = 12;
                    curLbl.resizeTextMaxSize = 16;
                    Anchor(curLbl.rectTransform, new(0, 0.5f), new(1, 0.5f), new(104, -14), new(-12, 18));

                    var diffLbl = Label(cardBtn, $"變化：{captured.diff}", 15, TextAnchor.MiddleLeft);
                    diffLbl.supportRichText = true;
                    diffLbl.color = KoeiUiKit.Ivory;
                    diffLbl.resizeTextMinSize = 12;
                    diffLbl.resizeTextMaxSize = 15;
                    Anchor(diffLbl.rectTransform, new(0, 0), new(1, 0), new(104, 8), new(-12, 42));
                }
            }
            SizeModal(1340, 760);
            FitModalButtons(1340);
        }

        private static Color RankTextColor(string rank, bool dark) =>
            Color.Lerp(RankSystem.Color(rank), dark ? new Color(1, .9f, .72f) : Ink, .35f);
    }
}
