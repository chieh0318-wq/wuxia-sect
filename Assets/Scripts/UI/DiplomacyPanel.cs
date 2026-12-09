using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    /// <summary>
    /// 外交折衝: a full-screen scroll over the world map with the faction roster, the selected faction's
    /// attitude / ties / nine diplomatic actions, the two victory routes side by side and the 外交急報 pop-up.
    /// </summary>
    public sealed class DiplomacyPanel
    {
        private const int RowHeight = 66, ListWidth = 450, ListHeight = 700;
        private static readonly Color Soft = new(.83f, .72f, .55f), Jade = new(.20f, .39f, .28f);
        private readonly WorldMapData data;
        private readonly Action changed;
        private readonly Action<MapFaction> focusOnMap;
        private readonly RectTransform root, listView, rows, detail, side, wide, overlay;
        private readonly Text header;
        private readonly Button factionsTab, specialTab, victoryTab;
        private GameState state;
        private MapFaction selected;
        private DiploAction selectedAction;
        private string result = "";
        private bool victoryView, specialView, manualExchangeView;
        private DiplomacyTalk talk;
        private bool audiencePlaying;
        private readonly Dictionary<string, string> lastDissent = new();
        public bool IsOpen => root.gameObject.activeSelf;
        public bool EventOpen => overlay.gameObject.activeSelf;
        internal bool TalkCommitted => talk?.Committed == true || audiencePlaying;
        internal event Action Closed;

        internal DiplomacyPanel(Transform parent, WorldMapData data, Action changed, Action<MapFaction> focusOnMap = null)
        {
            this.data = data;
            this.changed = changed;
            this.focusOnMap = focusOnMap;
            root = MapUi.Docket(parent, "外交折衝", 0, 0, 1600, 900, false);
            var masthead = MapUi.Kit(root, "刊首", 12, 8, 1576, 80, "Wood");
            MapUi.Text(masthead, "外交折衝", 27, 6, 250, 68, 36, MapUi.Paper);
            header = MapUi.Text(masthead, "", 290, 14, 1066, 52, 20, MapUi.Paper, TextAnchor.MiddleLeft, "Numbers");
            MapUi.Button(masthead, "返回地圖", 1376, 16, 176, 48, Close, MapUi.Red);
            MapUi.Docket(root, "外交卷冊", 14, 99, 1572, 784);
            factionsTab = MapUi.Button(root, "江湖勢力", 34, 113, 144, 44, () => SelectRoster(false));
            specialTab = MapUi.Button(root, "朝廷・諸勢力", 187, 113, 144, 44, () => SelectRoster(true));
            victoryTab = MapUi.Button(root, "勝利之路", 340, 113, 144, 44, ShowVictoryTab);

            MapUi.Kit(root, "名冊", 26, 158, 466, 716, "Wood", false);
            listView = MapUi.Panel(root, "名冊視窗", 34, 166, ListWidth, ListHeight, Soft);
            listView.gameObject.AddComponent<RectMask2D>();
            rows = MapUi.Rect(listView, "名冊", 0, 0, ListWidth, 0);
            var scroll = listView.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = listView;
            scroll.content = rows;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 65;

            detail = MapUi.Rect(root, "勢力詳情", 506, 113, 630, 760);
            side = MapUi.Rect(root, "勝利摘要", 1156, 113, 410, 760);
            wide = MapUi.Rect(root, "勝利之路", 34, 166, 1532, 700);
            overlay = MapUi.Panel(root, "外交急報", 0, 0, 1600, 900, new Color(.02f, .02f, .02f, .62f));
            overlay.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
        }

        internal void Open(GameState state, MapFaction focus = null)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            selected = focus ?? selected;
            specialView = selected?.Court == true;
            selected ??= Roster().FirstOrDefault();
            victoryView = false;
            result = "";
            selectedAction = GameState.DiploActionById("gift");
            root.gameObject.SetActive(true);
            root.SetAsLastSibling();
            overlay.gameObject.SetActive(false);
            Refresh();
        }

        internal void OpenPendingEvent()
        {
            if (state?.PendingDiploEvent != null) ShowEvent();
        }

        public void Close()
        {
            if (!IsOpen || TalkCommitted) return;
            state.EnvoyId = null;
            talk = null;
            overlay.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        internal void ShowVictoryTab()
        {
            victoryView = true;
            Refresh();
        }

        internal void Select(MapFaction faction)
        {
            selected = faction;
            specialView = faction.Court;
            result = "";
            victoryView = false;
            manualExchangeView = false;
            Refresh();
        }

        private void BeginTalk(DiploAction action)
        {
            if (talk != null || state.DiploBlock(action, selected) != null) return;
            var scene = DiplomacyDialogue.Data.actions.FirstOrDefault(entry => entry.id == action.id && entry.options.Length > 0);
            if (scene == null) return;
            var faction = selected;
            void ChooseEnvoy()
            {
                overlay.gameObject.SetActive(false);
                if (state.ChooseEnvoy == null) OpenTalk(scene, faction, action, null);
                else state.ChooseEnvoy(action, faction, id => { state.EnvoyId = id; OpenTalk(scene, faction, action, null); });
            }

            if (action.id is "intimidate" or "merge")
            {
                var confirmation = Popup("確認・" + action.name, faction.Label, PortraitService.Resolve(state.FactionPortrait(faction)));
                MapUi.Text(confirmation, action.desc, 224, 140, 616, 210, 22, MapUi.Ink, TextAnchor.UpperLeft);
                MapUi.Button(confirmation, "取消", 146, 520, 280, 60, () => overlay.gameObject.SetActive(false));
                MapUi.Button(confirmation, "確認遣使", 454, 520, 280, 60, ChooseEnvoy, MapUi.Red);
                return;
            }
            ChooseEnvoy();
        }

        private void OpenTalk(TalkScene scene, MapFaction faction, DiploAction action, DiploEvent incident)
        {
            lastDissent.TryGetValue(faction.id, out string previous);
            talk = new DiplomacyTalk(overlay, state, data, faction, scene, action, incident, previous, role =>
            {
                if (role != null) lastDissent[faction.id] = role;
            }, text =>
            {
                state.EnvoyId = null;
                talk = null;
                overlay.gameObject.SetActive(false);
                if (text != null)
                {
                    result = text;
                    changed?.Invoke();
                }
                Refresh();
            });
        }

        private void SelectRoster(bool special)
        {
            specialView = special;
            victoryView = false;
            if (selected?.Court != special)
            {
                selected = Roster().FirstOrDefault();
                result = "";
            }
            Refresh();
        }

        private IEnumerable<MapFaction> Roster() => data.Factions.Where(faction => faction.Court == specialView)
            .OrderBy(f => Diplomacy.Group(f) switch { "jianghu" => 0, "court" => 1, _ => 2 })
            .ThenByDescending(f => state?.IsFactionKnown(f.id) ?? true)
            .ThenByDescending(f => state?.Attitude(f) ?? 0);

        private void Refresh()
        {
            if (state == null) return;
            int eloquence = state.Eloquence(out string envoy);
            header.text = $"銀兩 {state.Silver}　行動力 {state.ActionPoints}／{state.ApMax}　使者 {envoy}（口才 {eloquence}）\n" +
                $"總聲望 {state.Reputation}　善 {state.GoodFame}　惡 {state.EvilFame}　中立 {state.NeutralFame}　{state.FameSpectrum}";
            MapUi.Select(factionsTab, !victoryView && !specialView);
            MapUi.Select(specialTab, !victoryView && specialView);
            MapUi.Select(victoryTab, victoryView);
            listView.gameObject.SetActive(!victoryView);
            detail.gameObject.SetActive(!victoryView);
            side.gameObject.SetActive(!victoryView);
            wide.gameObject.SetActive(victoryView);
            if (victoryView)
            {
                DrawVictory();
                return;
            }
            DrawRoster();
            DrawDetail();
            DrawSide();
        }

        // ---- Roster ----------------------------------------------------------------------------

        private void DrawRoster()
        {
            MapUi.Clear(rows);
            int index = 0;
            foreach (var faction in Roster())
            {
                bool known = state.IsFactionKnown(faction.id);
                int attitude = state.Attitude(faction);
                int ties = state.Ties(faction.id);
                bool chosen = faction == selected;
                var row = MapUi.Button(rows, "", 0, index * RowHeight, ListWidth - 14, RowHeight - 6, () => Select(faction),
                    chosen ? new Color(.89f, .68f, .48f) : index % 2 == 0 ? MapUi.Paper : new Color(.90f, .82f, .68f));
                row.name = "勢力:" + faction.id;
                var rect = (RectTransform)row.transform;
                MapUi.Portrait(rect, known ? PortraitService.Resolve(faction.PortraitId) : null, 17, 5, 45, 50);
                MapUi.Panel(rect, "旗色", 6, 8, 8, RowHeight - 22, faction.Tint).GetComponent<Image>().raycastTarget = false;
                MapUi.Text(rect, faction.Label, 70, 2, 164, 30, 21, chosen ? MapUi.Red : MapUi.Ink, TextAnchor.MiddleLeft, "Names");
                string tags = ties != 0 ? "・" + string.Join("・", Diplomacy.TieNames(ties).Split('・').Take(2)) : "";
                string distTag = DistanceTag(faction.seat);
                MapUi.Text(rect, (known ? Diplomacy.GroupName(faction) : "未探明") + (distTag.Length > 0 ? "・" + distTag : "") + tags, 70, 32, 230, 26, 17,
                    (ties & (Diplomacy.Alliance | Diplomacy.Vassal | Diplomacy.Merged)) != 0 ? Jade : MapUi.Red);
                MapUi.Text(rect, known ? $"{Diplomacy.AttitudeLabel(attitude)} {attitude:+0;-0;0}" : "態度 ？", 238, 2, 190, 30, 19,
                    known ? Diplomacy.AttitudeColor(attitude) : MapUi.Ink, TextAnchor.MiddleRight, "Numbers");
                if (known) Bar(rect, 252, 42, 176, 8, attitude);
                index++;
            }
            rows.sizeDelta = new Vector2(ListWidth, index * RowHeight);
        }

        /// <summary>A centred attitude bar: −100 fills left in red, +100 fills right in jade.</summary>
        private static void Bar(Transform parent, float x, float y, float width, float height, int attitude)
        {
            MapUi.Panel(parent, "態度槽", x, y, width, height, new Color(.45f, .37f, .27f, .35f)).GetComponent<Image>().raycastTarget = false;
            float half = width / 2, fill = half * Mathf.Abs(attitude) / 100f;
            var bar = MapUi.Panel(parent, "態度", attitude >= 0 ? x + half : x + half - fill, y, fill, height,
                attitude >= 0 ? Jade : MapUi.Red);
            bar.GetComponent<Image>().raycastTarget = false;
            MapUi.Panel(parent, "中線", x + half - 1, y - 3, 2, height + 6, MapUi.Ink).GetComponent<Image>().raycastTarget = false;
        }

        private string DistanceTag(string targetSeat)
        {
            if (state == null || string.IsNullOrEmpty(targetSeat)) return "";
            string home = state.Story?.mapNode;
            if (string.IsNullOrEmpty(home)) return "";
            if (home == targetSeat) return "同城";
            var q = new Queue<(string id, int hops)>();
            var seen = new HashSet<string> { home };
            q.Enqueue((home, 0));
            while (q.Count > 0)
            {
                var (cur, h) = q.Dequeue();
                if (h >= 12) continue;
                foreach (var edge in data.Roads)
                {
                    string next = edge.a == cur ? edge.b : edge.b == cur ? edge.a : null;
                    if (next == null || !seen.Add(next)) continue;
                    if (next == targetSeat)
                    {
                        string zone = h + 1 <= 2 ? "近鄰" : h + 1 <= 4 ? "周邊" : "遠方";
                        return $"{zone}・{h + 1}站";
                    }
                    q.Enqueue((next, h + 1));
                }
            }
            return "遠方";
        }

        // ---- Selected faction ------------------------------------------------------------------

        private void DrawDetail()
        {
            MapUi.Clear(detail);
            if (selected == null) return;
            var faction = selected;
            bool known = state.IsFactionKnown(faction.id);
            int attitude = state.Attitude(faction), ties = state.Ties(faction.id);
            MapUi.Portrait(detail, known ? PortraitService.Resolve(state.FactionPortrait(faction)) : null, 0, 4, 120, 156);
            if (!known) MapUi.Text(detail, "？", 0, 4, 120, 156, 54, MapUi.Paper, TextAnchor.MiddleCenter);
            MapUi.Text(detail, faction.Label, 136, 0, 300, 46, 31, MapUi.Ink, TextAnchor.MiddleLeft, "Names");
            string seatId = state.FactionSeat(faction);
            if (focusOnMap != null && !string.IsNullOrEmpty(seatId))
                MapUi.Button(detail, "地圖查看 ›", 446, 4, 118, 38, () => { Close(); focusOnMap(faction); }, MapUi.Red, 18);
            var tradeable = known ? state.AiTradeableManuals(faction.id) : Array.Empty<MartialArt>();
            if (tradeable.Length > 0)
                MapUi.Button(detail, $"秘笈交換（{tradeable.Length}）›", 446, 44, 118, 34, () =>
                {
                    manualExchangeView = !manualExchangeView;
                    DrawSide();
                }, manualExchangeView ? MapUi.Red : null, 15);
            var flag = MapUi.Panel(detail, "勢力旗", 574, 0, 50, 70, faction.Tint);
            flag.GetComponent<Image>().raycastTarget = false;
            MapUi.Text(flag, faction.Label.Substring(0, 1), 0, 4, 50, 56, 32, MapUi.Paper, TextAnchor.MiddleCenter, "Names");
            string dist = DistanceTag(seatId);
            MapUi.Text(detail, $"{Diplomacy.GroupName(faction)}・{faction.TypeName}（{faction.AiStyleLabel}）　{data.NodeLabel(seatId)}{(dist.Length > 0 ? $"（{dist}）" : "")}", 136, 48, 430, 28, 18, MapUi.Red);
            MapUi.Text(detail, known ? $"首領　{state.FactionLeaderName(faction)}" : "首領　尚待打探（可遣使拜訪）", 136, 78, 494, 28, 19, MapUi.Ink);
            MapUi.Text(detail, "態度", 136, 110, 70, 30, 20, MapUi.Ink);
            MapUi.Text(detail, known ? $"{Diplomacy.AttitudeLabel(attitude)}　{attitude:+0;-0;0}" : "？", 206, 110, 230, 30, 22,
                known ? Diplomacy.AttitudeColor(attitude) : MapUi.Ink, TextAnchor.MiddleLeft, "Numbers");
            if (known && !faction.IsMinorPower)
            {
                string warBlock = state.DeclareWarBlock(faction);
                bool alreadyHostile = warBlock != null && warBlock.Contains("已處於敵對");
                var warBtn = MapUi.Button(detail, alreadyHostile ? "已交惡・可攻打" : "下戰書・行1", 446, 102, 178, 36, () =>
                {
                    ShowDeclareWarDialog(faction);
                }, alreadyHostile ? null : MapUi.Red, 15);
                warBtn.name = "下戰書宣戰";
                warBtn.interactable = warBlock == null;
                var warLabel = warBtn.GetComponentInChildren<Text>();
                if (warLabel != null)
                {
                    warLabel.resizeTextForBestFit = true;
                    warLabel.resizeTextMinSize = 13;
                    warLabel.resizeTextMaxSize = 16;
                    warLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
                    warLabel.verticalOverflow = VerticalWrapMode.Truncate;
                }
            }
            if (known)
            {
                Bar(detail, 136, 142, 494, 6, attitude);
                var fame = FactionFame.Of(faction);
                int total = state.FactionFameTotal(faction);
                MapUi.Text(detail, $"總聲望 {total}　善 {fame.good}　惡 {fame.evil}　中立 {total - fame.good - fame.evil}　{GameState.Spectrum(fame.good, fame.evil)}",
                    136, 148, 494, 23, 18, MapUi.Ink);
            }

            int strength = Diplomacy.Strength(faction), prestige = state.Prestige;
            string fameEdge = known ? $"　聲望差 {state.FameGap(faction) * 100:+0;-0;0} 點" : "";
            MapUi.Text(detail, $"實力 {strength}　本派聲威 {prestige}{fameEdge}", 0, 170, 630, 28, 19, MapUi.Ink);
            var tie = state.Tie(faction.id);
            string tribute = (ties & Diplomacy.Vassal) != 0
                ? $"　朝貢每月 {Mathf.Clamp(faction.money / 600, 5, 30)} 兩・附庸 {state.MonthStamp - (tie?.since ?? state.MonthStamp)} 個月" : "";
            MapUi.Text(detail, "盟約　" + Diplomacy.TieNames(ties) + tribute, 0, 200, 630, 28, 19, ties != 0 ? Jade : MapUi.Ink);
            var rivals = Diplomacy.Rivals(faction.id).Select(GameState.FindFaction).Where(f => f != null).Select(f => f.Label).ToArray();
            MapUi.Text(detail, rivals.Length > 0 ? "宿敵　" + string.Join("、", rivals) + "（與其交好會招宿敵記恨）" : "宿敵　無",
                0, 228, 630, 28, 18, MapUi.Ink);
            MapUi.Panel(detail, "分隔", 0, 262, 630, 2, new Color(.65f, .51f, .34f)).GetComponent<Image>().raycastTarget = false;

            MapUi.Kit(detail, "行動卷", -8, 266, 646, 365, "Wood", false);
            var actions = Diplomacy.Data.actions ?? Array.Empty<DiploAction>();
            for (int i = 0; i < actions.Length && i < 9; i++)
            {
                var action = actions[i];
                float x = i % 3 * 214, y = 276 + i / 3 * 114;
                string block = state.DiploBlock(action, faction);
                var button = MapUi.Button(detail, action.name, x, y, 202, 48, () => SelectAction(action), action == selectedAction ? MapUi.Red : null, 21);
                button.name = "外交:" + action.id;
                string cost = $"行動力{action.ap}" + (action.silver > 0 ? $"・銀兩{action.silver}" : "") +
                    (action.reputation > 0 ? $"・聲望{action.reputation}" : "");
                MapUi.Text(detail, cost, x, y + 52, 202, 26, 18, MapUi.Paper, TextAnchor.MiddleCenter, "Numbers");
                MapUi.Text(detail, block == null ? $"成功率 {state.DiploChance(action, faction):P0}" + (known && state.FameAffinity(action, faction) > 0 ? $"・善惡 +{state.FameAffinity(action, faction) * 100:0} 點" : "") +
                    (state.VigilanceDiploPenalty(faction) > 0 ? $"・警戒 −{state.VigilanceDiploPenalty(faction) * 100:0} 點" : "") : block, x, y + 80, 202, 28, 18,
                    block == null ? MapUi.Gold : new Color(.96f, .62f, .50f), TextAnchor.MiddleCenter);
            }
            string note = string.IsNullOrEmpty(result)
                ? selectedAction?.desc ?? "" : result;
            MapUi.Kit(detail, "結果", 0, 650, 630, 104, "Wood", false);
            var noteText = MapUi.Text(detail, note, 16, 658, selectedAction == null ? 594 : 420, 88, 18, MapUi.Paper, TextAnchor.UpperLeft, "Narration");
            noteText.resizeTextForBestFit = true;
            noteText.resizeTextMinSize = 13;
            noteText.resizeTextMaxSize = 18;
            noteText.verticalOverflow = VerticalWrapMode.Truncate;
            if (selectedAction != null)
            {
                var enter = MapUi.Button(detail, "入席議事", 454, 675, 160, 52, () => BeginTalk(selectedAction), MapUi.Red);
                enter.interactable = state.DiploBlock(selectedAction, faction) == null;
            }
        }

        // ---- Victory summary -------------------------------------------------------------------

        private void SelectAction(DiploAction action)
        {
            selectedAction = action;
            manualExchangeView = false;
            result = "";
            DrawDetail();
            DrawSide();
        }

        private void DrawSide()
        {
            MapUi.Clear(side);
            var docket = MapUi.Docket(side, "席前進言", 0, 0, 410, 516, false);
            if (manualExchangeView && selected != null)
            {
                MapUi.Text(docket, $"秘笈交換　／　{selected.Label}", 20, 13, 300, 44, 24, MapUi.Gold);
                MapUi.Button(docket, "返回", 330, 16, 62, 34, () => { manualExchangeView = false; DrawSide(); }, null, 16);
                var manuals = state.AiTradeableManuals(selected.id);
                string exBlock = state.ManualExchangeBlock(selected);
                if (exBlock != null)
                    MapUi.Text(docket, exBlock, 20, 62, 370, 48, 17, new Color(.96f, .62f, .50f), TextAnchor.UpperLeft);
                int my = exBlock != null ? 114 : 68;
                foreach (var art in manuals.Take(3))
                {
                    var card = MapUi.Kit(docket, art.name, 14, my, 382, 128, "Xuan", false);
                    MapUi.Text(card, $"《{art.name}》　{art.tier} 階・{EffectText.LineName(art.category)}", 12, 8, 358, 28, 19, MapUi.Red);
                    var offers = state.PlayerExchangeableManualsFor(art);
                    int tradeCost = state.ManualExchangeSilver(art, selected, true);
                    int giftCost = state.ManualExchangeSilver(art, selected, false);
                    var capturedArt = art;
                    if (offers.Length > 0)
                    {
                        var offer = offers[0];
                        var tradeBtn = MapUi.Button(card, $"以《{offer.name}》抄本換取（銀{tradeCost}・行1）", 12, 42, 358, 36, () =>
                        {
                            ExchangeManual(capturedArt, offer);
                        }, MapUi.Red, 15);
                        tradeBtn.interactable = exBlock == null && state.Silver >= tradeCost;
                    }
                    else
                    {
                        MapUi.Text(card, "尚無相近品階秘笈可互抄，可用厚禮拓印。", 12, 44, 358, 28, 15, MapUi.Ink);
                    }
                    bool canGift = exBlock == null && (state.Attitude(selected) >= 40 || state.HasTie(selected.id, Diplomacy.Alliance)) && state.Silver >= giftCost;
                    var giftBtn = MapUi.Button(card, $"厚禮拓印（銀{giftCost}・行1・需友善40/同盟）", 12, 84, 358, 34, () =>
                    {
                        ExchangeManual(capturedArt, null);
                    }, null, 14);
                    giftBtn.interactable = canGift;
                    my += 136;
                }
                if (manuals.Length == 0)
                    MapUi.Text(docket, "對方已無本門尚未收藏之秘笈。", 20, 74, 370, 40, 19, MapUi.Paper);
            }
            else
            {
                MapUi.Text(docket, "席前進言　／　" + selectedAction?.name, 20, 13, 370, 52, 27, MapUi.Gold);
                if (selected != null && state.IsFactionKnown(selected.id) && GameState.Patronage(selected) is PatronageTerms terms)
                {
                    var faction = selected;
                    bool active = state.Patron?.id == faction.id;
                    MapUi.Text(docket, terms.label + (active ? "・已立約" : ""),
                        20, 82, 365, 48, 27, MapUi.Gold);
                    MapUi.Text(docket, "所得　" + terms.Benefit, 20, 146, 365, 64, 20, MapUi.Paper, TextAnchor.UpperLeft);
                    MapUi.Text(docket, "代價　" + terms.Cost, 20, 225, 365, 64, 20, MapUi.Paper, TextAnchor.UpperLeft);
                    string block = active ? null : state.PatronBlock(faction);
                    MapUi.Text(docket, block ?? (active ? "解除後，對方態度 −10。" : "派使議約需行動力 1。"),
                        20, 314, 365, 60, 19, MapUi.Gold, TextAnchor.UpperLeft);
                    var patronButton = MapUi.Button(docket, active ? "解除約書" : "遣使議約 ›", 20, 401, 365, 51, () =>
                    {
                        if (active) ConfirmRelease(faction);
                        else state.ChoosePatronEnvoy?.Invoke(terms.label, faction, id => SeekPatron(faction, terms.label, id));
                    }, MapUi.Red);
                    patronButton.interactable = block == null;
                }
                else if (selected != null && selectedAction != null)
                {
                    var available = state.Disciples.Where(d => d != null && d.injury < 3).ToList();
                    var pickedIds = new HashSet<string>();
                    var advisors = new List<(string name, string roleLine, string portrait, string gender, string advice)>();

                    // Seat 1: 軍師（青梅竹馬）
                    var friendDisciple = available.FirstOrDefault(d => d.id == state.FriendId);
                    var friendChar = (M2Data.Load<CharacterCatalog>("characters").storyCharacters ?? Array.Empty<StoryCharacter>())
                        .FirstOrDefault(c => c != null && c.id == state.FriendId);
                    string fName = friendDisciple?.name ?? friendChar?.name;
                    if (!string.IsNullOrEmpty(fName))
                    {
                        pickedIds.Add(state.FriendId);
                        string fPort = friendDisciple != null
                            ? PortraitService.IdOrDefault(friendDisciple.portrait, friendDisciple.id)
                            : PortraitService.IdOrDefault(friendChar?.portrait, state.FriendId);
                        string fGender = friendDisciple?.gender ?? friendChar?.gender ?? "女";
                        advisors.Add((fName, "軍師・竹馬之交", fPort, fGender, FriendAdvice(selected, selectedAction)));
                    }

                    // Seat 2: 門內位階最高者
                    var topRank = available.Where(d => !pickedIds.Contains(d.id))
                        .OrderByDescending(d => AssignmentSystem.RankGrade(state, d.id))
                        .ThenByDescending(d => RankSystem.Index(state.FighterRank(d)))
                        .FirstOrDefault();
                    if (topRank != null)
                    {
                        pickedIds.Add(topRank.id);
                        string rTitle = GameState.DisplayTitle(state, topRank);
                        advisors.Add((topRank.name, $"位階最高・{rTitle}",
                            PortraitService.IdOrDefault(topRank.portrait, topRank.id), topRank.gender,
                            AdvisorLineFor(topRank, isRankSeat: true)));
                    }

                    // Seat 3: 魅力最高者
                    var topCharm = available.Where(d => !pickedIds.Contains(d.id))
                        .OrderByDescending(d => AssignmentSystem.Attribute(state, d.id, "cha"))
                        .ThenByDescending(d => AssignmentSystem.Attribute(state, d.id, "wit"))
                        .FirstOrDefault();
                    if (topCharm != null)
                    {
                        pickedIds.Add(topCharm.id);
                        int cha = AssignmentSystem.Attribute(state, topCharm.id, "cha");
                        string cTitle = GameState.DisplayTitle(state, topCharm);
                        advisors.Add((topCharm.name, $"魅力 {cha}・{cTitle}",
                            PortraitService.IdOrDefault(topCharm.portrait, topCharm.id), topCharm.gender,
                            AdvisorLineFor(topCharm, isRankSeat: false)));
                    }

                    int y = 70;
                    foreach (var adv in advisors)
                    {
                        var paper = MapUi.Kit(docket, adv.name, 12, y, 386, 138, "Xuan", false);
                        MapUi.Portrait(paper, PortraitService.Resolve(adv.portrait, adv.gender), 10, 12, 76, 112);
                        MapUi.Text(paper, $"{adv.name}　{adv.roleLine}", 98, 10, 274, 30, 20, MapUi.Red);
                        MapUi.Text(paper, adv.advice, 98, 46, 274, 82, 18, MapUi.Ink, TextAnchor.UpperLeft, "Narration");
                        y += 145;
                    }
                }
            }

            var report = MapUi.Docket(side, "急報與局勢", 0, 528, 410, 232);
            var v = state.Victory;
            MapUi.Text(report, "勝利之路", 20, 12, 368, 34, 23, MapUi.Red);
            MapUi.Text(report, $"據點 {v.Held}／{v.Rules.conquestNodes}　歸心 {v.Loyal}／{v.Rules.loyalNeeded}",
                20, 50, 370, 34, 19, MapUi.Ink);
            MapUi.Text(report, "外交急報", 20, 96, 368, 34, 23, MapUi.Red);
            var pending = state.PendingDiploEvent;
            if (pending == null) MapUi.Text(report, "目前沒有待決急報。", 20, 136, 368, 40, 19, MapUi.Ink);
            else
            {
                MapUi.Text(report, $"{pending.title}・{state.PendingDiploTarget?.Label}", 20, 130, 368, 34, 19, MapUi.Ink);
                MapUi.Button(report, "處理急報", 20, 173, 370, 42, ShowEvent, MapUi.Red);
            }
        }

        private void ExchangeManual(MartialArt requested, MartialArt offered)
        {
            var faction = selected;
            int attitude = state.Attitude(faction);
            int ap = state.ActionPoints;
            string result = state.ExchangeAiManual(faction, requested.id, offered?.id);
            string request = offered == null ? $"願備厚禮，求拓印《{requested.name}》。"
                : $"願以《{offered.name}》抄本換取《{requested.name}》。";
            PresentAudience(faction, "秘笈交換", request, result,
                state.ActionPoints < ap ? DiplomacyAudience.Accepted : null, attitude);
        }

        private void SeekPatron(MapFaction faction, string title, string envoyId)
        {
            int attitude = state.Attitude(faction);
            int ap = state.ActionPoints;
            var envoy = state.Disciples.FirstOrDefault(person => person.id == envoyId);
            string result = state.SeekPatron(faction, envoyId);
            string stamp = state.ActionPoints < ap ? DiplomacyAudience.Stamp(state.Patron?.id == faction.id) : null;
            PresentAudience(faction, title, "奉掌門之命，前來商議約書。", result, stamp, attitude, envoy);
        }

        private void ConfirmRelease(MapFaction faction)
        {
            var confirmation = Popup("解除約書", faction.Label, PortraitService.Resolve(state.FactionPortrait(faction)));
            MapUi.Text(confirmation, $"解除後將失去約書提供的庇護，{faction.Label}態度 −10。",
                224, 140, 616, 210, 22, MapUi.Ink, TextAnchor.UpperLeft);
            MapUi.Button(confirmation, "取消", 146, 520, 280, 60, () => overlay.gameObject.SetActive(false));
            MapUi.Button(confirmation, "確認解除", 454, 520, 280, 60, () =>
            {
                int attitude = state.Attitude(faction);
                string result = state.ReleasePatron();
                PresentAudience(faction, "解除約書", "奉掌門之命，前來交還約書。", result,
                    state.Patron == null ? DiplomacyAudience.Replied : null, attitude);
            }, MapUi.Red);
        }

        private void PresentAudience(MapFaction faction, string title, string request, string result,
            string stamp, int attitude, DiscipleData envoy = null)
        {
            if (stamp != null && DiplomacyAudience.Enabled)
            {
                var scene = DiplomacyAudience.Compose(state, faction, title, false, "「" + request + "」",
                    result.Split('\n')[0], stamp, attitude, envoy);
                audiencePlaying = DiplomacyAudience.Show(overlay, scene, ShowResult);
                if (audiencePlaying) return;
            }
            ShowResult();

            void ShowResult()
            {
                audiencePlaying = false;
                overlay.gameObject.SetActive(false);
                ApplyResult(result);
            }
        }

        private void ApplyResult(string text)
        {
            result = text;
            changed?.Invoke();
            Refresh();
        }

        private string FriendAdvice(MapFaction faction, DiploAction action)
        {
            if (faction == null || action == null) return "先看清局勢再出手。";
            int str = Diplomacy.Strength(faction), prestige = state.Prestige;
            bool warlord = faction.aiPrimary == "warlord";
            string tone = warlord ? $"{faction.Label}行事窮兵黷武，不可只看一時笑臉。" :
                str > prestige + 15 ? $"{faction.Label}實力尚在本派之上，宜先蓄勢。" :
                $"以本派如今聲威，與{faction.Label}周旋頗有底氣。";
            string actTip = action.id switch
            {
                "gift" or "visit" => "先打通情面，日後無論借路、通商或換書都好說話。",
                "trade" => "互市既利銀庫，也是探聽對方虛實的最好門路。",
                "pact" or "alliance" => "盟約一立，宿敵必生嫌隙，出使前先掂量周邊勢力。",
                "intimidate" or "vassal" or "merge" => "此舉最看聲威與實力差，若氣勢壓不住反倒招怨。",
                _ => "見機行事，莫要徒耗銀兩與行動力。"
            };
            return tone + actTip;
        }

        private string AdvisorLineFor(DiscipleData member, bool isRankSeat)
        {
            var cast = CastDialogue.Find(member.id);
            if (cast != null) return Preview(member);
            int cha = AssignmentSystem.Attribute(state, member.id, "cha");
            return isRankSeat
                ? $"論門中位階與戰力，{selected.Label}（{selected.AiStyleLabel}）之底細我已記在心上，{selectedAction.name}一事可放手去辦。"
                : $"憑藉儀表與口才（魅力 {cha}），此番赴{data.NodeLabel(state.FactionSeat(selected))}交涉「{selectedAction.name}」，當能替山門爭得幾分體面。";
        }

        private string Preview(DiscipleData member)
        {
            var cast = CastDialogue.Find(member.id);
            string tier = CastDialogue.Tier(CastDialogue.Score(state, member));
            int attitude = state.Attitude(selected);
            string band = attitude < 0 ? "cold" : attitude < 25 ? "neutral" : "warm";
            var scene = DiplomacyDialogue.Data.actions.FirstOrDefault(entry => entry.id == selectedAction.id);
            var advice = scene?.advisors.Where(a => a.role == cast?.role && (a.tier == tier || a.tier == "any")
                && (a.band == band || a.band == "any")).OrderByDescending(a => (a.tier == tier ? 2 : 0) + (a.band == band ? 1 : 0))
                .FirstOrDefault();
            string line = tier == "frosty" ? $"「{selectedAction.name}」？" + cast?.advisorVoice?.frosty?.advisor : advice?.text;
            if (string.IsNullOrWhiteSpace(line))
                line = "先看清對方的條件，再決定要不要遣使。";
            return CastDialogue.Format(state, Diplomacy.Fill(line, selected), member.id)
                .Replace("{faction}", selected.Label).Replace("{silver}", selectedAction.silver.ToString())
                .Replace("{seat}", data.NodeLabel(state.FactionSeat(selected)));
        }

        /// <summary>Detailed military and diplomatic progress alongside the quest panel’s four routes.</summary>
        private void DrawVictory()
        {
            MapUi.Clear(wide);
            var v = state.Victory;
            var rules = v.Rules;
            Column(0, "武力征服", "以武立威", state.Route("conquest").Met,
                $"率眾攻討草莽據點、或併入其他門派，讓轄下據點達到 {rules.conquestNodes} 處，且聲望 ≥ {rules.conquestReputation}，守穩 {RouteRules.Data.conquest.holdMonths} 個月。",
                new[]
                {
                    ($"轄下據點　{v.Held}／{rules.conquestNodes}", v.Held / (float)rules.conquestNodes, v.Held >= rules.conquestNodes),
                    ($"本派聲望　{v.Reputation}／{rules.conquestReputation}", v.Reputation / (float)rules.conquestReputation, v.Reputation >= rules.conquestReputation)
                }, (state.Story.heldNodes ?? Array.Empty<string>()).Select(id => (data.NodeLabel(id), "本派旗號", true)).ToArray(),
                "代價：每次攻討 2 行動力並有負傷風險；轄下據點 ≥ 6 時，冷淡的勢力會更忌憚本派。");
            Column(778, "外交勝利", "江湖盟主", state.Route("diplomacy").Met,
                $"{state.JianghuCount} 個江湖勢力中，結義＋附庸＋併入 ≥ {rules.loyalNeeded}（其中附庸／併入 ≥ {rules.subjectNeeded}），且聲望 ≥ {rules.reputationNeeded}，維持 {RouteRules.Data.diplomacy.holdMonths} 個月。",
                new[]
                {
                    ($"歸心勢力　{v.Loyal}／{rules.loyalNeeded}", v.Loyal / (float)rules.loyalNeeded, v.Loyal >= rules.loyalNeeded),
                    ($"附庸／併入　{v.Subjects}／{rules.subjectNeeded}", v.Subjects / (float)rules.subjectNeeded, v.Subjects >= rules.subjectNeeded),
                    ($"本派聲望　{v.Reputation}／{rules.reputationNeeded}", v.Reputation / (float)rules.reputationNeeded, v.Reputation >= rules.reputationNeeded)
                }, data.Factions.Where(Diplomacy.Jianghu).Select(f =>
                {
                    int ties = state.Ties(f.id);
                    bool loyal = (ties & (Diplomacy.Alliance | Diplomacy.Vassal | Diplomacy.Merged)) != 0;
                    string label = (ties & Diplomacy.Merged) != 0 ? "已併入" : (ties & Diplomacy.Vassal) != 0 ? "附庸" :
                        (ties & Diplomacy.Alliance) != 0 ? "結義" : Diplomacy.AttitudeLabel(state.Attitude(f));
                    return (f.Label, label, loyal);
                }).ToArray(),
                "代價：銀兩與行動力；盟友使本派戰力每約 +8%，但與一方交好會讓其宿敵記恨。");
        }

        private void Column(float x, string route, string title, bool done, string rule, (string label, float ratio, bool done)[] bars,
            (string name, string tag, bool good)[] chips, string note)
        {
            var box = MapUi.Docket(wide, route, x, 0, 754, 700, false);
            MapUi.Text(box, route, 28, 14, 300, 50, 34, MapUi.Gold);
            MapUi.Text(box, "「" + title + "」", 230, 14, 300, 50, 30, MapUi.Paper, TextAnchor.MiddleLeft, "Names");
            MapUi.Text(box, done ? "已達成" : "進行中", 560, 18, 166, 44, 24, done ? new Color(.55f, .85f, .62f) : MapUi.Gold, TextAnchor.MiddleRight);
            MapUi.Text(box, rule, 28, 72, 698, 60, 19, MapUi.Paper, TextAnchor.UpperLeft);
            float y = 140;
            foreach (var (label, ratio, ok) in bars)
            {
                MapUi.Text(box, label, 28, y, 698, 32, 22, MapUi.Paper, TextAnchor.MiddleLeft, "Numbers");
                MapUi.Panel(box, "進度槽", 28, y + 36, 698, 16, new Color(.93f, .86f, .73f, .22f)).GetComponent<Image>().raycastTarget = false;
                if (ratio > 0)
                    MapUi.Panel(box, "進度", 28, y + 36, 698 * Mathf.Clamp01(ratio), 16, ok ? new Color(.36f, .66f, .45f) : MapUi.Red)
                        .GetComponent<Image>().raycastTarget = false;
                y += 66;
            }
            y += 6;
            int index = 0;
            foreach (var (name, tag, good) in chips.Take(15))
            {
                float cx = 28 + index % 3 * 234, cy = y + index / 3 * 50;
                var chip = MapUi.Kit(box, name, cx, cy, 224, 42, good ? "Jade" : "Wood", false);
                chip.GetComponent<Image>().raycastTarget = false;
                MapUi.Text(chip, name, 10, 0, 130, 42, 19, MapUi.Paper, TextAnchor.MiddleLeft, "Names");
                MapUi.Text(chip, tag, 130, 0, 86, 42, 18, good ? new Color(.85f, .95f, .80f) : MapUi.Gold, TextAnchor.MiddleRight);
                index++;
            }
            if (chips.Length == 0) MapUi.Text(box, "尚無轄下據點", 28, y, 698, 40, 19, MapUi.Gold);
            MapUi.Text(box, note, 28, 636, 698, 56, 18, MapUi.Gold, TextAnchor.UpperLeft);
        }

        // ---- Events ----------------------------------------------------------------------------

        private void ShowDeclareWarDialog(MapFaction faction)
        {
            if (faction == null) return;
            AudioManager.Play("page");
            string enemyLeader = state.FactionLeaderName(faction);
            string heroName = !string.IsNullOrWhiteSpace(state.Protagonist.name) ? state.Protagonist.name : state.SectLabel + "掌門";
            string seatName = data.NodeLabel(state.FactionSeat(faction));
            Texture2D heroTex = PortraitService.Resolve(state.Protagonist.portrait ?? state.Protagonist.lookId, state.Protagonist.gender);
            Texture2D foeTex = PortraitService.Resolve(state.FactionPortrait(faction));

            void BuildStage(string title, string subtitle, Action<RectTransform> body)
            {
                MapUi.Clear(overlay);
                overlay.gameObject.SetActive(true);
                overlay.SetAsLastSibling();
                var scroll = MapUi.Docket(overlay, title, 330, 130, 940, 640);
                MapUi.Text(scroll, title, 40, 22, 560, 52, 34, MapUi.Red);
                MapUi.Text(scroll, subtitle, 40, 76, 860, 28, 19, MapUi.Ink, TextAnchor.MiddleLeft, "Names");
                var div = MapUi.Rect(scroll, "Divider", 40, 110, 860, 8).gameObject.AddComponent<Image>();
                div.sprite = UiKit.Sprite("Divider");
                div.raycastTarget = false;
                if (div.sprite == null) div.color = MapUi.Gold;

                MapUi.Portrait(scroll, heroTex, 40, 132, 150, 196);
                MapUi.Text(scroll, $"{state.SectLabel}\n{heroName}", 40, 334, 150, 52, 17, MapUi.Ink, TextAnchor.UpperCenter, "Names");

                MapUi.Portrait(scroll, foeTex, 750, 132, 150, 196);
                MapUi.Text(scroll, $"{faction.Label}\n{enemyLeader}", 750, 334, 150, 52, 17, MapUi.Red, TextAnchor.UpperCenter, "Names");

                body(scroll);
            }

            string EnemyReply(bool stern)
            {
                string style = faction.aiPrimary ?? "";
                if (style == "warlord")
                    return $"{enemyLeader}撫掌大笑，腰間兵刃錚然作響：\n「好！正愁找不到由頭踏平{state.SectLabel}！你既送來戰書，便洗淨脖子在山門等著！」";
                if (faction.type == "sect")
                    return stern
                        ? $"{enemyLeader}神色一沉，將戰帖拍在案上：\n「{state.SectLabel}好大的口氣！既然道不同不相為謀，便在{seatName}山門見個真章！」"
                        : $"{enemyLeader}冷哼一聲，拂袖起身：\n「既有戰帖為憑，本座自當掃榻以待，倒要看看貴派有幾分斤兩！」";
                if (faction.type == "merchant")
                    return $"{enemyLeader}眯起雙眼，慢條斯理合上帳簿：\n「江湖買賣講究和氣生財，既然掌門執意掀桌，這筆血帳，{faction.Label}一併奉陪！」";
                if (faction.Outlaw)
                    return $"{enemyLeader}呸了一口，抄起大刀指向來使：\n「少廢話！要打便來，老子在山寨裡等你們送人頭！」";
                return $"{enemyLeader}沉聲接下戰帖，目光如刀：\n「既已撕破臉面，多說無益！{seatName}門下弟子，即刻戒備迎敵！」";
            }

            void ConfirmChallenge(string challengeLine, bool stern)
            {
                int attitude = state.Attitude(faction);
                int actionPoints = state.ActionPoints;
                string msg = state.DeclareWar(faction);
                if (DiplomacyAudience.Enabled && state.ActionPoints < actionPoints)
                {
                    var audience = DiplomacyAudience.Compose(state, faction, "下戰書", false,
                        "「" + challengeLine + "」", EnemyReply(stern), DiplomacyAudience.Hostile, attitude);
                    audiencePlaying = DiplomacyAudience.Show(overlay, audience, ShowResult);
                    if (audiencePlaying) return;
                }
                ShowResult();

                void ShowResult()
                {
                    audiencePlaying = false;
                    BuildStage($"戰帖已下・{faction.Label}", $"{state.SectLabel}　對　{faction.Label}（坐鎮{seatName}）", scroll =>
                    {
                        var box1 = MapUi.Kit(scroll, "我方遞帖", 214, 132, 512, 88, "Xuan", false);
                        MapUi.Text(box1, $"{heroName}：「{challengeLine}」", 16, 10, 480, 68, 18, MapUi.Ink, TextAnchor.UpperLeft, "Narration");

                        var box2 = MapUi.Kit(scroll, "敵首回應", 214, 232, 512, 154, "Xuan", false);
                        MapUi.Text(box2, EnemyReply(stern), 16, 12, 480, 130, 19, MapUi.Red, TextAnchor.UpperLeft, "Narration");

                        var res = MapUi.Kit(scroll, "宣戰結果", 40, 408, 860, 110, "Wood", false);
                        var resTxt = MapUi.Text(res, msg, 18, 12, 824, 86, 18, MapUi.Paper, TextAnchor.MiddleLeft, "Narration");
                        resTxt.resizeTextForBestFit = true;
                        resTxt.resizeTextMinSize = 14;
                        resTxt.resizeTextMaxSize = 18;

                        var done = MapUi.Button(scroll, "收劍備戰", 330, 542, 280, 56, () =>
                        {
                            overlay.gameObject.SetActive(false);
                            ApplyResult(msg);
                        }, MapUi.Red, 22);
                        done.name = "收劍備戰";
                    });
                }
            }

            BuildStage($"下戰書・{faction.Label}", $"此舉耗費行動力 1，將與{faction.Label}決裂交惡並解除所有盟約", scroll =>
            {
                var intro = MapUi.Kit(scroll, "遞帖前夕", 214, 132, 512, 240, "Xuan", false);
                MapUi.Text(intro,
                    $"使者已備好戰帖，正待赴{seatName}面呈{enemyLeader}。\n\n" +
                    $"・雙方態度將降至 −45（敵對），即可於江湖地圖發動攻山戰役。\n" +
                    $"・既有通商、互不侵犯、結義或附庸盟約將一併廢除。\n\n" +
                    $"請掌門選定戰書措辭：",
                    18, 14, 476, 212, 18, MapUi.Ink, TextAnchor.UpperLeft, "Narration");

                var c1 = MapUi.Button(scroll, $"「江湖恩怨今日了結，{seatName}山門見！」", 40, 404, 860, 56,
                    () => ConfirmChallenge($"江湖恩怨今日了結，三日之內，{seatName}山門見真章！", true), MapUi.Red, 20);
                c1.name = "戰書措辭一";

                var c2 = MapUi.Button(scroll, $"「兩派道不同不相為謀，今日特送戰帖，請賜教！」", 40, 472, 860, 56,
                    () => ConfirmChallenge($"兩派道不同不相為謀，今日特送戰帖，還請{enemyLeader}不吝賜教！", false), MapUi.Red, 20);
                c2.name = "戰書措辭二";

                var cancel = MapUi.Button(scroll, "且慢，容我再作計較", 310, 544, 320, 52, () =>
                {
                    overlay.gameObject.SetActive(false);
                }, null, 20);
                cancel.name = "取消宣戰";
            });
        }

        private RectTransform Popup(string title, string subtitle, Texture2D portrait)
        {
            MapUi.Clear(overlay);
            overlay.gameObject.SetActive(true);
            overlay.SetAsLastSibling();
            var scroll = MapUi.Docket(overlay, title, 360, 140, 880, 620);
            MapUi.Text(scroll, title, 40, 24, 560, 56, 36, MapUi.Ink);
            MapUi.Text(scroll, subtitle, 40, 82, 800, 30, 20, MapUi.Red, TextAnchor.MiddleLeft, "Names");
            var divider = MapUi.Rect(scroll, "Divider", 40, 116, 800, 8).gameObject.AddComponent<Image>();
            divider.sprite = UiKit.Sprite("Divider");
            divider.raycastTarget = false;
            if (divider.sprite == null) divider.color = MapUi.Gold;
            MapUi.Portrait(scroll, portrait, 40, 140, 160, 210);
            return scroll;
        }

        /// <summary>Shows the pending 外交急報 with its priced options.</summary>
        internal void ShowEvent()
        {
            var diploEvent = state?.PendingDiploEvent;
            var faction = state?.PendingDiploTarget;
            if (diploEvent == null || faction == null) return;
            if (talk != null) return;
            var scene = DiplomacyDialogue.Data.events.FirstOrDefault(entry => entry.id == diploEvent.id && entry.Covers(diploEvent));
            if (scene != null) { OpenTalk(scene, faction, null, diploEvent); return; }
            AudioManager.Play("page");
            var scroll = Popup("外交急報・" + diploEvent.title,
                $"{faction.Label}　{Diplomacy.GroupName(faction)}　態度 {Diplomacy.AttitudeLabel(state.Attitude(faction))} {state.Attitude(faction):+0;-0;0}",
                PortraitService.Resolve(state.FactionPortrait(faction)));
            MapUi.Text(scroll, Diplomacy.Fill(diploEvent.text, faction), 224, 140, 616, 210, 21, MapUi.Ink, TextAnchor.UpperLeft, "Narration");
            var options = diploEvent.options ?? Array.Empty<DiploOption>();
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                var option = options[i];
                string block = state.DiploOptionBlock(option);
                var costs = new List<string>();
                if (option.ap > 0) costs.Add($"行動力 {option.ap}");
                if (option.silver > 0) costs.Add($"銀兩 {option.silver}");
                string label = $"{option.label}　（{(costs.Count > 0 ? string.Join("・", costs) : "不需花費")}）" + (block != null ? "　" + block : "");
                var button = MapUi.Button(scroll, label, 40, 372 + i * 72, 800, 60, () => Resolve(index), i == 0 ? MapUi.Red : null, 22);
                button.name = "急報選項:" + i;
                button.interactable = block == null;
            }
        }

        internal string Resolve(int index)
        {
            var faction = state.PendingDiploTarget;
            var incident = state.PendingDiploEvent;
            string title = incident?.title ?? "外交急報";
            int attitude = faction == null ? 0 : state.Attitude(faction);
            string text = state.ResolveDiploEvent(index);
            if (DiplomacyAudience.Enabled && faction != null && incident != null && state.PendingDiploEvent == null
                && index >= 0 && index < (incident.options?.Length ?? 0))
            {
                var audience = DiplomacyAudience.Compose(state, faction, title, true, Diplomacy.Fill(incident.text, faction),
                    text.Split('\n')[0], DiplomacyAudience.Replied, attitude);
                audiencePlaying = DiplomacyAudience.Show(overlay, audience, ShowResult);
                if (audiencePlaying) return text;
            }
            ShowResult();

            void ShowResult()
            {
                audiencePlaying = false;
                changed?.Invoke();
                Refresh();
                var scroll = Popup(title + "・結果", faction?.Label ?? "", faction == null ? null : PortraitService.Resolve(state.FactionPortrait(faction)));
                MapUi.Text(scroll, text, 224, 140, 616, 320, 22, MapUi.Ink, TextAnchor.UpperLeft, "Narration");
                var ok = MapUi.Button(scroll, "知道了", 300, 520, 280, 60, () =>
                {
                    overlay.gameObject.SetActive(false);
                    Refresh();
                }, MapUi.Red, 24);
                ok.name = "知道了";
                result = text;
            }
            return text;
        }

    }
}
