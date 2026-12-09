using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        internal sealed class PickerSort
        {
            internal int column = -1;
            internal bool ascending;
            internal void Select(int next)
            {
                ascending = next == column && !ascending;
                column = next;
            }
        }

        private sealed class PickerRow
        {
            internal string id;
            internal string[] cells;
            internal IComparable[] keys;
            internal bool selected, acted;
            internal Action toggle;
            internal string qualityTip, talentTip;
        }

        private static readonly string[] PickerColumns = {
            "姓名", "身分", "餘次", "相關技能", "相關屬性", "成功率", "品質", "相關專長"
        };
        private static readonly float[] PickerShares = { .16f, .085f, .065f, .145f, .105f, .085f, .20f, .155f };

        private static readonly float[] OutingPickerShares = { .15f, .08f, .06f, .135f, .18f, .08f, .17f, .14f };

        private static bool IsOutingPicker(string action) => action is "explore" or "secret_realm" or "map_party";

        internal static string OutingCheckStats(GameState state, string member, bool splitLines)
        {
            var stats = AttributeSystem.Keys.Select((key, index) =>
                $"{AttributeSystem.Glyphs[index]}{AssignmentSystem.Attribute(state, member, key)}").ToArray();
            return splitLines ? string.Join(" ", stats.Take(4)) + "\n" + string.Join(" ", stats.Skip(4))
                : string.Join(" ", stats);
        }

        internal static string OutingPartySummary(GameState state, IReadOnlyList<string> party, string leader)
        {
            string heading = party.Count == 0 ? "目前隊伍　尚未選人（預覽）" :
                FormattableString.Invariant($"目前隊伍　隊伍平均幸運 {state.RealmPartyLuck(party, leader):0.0}（發現秘境與結算）");
            var stats = AttributeSystem.Keys.Select((key, index) =>
            {
                var (actor, value) = SecretRealms.CheckActor(state, key, leader, party);
                return $"{AttributeSystem.Glyphs[index]}{value}（{state.SparName(actor)}）";
            }).ToArray();
            return $"{heading}\n檢定取最高　{string.Join(" ", stats.Take(4))}\n{string.Join(" ", stats.Skip(4))}";
        }

        private float PickerWidth()
        {
            Canvas.ForceUpdateCanvases();
            return ((RectTransform)modalList.parent).rect.width - 12;
        }

        internal static BuildingData ActiveBuildChoice;

        private static bool UsesCombatPower(string action) =>
            action is "explore" or "secret_realm" or "map_party" or "campaign" or "combat" or AssignmentSystem.MoveAction;

        private static string PickerBuildQuality(GameState state, string id, int speedPct)
        {
            if (ActiveBuildChoice != null)
            {
                int xun = state.CalcBuildMonths(ActiveBuildChoice, id);
                return $"施工速度 {speedPct}%\n約 {xun * 10} 天完工（{xun} 旬）";
            }
            float spd = Mathf.Max(0.7f, speedPct / 100f);
            int fastSimple = Mathf.Max(2, Mathf.RoundToInt(4f / spd));
            int fastBig = Mathf.Max(6, Mathf.RoundToInt(12f / spd));
            return $"施工速度 {speedPct}%\n約 {fastSimple * 10}～{fastBig * 10} 天完工";
        }

        private static PickerRow PickerMember(GameState state, string id, string action, string prefix,
            string blocked, float? chance, Action toggle, int apCost = 0)
        {
            var (skill, attribute) = AssignmentSystem.Relevance(action);
            var prediction = AssignmentSystem.Predict(state, action, id);
            var rank = AssignmentSystem.RankOf(state, id);
            int remaining = AssignmentSystem.Remaining(state, id, action, apCost);
            bool spar = action == "sparring";
            bool campaign = action == "campaign";
            bool combatPower = UsesCombatPower(action);
            bool showCombatRank = campaign || action is "secret_realm" or "combat";
            var line = spar ? state.CurrentStudyLine(id) : showCombatRank ? RankSystem.BestCombat(state.MemberLines(id))
                : state.MemberLines(id).FirstOrDefault(entry => entry?.id == skill);
            int grade = RankSystem.Order(line?.rank);
            int attr = attribute == "cha" ? AssignmentSystem.Eloquence(state, id) : AssignmentSystem.Attribute(state, id, attribute);
            string attrName = attribute == "cha" ? "口才" : AttributeSystem.Names[AttributeSystem.Index(attribute)];
            string talentKey = AssignmentSystem.TalentKeyFor(action, skill);
            var (matchedText, talentTip, talentBonus) = MatchedTalents(state, id, talentKey);
            int buildQuality = GameState.ConstructionQuality(prediction.Quality);
            float success = chance ?? prediction.Success;
            bool adventure = IsOutingPicker(action);
            float power = combatPower || spar ? state.SparPower(id) : 0;
            string quality = action == "build_plot" ? PickerBuildQuality(state, id, buildQuality)
                : spar ? state.StudyLabel(id, compact: true)
                : adventure ? $"戰力 {power:0}\n歷練收穫 {prediction.Quality:P0}"
                : combatPower ? $"戰力 {power:0}"
                : $"{prediction.Quality:P0}";
            string qualityTip = BuildQualityTip(state, id, action, matchedText);
            string skillText = line == null ? "—" : $"{EffectText.LineName(line.id)} {line.rank}";
            if (showCombatRank && line != null)
            {
                string weapon = id == GameState.HeroId ? state.Protagonist.weapon : state.Disciples.Find(d => d.id == id)?.weapon;
                skillText = $"{EffectText.LineName(line.id)} 【{state.FighterRank(state.MemberLines(id), weapon)}】";
            }
            if (!spar && line != null && !RankSystem.IsCombat(line.id))
            {
                float xp = state.WorkPractice(id, line.id)?.xp ?? 0;
                bool atCap = !GameState.CanAdvance(line) && RankSystem.Index(line.rank) < RankSystem.Count - 1;
                skillText += atCap ? $"\n蘊蓄 {xp:0.#}" : $"\n{xp:0.#}／{GameState.LifeProgressMaxFor(line)}";
            }
            bool variableOdds = chance.HasValue || action is "explore" or "gather_rumors";
            return new PickerRow
            {
                id = id,
                cells = new[] { (prefix.Length > 0 ? prefix + "\n" : "") + state.SparName(id) +
                    (blocked == null || blocked == "本旬行動已用完" ? "" : "\n" + blocked), rank.Name,
                    $"{remaining}／{AssignmentSystem.Limit(state, id)}" + (remaining == 0 ? "\n" + ActedTag : ""),
                    skillText, adventure ? OutingCheckStats(state, id, splitLines: true) : spar ? $"戰力 {power:0}" : $"{attrName} {attr}",
                    blocked != null || (spar || campaign || action == "secret_realm") && !variableOdds ? "—" : $"{success:P0}",
                    quality, matchedText },
                keys = new IComparable[] { state.SparName(id), AssignmentSystem.Grade(state, id), remaining,
                    grade, spar ? power : attr, success, spar ? line?.progress ?? -1 :
                        combatPower ? power : action == "build_plot" ? buildQuality : prediction.Quality, talentBonus },
                selected = prefix.Length > 0,
                acted = remaining == 0,
                toggle = blocked == null ? toggle : null,
                qualityTip = qualityTip,
                talentTip = talentTip
            };
        }

        private static (string cellText, string tipText, float totalBonus) MatchedTalents(GameState state, string id, string talentKey)
        {
            if (string.IsNullOrEmpty(talentKey)) return ("—", null, 0f);
            var matched = new List<(CreationOption opt, float bonus)>();
            foreach (string tid in state.TalentsOf(id))
            {
                var opt = TalentTips.Find(tid);
                if (opt?.modifiers == null) continue;
                float val = opt.modifiers.Where(e => e != null && e.key == talentKey).Sum(e => e.value);
                if (val != 0f) matched.Add((opt, val));
            }
            if (matched.Count == 0) return ("—", null, 0f);
            string cellText = string.Join("\n", matched.Select(m => $"{m.opt.name} {m.bonus:+0.#;-0.#;0}%"));
            string tipText = string.Join("\n", matched.Select(m => TalentTips.Text(m.opt)));
            float total = state.TalentValue(id, talentKey, 20);
            return (cellText, tipText, total);
        }

        private static string BuildQualityTip(GameState state, string id, string action, string matchedText)
        {
            if (action is "campaign" or "combat") return $"個人戰力　{state.SparPower(id):0}";
            if (action == "sparring")
            {
                var line = state.CurrentStudyLine(id);
                int wit = AssignmentSystem.Attribute(state, id, "wit");
                float studyFactor = AttributeSystem.StudyFactor(wit);
                return string.Join("\n", new[]
                {
                    "【演武修習說明】",
                    $"基礎：目前修習 {state.StudyLabel(id, compact: true)}",
                    $"相關技能階位：{(line == null ? "無" : $"{EffectText.LineName(line.id)} {RankSystem.FormatKnown(line.rank, line.cap)}")}",
                    $"相關屬性（悟性 {wit}）：修練效率 ×{studyFactor:0.##}",
                    "天賦加成：依門人修練天賦另計",
                    "其他：對練可額外累積實戰進度",
                    $"= 總品質：{state.StudyLabel(id)}"
                });
            }
            var b = AssignmentSystem.PredictBreakdown(state, action, id);
            bool isBuild = action == "build_plot";
            float clampDelta = b.ClampedBase - b.Unclamped;
            var otherParts = new List<string>();
            float loyalty = state.LoyaltyFactor(id);
            if (loyalty < 1f) otherParts.Add($"忠誠對出力 ×{loyalty:0.##}");
            if (Mathf.Abs(clampDelta) >= 0.005f)
                otherParts.Add($"基礎上下限（60%～180%）{clampDelta:+0%;-0%}");
            if (isBuild)
            {
                int rawPct = Mathf.RoundToInt(b.TotalQuality * 100f);
                int buildPct = GameState.ConstructionQuality(b.TotalQuality);
                if (buildPct != rawPct)
                    otherParts.Add($"施工上下限（{BalanceV1126c.BuildQuality.minQualityPct}%～{BalanceV1126c.BuildQuality.maxQualityPct}%）{buildPct - rawPct:+0%;-0%}");
            }
            string otherText = otherParts.Count == 0 ? "無" : string.Join("；", otherParts);
            string talentDetail = b.TalentPct != 0f
                ? $"{matchedText.Replace("\n", "、")}（實效 ×{1f + b.TalentPct / 100f:0.##}，{b.TalentDelta:+0%;-0%;+0%}）"
                : "無（+0%）";
            string totalText = isBuild ? $"{GameState.ConstructionQuality(b.TotalQuality)}%" : $"{b.TotalQuality:P0}";
            return string.Join("\n", new[]
            {
                isBuild ? "【施工品質構成】" : "【品質構成明細】",
                $"基礎：{b.BaseQuality:P0}",
                $"相關技能階位（{b.SkillLabel}）：{b.SkillBonus:+0%;-0%;+0%}",
                $"相關屬性（{b.AttrName} {b.AttrValue}，基準 {b.AttrBasis}）：{b.AttrBonus:+0%;-0%;+0%}",
                $"天賦加成：{talentDetail}",
                $"其他：{otherText}",
                $"= 總品質：{totalText}"
            });
        }

        private static IEnumerable<PickerRow> SortRows(IEnumerable<PickerRow> rows, PickerSort sort)
        {
            if (sort.column < 0) return rows;
            return sort.ascending ? rows.OrderBy(row => row.keys[sort.column]) :
                rows.OrderByDescending(row => row.keys[sort.column]);
        }

        private static void PickerHeader(RectTransform parent, float width, PickerSort sort, Action redraw, bool spar,
            string[] headings = null, bool combatPower = false, bool outing = false)
        {
            float x = 0;
            for (int column = 0; column < PickerColumns.Length; column++)
            {
                int index = column;
                float cellWidth = width * (outing ? OutingPickerShares : PickerShares)[column];
                string label = headings?[column] ?? (column == 4 && outing ? "檢定屬性" : column == 6 && combatPower ? "戰力" :
                    spar && column == 6 ? "修習中" : PickerColumns[column]);
                if (sort.column == column) label += sort.ascending ? " ↑" : " ↓";
                MapUi.Button(parent, label, x + 2, 0, cellWidth - 4, 38, () => { sort.Select(index); redraw(); },
                    sort.column == column ? MapUi.Red : null, 21);
                x += cellWidth;
            }
        }

        private Button PickerBody(RectTransform parent, float width, float height, PickerRow row, bool outing = false)
        {
            var button = MapUi.Button(parent, "", 2, 1, width - 4, height - 2,
                row.toggle ?? (() => { }), row.selected ? MapUi.Red : null);
            button.interactable = row.toggle != null;
            if (row.acted) MarkActedRow((RectTransform)button.transform);
            float x = 0;
            for (int column = 0; column < row.cells.Length; column++)
            {
                float cellWidth = width * (outing ? OutingPickerShares : PickerShares)[column];
                bool hasTalent = column == 7 && row.cells[column] != "—";
                MapUi.Text(button.transform, row.cells[column], x + 2, 2, cellWidth - 7, height - 4,
                    column == 2 && row.acted ? 15 : column == 7 ? 18 : 19, hasTalent || row.selected ? MapUi.Gold : MapUi.Paper, TextAnchor.MiddleCenter);
                string tip = column == 6 ? row.qualityTip : column == 7 ? row.talentTip : null;
                if (!string.IsNullOrEmpty(tip))
                {
                    var hit = MapUi.Rect(button.transform, $"CellTip_{column}", x + 2, 2, cellWidth - 7, height - 4);
                    var hitImg = hit.gameObject.AddComponent<Image>();
                    hitImg.color = Color.clear;
                    hitImg.raycastTarget = true;
                    TalentChip(hit, () => tip, false);
                }
                x += cellWidth;
            }
            return button;
        }

        internal void RecruitPicker(IEnumerable<Candidate> candidates, PickerSort sort, Func<Candidate, int> price,
            Func<Candidate, string> restriction, Action redraw, Action<Candidate> review)
        {
            float width = PickerWidth();
            PickerHeader(CreationRow("候選門人欄目", 40), width, sort, redraw, false,
                new[] { "姓名", "來歷", "年齡", "武學／上限", "根骨／悟性", "束脩", "入門忠誠", "天賦" });
            var rows = candidates.Select(candidate =>
            {
                string martial = RankSystem.Martial(candidate.lines), cap = RankSystem.Martial(candidate.lines, true);
                int fee = price(candidate);
                int talentCount = candidate.talents?.Length ?? 0;
                int bone = candidate.aptitude?.bone ?? 0, wit = candidate.aptitude?.insight ?? 0;
                return new PickerRow
                {
                    id = candidate.id ?? candidate.name ?? "",
                    cells = Array.Empty<string>(),
                    keys = new IComparable[] { candidate.name, candidate.origin ?? "", candidate.age,
                        RankSystem.Index(martial), bone + wit, fee, candidate.loyalty, talentCount },
                    toggle = () => review(candidate)
                };
            });
            var byId = candidates.GroupBy(candidate => candidate.id ?? candidate.name ?? "").ToDictionary(group => group.Key, group => group.First());
            foreach (var row in SortRows(rows, sort))
            {
                if (!byId.TryGetValue(row.id ?? "", out var candidate)) continue;
                string martial = RankSystem.Martial(candidate.lines), cap = RankSystem.Martial(candidate.lines, true);
                string status = restriction(candidate);
                int fee = price(candidate);
                int bone = candidate.aptitude?.bone ?? 0, wit = candidate.aptitude?.insight ?? 0;
                bool isSpecial = candidate.story != null;

                var host = CreationRow("候選門人", 122);
                var card = Button(host, "", row.toggle);
                Fill(card);
                var img = card.GetComponent<Image>();
                img.sprite = null;
                img.type = Image.Type.Simple;
                img.color = isSpecial ? new Color(0.145f, 0.115f, 0.175f, 0.94f) : KoeiUiKit.IndigoButton;
                KoeiUiKit.AddKoeiCorners(card, 12, 1.8f, isSpecial ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine);
                if (isSpecial) UiKit.AccentStripe(card, KoeiUiKit.CrimsonSeal, 6);

                // 3:4 Character Portrait on the left
                var pFrame = Rect("PortraitFrame", card);
                Anchor(pFrame, new(0, 0.5f), new(0, 0.5f), new(14, -52), new(92, 52));
                var pFrameImg = pFrame.gameObject.AddComponent<Image>();
                pFrameImg.color = isSpecial ? KoeiUiKit.GoldBright : KoeiUiKit.GoldAntique;
                pFrameImg.raycastTarget = false;
                var pInner = Rect("Portrait", pFrame);
                Anchor(pInner, Vector2.zero, Vector2.one, new(2, 2), new(-2, -2));
                var pTex = PortraitService.Resolve(candidate.portrait ?? candidate.id, candidate.gender);
                var pRaw = pInner.gameObject.AddComponent<RawImage>();
                pRaw.texture = pTex;
                pRaw.raycastTarget = false;
                if (pTex != null) FitCover(pRaw, pTex, 74f / 100f);

                // Header: Name + Special Badge + Origin + Personality + Age
                string badge = isSpecial ? "【奇人異士】 " : "";
                string headerText = $"{badge}{candidate.name}　・　{candidate.origin ?? "江湖來客"}　・　{candidate.personality ?? "沉著"}　・　{candidate.age} 歲";
                if (!string.IsNullOrEmpty(status)) headerText += $"　[{status}]";
                var nameLbl = Label(card, headerText, 21, TextAnchor.MiddleLeft);
                nameLbl.font = UiKit.Font("Names", font);
                nameLbl.color = isSpecial ? KoeiUiKit.GoldBright : KoeiUiKit.Ivory;
                Anchor(nameLbl.rectTransform, new(0, 1), new(1, 1), new(108, -38), new(-20, -6));

                // 1-line Character Blurb / Story Hook
                string blurbText = string.IsNullOrWhiteSpace(candidate.blurb) ? "聞訊前來投帖，願拜入山門習藝。" : candidate.blurb.Trim();
                var blurbLbl = Label(card, blurbText, 17, TextAnchor.UpperLeft);
                blurbLbl.color = KoeiUiKit.IvoryMuted;
                blurbLbl.resizeTextForBestFit = false;
                blurbLbl.verticalOverflow = VerticalWrapMode.Truncate;
                Anchor(blurbLbl.rectTransform, new(0, 0), new(1, 1), new(108, 42), new(-20, -38));

                // Bottom Stats Strip + Talent Hover Chip
                string statsLine = $"武學 {martial}／上限 {cap}　｜　根骨 {bone}・悟性 {wit}　｜　入門忠誠 {candidate.loyalty}　｜　束脩 銀 {fee}";
                var statsLbl = Label(card, statsLine, 17, TextAnchor.MiddleLeft);
                statsLbl.color = KoeiUiKit.GoldBright;
                Anchor(statsLbl.rectTransform, new(0, 0), new(0.68f, 0), new(108, 8), new(-8, 38));

                string talentNames = TalentTips.Names(candidate.talents);
                var talentLbl = Label(card, "天賦：" + (string.IsNullOrEmpty(talentNames) ? "無" : talentNames), 17, TextAnchor.MiddleRight);
                talentLbl.color = new Color(0.65f, 0.92f, 0.78f);
                talentLbl.raycastTarget = true;
                Anchor(talentLbl.rectTransform, new(0.68f, 0), new(1, 0), new(0, 8), new(-18, 38));
                var ids = candidate.talents;
                TalentChip(talentLbl.rectTransform, () => TalentTips.Text(ids), false);
            }
        }

        /// <summary>v1126d: whole percents for the 成／敗 column; when the rows are one distribution (forge grades)
        /// they are rounded by largest remainder so they add up to exactly 100.</summary>
        private static int[] WholePercents(float[] chances)
        {
            var whole = chances.Select(chance => Mathf.RoundToInt(chance * 100)).ToArray();
            if (chances.Length < 2 || Mathf.Abs(chances.Sum() - 1f) > .02f) return whole;
            var floors = chances.Select(chance => Mathf.FloorToInt(chance * 100 + 1e-4f)).ToArray();
            int missing = 100 - floors.Sum();
            foreach (int index in Enumerable.Range(0, chances.Length).OrderByDescending(i => chances[i] * 100 - floors[i]).Take(Mathf.Max(0, missing)))
                floors[index]++;
            return floors;
        }

        private void AssignmentOutcomeTable(GameState state, string action, string member,
            (string Label, float Chance, string Success, string Failure)[] outcomes, IReadOnlyList<string> party)
        {
            outcomes ??= state.AssignmentOutcomes(action, member, party);
            if (outcomes.Length == 0) return;
            float w = PickerWidth();
            string note = action switch
            {
                "explore" => "兩項分開判定，落空仍會巡山遇事。行動力、出勤與已有傳聞照常耗用。",
                "gather_rumors" => "無論有無探得秘境，均記下江湖傳聞。",
                "diplomacy" => "以下為交涉前估算，席間所選說辭可改變成敗與條款。",
                "recruit" => "尋訪必得人選；生活天分逐名判定。",
                "patronage" => "求取庇護耗用行動力 1，並記使者出勤 1 次。",
                _ => "以下為各品級的成品機率，每次必得 1 件。"
            };
            float height = action == "patronage" ? 70 : 40;
            var box = CreationRow($"判定結果・{state.SparName(member)}", 82 + outcomes.Length * height);
            MapUi.Text(box, $"判定結果・{state.SparName(member)}　{note}", 10, 0, w - 20, 40, 20, Ink);
            string[] labels = { "判定", "成／敗", "成功所得", "失手後果" };
            for (int col = 0; col < labels.Length; col++)
                MapUi.Text(box, labels[col], col * w / 4 + 10, 40, w / 4 - 20, 34, 19, Ink);
            int[] percents = WholePercents(outcomes.Select(outcome => outcome.Chance).ToArray());
            for (int i = 0; i < outcomes.Length; i++)
            {
                var outcome = outcomes[i];
                string[] items = { outcome.Label, $"{percents[i]}%／{100 - percents[i]}%", outcome.Success, outcome.Failure };
                var strip = MapUi.Kit(box, "判定", 0, 76 + i * height, w, height - 2, "Wood", false);
                for (int col = 0; col < items.Length; col++)
                    MapUi.Text(strip, items[col], col * w / 4 + 10, 0, w / 4 - 20, height - 2, 19, MapUi.Paper);
            }
        }
    }
}
