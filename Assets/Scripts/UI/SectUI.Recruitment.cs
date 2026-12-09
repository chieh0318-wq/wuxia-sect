using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        private RectTransform recruitGrid;

        internal void RecruitCard(Candidate candidate, CreationOption[] catalog, int silver, string reason, Action accept)
        {
            if (recruitGrid == null || !recruitGrid.gameObject.activeSelf)
            {
                recruitGrid = CreationRow("候選弟子", 0);
                var grid = recruitGrid.gameObject.AddComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2((creationListWidth - 32) / 3, 574);
                grid.spacing = new Vector2(16, 16);
                grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                grid.constraintCount = 3;
            }
            var card = Panel(candidate.name, recruitGrid, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            recruitGrid.GetComponent<LayoutElement>().preferredHeight = 574;
            var portrait = Rect("Portrait", card);
            Anchor(portrait, Vector2.up, Vector2.up, new(18, -210), new(162, -18));
            var pTex = PortraitService.Resolve(candidate.portrait, candidate.gender);
            var pRaw = AddImage(portrait, pTex);
            FitCover(pRaw, pTex, 144f / 192f);
            string best = RankSystem.Martial(candidate.lines);
            CardText($"{candidate.name}　{candidate.gender} {candidate.age}歲", 26, 186, 18, 18, 40);
            CardText(candidate.origin ?? "", 18, 186, 18, 56, 26); // ends above the 武學 badge (top 83)
            var badge = Panel("武學", card, Vector2.up, Vector2.up, new(186, -118), new(326, -83));
            UiKit.Skin(badge.GetComponent<Image>(), "Wood");
            var rank = Label(badge, $"武學 {RankSystem.Format(best, RankSystem.Martial(candidate.lines, true))}",
                19, TextAnchor.MiddleCenter);
            rank.color = Color.Lerp(RankSystem.Color(best), new Color(1, .92f, .75f), .46f);
            Fill(rank.rectTransform, 2);
            Aptitude("根骨", candidate.aptitude?.bone ?? 0, 129);
            Aptitude("悟性", candidate.aptitude?.insight ?? 0, 167);
            var attributes = AttributeSystem.Normalize(candidate.attrs);
            for (int index = 0; index < AttributeSystem.Count; index++)
            {
                var cell = Label(card, $"{AttributeSystem.Glyphs[index]} {attributes[index]}", 19, TextAnchor.MiddleCenter);
                cell.color = attributes[index] >= 14 ? new Color(.55f, .30f, .10f) : Ink;
                Anchor(cell.rectTransform, new(index / 7f, 1), new((index + 1) / 7f, 1),
                    new(4, -250), new(-4, -220));
            }
            CardText($"戰鬥　{TopLines(true)}", 19, 20, 18, 255, 28);
            string craft = TopLines(false);
            CardText($"生產　{(string.IsNullOrWhiteSpace(craft) ? "尚無專長" : craft)}", 19, 20, 18, 286, 28);
            CardText($"{candidate.personality}　忠誠 {candidate.loyalty}", 19, 20, 18, 322, 29);
            var chips = Rect("天賦", card);
            Anchor(chips, Vector2.up, Vector2.one, new(190, -351), new(-18, -322));
            var chipLayout = chips.gameObject.AddComponent<HorizontalLayoutGroup>();
            chipLayout.spacing = 6;
            chipLayout.childControlWidth = chipLayout.childControlHeight = true;
            foreach (var id in candidate.talents ?? Array.Empty<string>())
            {
                var talent = catalog.FirstOrDefault(option => option.id == id);
                var chip = Panel("天賦", chips, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
                UiKit.Skin(chip.GetComponent<Image>(), "Wood");
                var text = Label(chip, talent?.name ?? id, 18, TextAnchor.MiddleCenter);
                text.color = talent?.rarity switch
                {
                    "legendary" => new Color(1, .71f, .37f),
                    "rare" => new Color(.64f, .88f, .79f),
                    _ => new Color(.97f, .91f, .78f)
                };
                Fill(text.rectTransform, 2);
                chip.name = "天賦_" + (talent?.name ?? id);
                // v1126e #3: hover or click a chip for the talent's exact effect.
                string tip = talent != null ? TalentTips.Text(talent) : TalentTips.Text(new[] { id });
                TalentChip(chip, () => tip);
            }
            var biography = ScrollList(card, new Vector2(20, 59), new Vector2(-20, -361));
            AddLine(biography, candidate.blurb ?? "", 20);
            foreach (string id in candidate.signatureSkills ?? Array.Empty<string>())
                MartialArtListEntry(biography, id, candidate.lines, member: candidate.id);
            var acceptButton = Button(card, accept == null ? reason : $"收為弟子　銀 {silver}", accept);
            Anchor(acceptButton, Vector2.zero, Vector2.right, new(18, 12), new(-18, 53));
            acceptButton.GetComponent<Button>().interactable = accept != null;

            void CardText(string content, int size, int left, int right, int top, int height)
            {
                var text = Label(card, content, size, TextAnchor.MiddleLeft);
                text.resizeTextForBestFit = false;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                Anchor(text.rectTransform, Vector2.up, Vector2.one, new(left, -top - height), new(-right, -top));
            }

            void Aptitude(string caption, int value, int top)
            {
                CardText($"{caption} {value}", 19, 186, 18, top - 2, 29);
                var track = Rect("Aptitude track", card);
                Anchor(track, Vector2.up, Vector2.one, new(186, -top - 31), new(-24, -top - 26));
                track.gameObject.AddComponent<Image>().color = new Color(.32f, .27f, .22f, .27f);
                var fill = Rect("Aptitude value", track);
                Anchor(fill, Vector2.zero, new(Mathf.Clamp01(value / 10f), 1), Vector2.zero, Vector2.zero);
                fill.gameObject.AddComponent<Image>().color = new Color(.26f, .44f, .36f);
            }

            string TopLines(bool martial) => string.Join("・", candidate.lines.Where(line => RankSystem.IsCombat(line.id) == martial)
                .OrderByDescending(line => RankSystem.Index(line.rank)).ThenByDescending(line => RankSystem.Index(line.cap)).Take(2)
                .Select(line => $"{RankSystem.Categories.First(category => category.id == line.id).name} {RankSystem.Format(line.rank, line.cap)}"));
        }

        internal void PoachChoiceCard(StoryCharacter person, MapFaction faction, int giftSilver, int chancePct,
            string blockNote, Action inspect)
        {
            var host = CreationRow("挖角目標", 136);
            var card = Button(host, "", inspect);
            Fill(card);
            var img = card.GetComponent<Image>();
            img.sprite = null;
            img.type = Image.Type.Simple;
            img.color = KoeiUiKit.IndigoButton;
            KoeiUiKit.AddKoeiCorners(card, 12, 1.8f, KoeiUiKit.GoldLine);

            var pFrame = Rect("PortraitFrame", card);
            Anchor(pFrame, new(0, 0.5f), new(0, 0.5f), new(14, -56), new(98, 56));
            var pFrameImg = pFrame.gameObject.AddComponent<Image>();
            pFrameImg.color = KoeiUiKit.GoldAntique;
            pFrameImg.raycastTarget = false;
            var pInner = Rect("Portrait", pFrame);
            Anchor(pInner, Vector2.zero, Vector2.one, new(2, 2), new(-2, -2));
            var pTex = PortraitService.Resolve(person.portrait ?? person.id, person.gender);
            var pRaw = pInner.gameObject.AddComponent<RawImage>();
            pRaw.texture = pTex;
            pRaw.raycastTarget = false;
            if (pTex != null) FitCover(pRaw, pTex, 80f / 108f);

            string title = $"{person.name}（{faction.Label}・{person.title}）";
            if (!string.IsNullOrEmpty(blockNote)) title += $"　{blockNote}";
            var nameLbl = Label(card, title, 21, TextAnchor.MiddleLeft);
            nameLbl.font = UiKit.Font("Names", font);
            nameLbl.color = KoeiUiKit.GoldBright;
            Anchor(nameLbl.rectTransform, new(0, 1), new(1, 1), new(114, -38), new(-120, -6));

            var arrowLbl = Label(card, "查看詳情 ›", 18, TextAnchor.MiddleRight);
            arrowLbl.color = KoeiUiKit.GoldBright;
            Anchor(arrowLbl.rectTransform, new(1, 1), new(1, 1), new(-116, -38), new(-16, -6));

            string descText = $"{person.personality}\n若成功：改投本門並與{faction.Label}關係 −25；若失敗：損失厚禮且關係 −15。";
            var descLbl = Label(card, descText, 17, TextAnchor.UpperLeft);
            descLbl.color = KoeiUiKit.IvoryMuted;
            descLbl.resizeTextForBestFit = false;
            descLbl.horizontalOverflow = HorizontalWrapMode.Wrap;
            descLbl.verticalOverflow = VerticalWrapMode.Truncate;
            Anchor(descLbl.rectTransform, new(0, 0), new(1, 1), new(114, 40), new(-18, -38));

            string statsLine = $"武學 {RankSystem.FormatKnown(person.rank, person.cap)}　｜　成功率約 {chancePct}%　｜　厚禮銀 {giftSilver} 兩（需行動力 2）";
            var statsLbl = Label(card, statsLine, 18, TextAnchor.MiddleLeft);
            statsLbl.color = KoeiUiKit.Ivory;
            Anchor(statsLbl.rectTransform, new(0, 0), new(1, 0), new(114, 8), new(-18, 38));
        }

        internal void ShowPoachDetail(GameState state, StoryCharacter person, MapFaction faction, string leaderName,
            string seatName, int strength, int relShift, int attitude, int giftSilver, int chancePct, string breakdown,
            string poachLabel, bool canPoach, Action onPoach,
            string befriendLabel, bool canBefriend, Action onBefriend, Action onOpenMap, Action onBack)
        {
            ShowCreation($"私下挖角・{person.name}", Array.Empty<string>(), new (string, Action)[]
            {
                ("返回", onBack),
                ("前往江湖地圖查看該派", onOpenMap),
                (befriendLabel, canBefriend ? onBefriend : null),
                (poachLabel, canPoach ? onPoach : null)
            }, null);

            foreach (Transform child in modalButtons)
            {
                if (!child.gameObject.activeSelf) continue;
                var rect = (RectTransform)child;
                bool isPoach = child.name == poachLabel;
                bool isBefriend = child.name == befriendLabel;
                StyleKoeiButton(rect, (isPoach && canPoach) || (isBefriend && canBefriend));
                if ((isPoach && !canPoach) || (isBefriend && !canBefriend))
                {
                    var btn = child.GetComponent<Button>();
                    if (btn != null) btn.interactable = false;
                    var caption = child.GetComponentInChildren<Text>();
                    if (caption != null) caption.color = KoeiUiKit.IvoryMuted;
                }
            }

            characterDecoration = Rect("挖角詳情裝飾", modalCard);
            Fill(characterDecoration);

            var leftCard = Panel("挖角人物卡", characterDecoration, Vector2.zero, Vector2.up,
                new(36, 88), new(410, -112), false);
            var leftImg = leftCard.GetComponent<Image>();
            leftImg.sprite = null;
            leftImg.type = Image.Type.Simple;
            leftImg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(leftCard, 14, 2f, KoeiUiKit.GoldAntique);

            // 3:4 Portrait
            var pFrame = Rect("肖像裱框", leftCard);
            Anchor(pFrame, new(.5f, 1), new(.5f, 1), new(-100, -282), new(100, -14));
            var pBorder = pFrame.gameObject.AddComponent<Image>();
            pBorder.color = KoeiUiKit.GoldAntique;
            pBorder.raycastTarget = false;
            var pInner = Rect("人物肖像", pFrame);
            Fill(pInner, 3);
            var pTex = PortraitService.Resolve(person.portrait ?? person.id, person.gender);
            var pRaw = AddImage(pInner, pTex);
            if (pTex != null) FitCover(pRaw, pTex, 194f / 262f);

            string displayName = string.IsNullOrEmpty(person.courtesy) ? person.name : $"{person.name}　字 {person.courtesy}";
            var nameLbl = Label(leftCard, displayName, 26, TextAnchor.MiddleCenter);
            nameLbl.font = UiKit.Font("Names", font);
            nameLbl.fontStyle = FontStyle.Bold;
            nameLbl.color = KoeiUiKit.GoldBright;
            Anchor(nameLbl.rectTransform, Vector2.up, Vector2.one, new(16, -324), new(-16, -288));

            var titleLbl = Label(leftCard, $"{faction.Label}・{person.title ?? "精英弟子"}", 19, TextAnchor.MiddleCenter);
            titleLbl.color = KoeiUiKit.IvoryMuted;
            Anchor(titleLbl.rectTransform, Vector2.up, Vector2.one, new(16, -354), new(-16, -326));

            var rankLbl = Label(leftCard, "武學　" + RankSystem.FormatKnown(person.rank, person.cap), 21, TextAnchor.MiddleCenter);
            rankLbl.color = KoeiUiKit.GoldBright;
            Anchor(rankLbl.rectTransform, Vector2.up, Vector2.one, new(16, -388), new(-16, -358));

            var costBox = Panel("挖角概要", leftCard, Vector2.zero, Vector2.one, new(16, 16), new(-16, -396), false);
            var costImg = costBox.GetComponent<Image>();
            costImg.sprite = null;
            costImg.type = Image.Type.Simple;
            costImg.color = KoeiUiKit.IndigoPanel;
            KoeiUiKit.AddKoeiCorners(costBox, 8, 1.5f, KoeiUiKit.GoldLine);

            string costSummary =
                $"預估成功率：約 {chancePct}%（{breakdown}）\n" +
                "私下結交：指派 1 人・銀 10・行動力 1（依魅力與交際加成好感）\n" +
                $"正式挖角：銀 {giftSilver}・行動力 2　｜　新收記名弟子不限床位";
            var costLbl = Label(costBox, costSummary, 18, TextAnchor.UpperLeft);
            costLbl.color = KoeiUiKit.Ivory;
            costLbl.horizontalOverflow = HorizontalWrapMode.Wrap;
            costLbl.verticalOverflow = VerticalWrapMode.Overflow;
            costLbl.resizeTextForBestFit = false;
            costLbl.lineSpacing = 1.15f;
            Fill(costLbl.rectTransform, 12);

            var rightCard = Panel("挖角情報區", characterDecoration, Vector2.zero, Vector2.one,
                new(428, 88), new(-36, -112), false);
            var rightImg = rightCard.GetComponent<Image>();
            rightImg.sprite = null;
            rightImg.type = Image.Type.Simple;
            rightImg.color = KoeiUiKit.IndigoDeep;
            KoeiUiKit.AddKoeiCorners(rightCard, 14, 2f, KoeiUiKit.GoldAntique);

            var viewport = (RectTransform)modalList.parent;
            characterDecoration.SetSiblingIndex(viewport.GetSiblingIndex());
            Anchor(viewport, Vector2.zero, Vector2.one, new(448, 104), new(-64, -128));
            AttachScrollbar(viewport, characterDecoration, Vector2.right, new(-56, 104), new(-44, -128));

            void Heading(string text)
            {
                AddLine(modalList, text, 24);
                var lbl = modalList.GetChild(modalList.childCount - 1).GetComponent<Text>();
                if (lbl != null)
                {
                    lbl.font = UiKit.Font("Titles", font);
                    lbl.fontStyle = FontStyle.Bold;
                    lbl.color = KoeiUiKit.GoldBright;
                }
            }

            void InfoLine(string text, Color? color = null)
            {
                if (string.IsNullOrWhiteSpace(text)) return;
                AddLine(modalList, text, 19);
                var lbl = modalList.GetChild(modalList.childCount - 1).GetComponent<Text>();
                if (lbl != null)
                {
                    lbl.color = color ?? KoeiUiKit.Ivory;
                    lbl.lineSpacing = 1.12f;
                }
            }

            Heading("【人物情報】");
            InfoLine(string.Join("　", new[]
            {
                person.name,
                person.title,
                person.gender,
                person.age > 0 ? $"{person.age} 歲" : ""
            }.Where(s => !string.IsNullOrWhiteSpace(s))), KoeiUiKit.GoldBright);
            if (!string.IsNullOrWhiteSpace(person.personality))
                InfoLine($"性情　{person.personality}");
            string knownLines = string.Join("　", (person.lines ?? Array.Empty<SkillLine>())
                .Where(l => l != null && !string.IsNullOrEmpty(l.id))
                .Select(l => $"{EffectText.LineName(l.id)} {RankSystem.FormatKnown(l.rank, l.cap)}"));
            if (!string.IsNullOrEmpty(knownLines))
                InfoLine($"專長武學　{knownLines}");
            if (person.signatureSkills?.Length > 0)
            {
                InfoLine("拿手絕藝");
                foreach (string id in person.signatureSkills)
                    MartialArtListEntry(modalList, id, person.lines, state: state, member: person.id, textColor: KoeiUiKit.Ivory);
            }
            if (!string.IsNullOrWhiteSpace(person.background))
                InfoLine($"身世　{person.background}", KoeiUiKit.IvoryMuted);
            if (!string.IsNullOrWhiteSpace(person.relation))
                InfoLine($"交誼　{person.relation}", KoeiUiKit.IvoryMuted);
            InfoLine($"挖角成敗影響　若成功改投本門（忠誠 52），{faction.Label}關係 −25；若失敗損失厚禮銀 {giftSilver} 兩，關係 −15。",
                KoeiUiKit.GoldBright);

            Heading("【所屬門派情報】");
            InfoLine($"門派　{faction.Label}（{faction.TypeName}）　｜　據點　{seatName}", KoeiUiKit.GoldBright);
            var leader = string.IsNullOrEmpty(faction.leader) ? null : state.FactionFighter(faction, faction.leader);
            string leaderRank = leader == null ? "（尚待探明）" : $"（{RankSystem.FormatKnown(state.FighterRank(leader), GameState.FighterCap(leader))}）";
            InfoLine($"首領　{leaderName}{leaderRank}");
            InfoLine($"門派規模　門下人馬約 {faction.disciples:N0} 人　｜　江湖聲望 {faction.reputation}　｜　綜合戰力 {strength}　｜　庫銀 {faction.money:N0}");
            if (!string.IsNullOrWhiteSpace(faction.Arts))
                InfoLine($"門派武學　{faction.Arts}");
            if (state.FactionArtsUnlockText(faction) is { } artsRule) // v1129 T42B
                InfoLine($"秘笈取得　{artsRule}", KoeiUiKit.IvoryMuted);
            InfoLine($"與本門關係　{faction.RelationWith(relShift)}（初始立場：{faction.Relation}・關係變動 {relShift:+0;-0;0}・總態度 {attitude:+0;-0;0}）");
            if (!string.IsNullOrWhiteSpace(faction.desc))
                InfoLine($"門派簡介　{faction.desc}", KoeiUiKit.IvoryMuted);
        }
    }
}
