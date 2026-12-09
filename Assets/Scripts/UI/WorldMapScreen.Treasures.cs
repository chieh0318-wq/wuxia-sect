using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    /// <summary>
    /// v1124 C16: fixed one-time 寶物秘境 marked on the world map. Gold seals are open explorations, vermilion seals
    /// are guarded by a master or a beast, grey seals are already taken. Clicking one opens its card; entering needs
    /// the party on that stronghold and 1 AP (the bootstrap plays the scene).
    /// </summary>
    public sealed partial class WorldMapScreen
    {
        private readonly List<(TreasureSite site, RectTransform marker, Vector2 point)> treasureMarkers = new();
        internal event Action<TreasureSite> TreasureRequested;

        private bool Claimed(TreasureSite site) => host is GameState game && game.TreasureClaimed(site.id);
        private bool Discovered(TreasureSite site) => host is GameState game && game.TreasureDiscovered(site.id);

        private void BuildTreasures()
        {
            treasureMarkers.Clear();
            foreach (var site in RealmContent.Data.treasures)
            {
                if (!data.Nodes.TryGetValue(site.node ?? "", out var node)) continue;
                var button = MapUi.Button(map, "", 0, 0, 30, 30, () => ShowTreasure(site), Color.clear);
                button.name = "寶物秘境:" + site.id;
                var capturedSite = site;
                Hover(button.gameObject, () => TreasureHoverTip(capturedSite));
                var rect = (RectTransform)button.transform;
                rect.pivot = new Vector2(.5f, .5f);
                treasureMarkers.Add((site, rect, Position(node)));
            }
            RefreshTreasures();
        }

        private MapFaction AiHolder(TreasureSite site) => (host as GameState)?.AiTreasureHolder(site.id);

        private string TreasureHoverTip(TreasureSite site)
        {
            if (AiHolder(site) is MapFaction holder)
                return $"【已被奪得】{site.name}\n{holder.Label}已取走此地秘寶《{site.treasure}》（可攻佔其總壇奪回，或交好後於外交「秘笈交換」）";
            if (!Discovered(site))
                return $"【未探明古蹟】{data.NodeLabel(site.node)}\n須佔領或同盟後先探索（行動力 1），方知秘寶與守衛強度";
            string guard = site.Guarded && site.guardian != null
                ? $"鎮守：{site.guardian.name}【{site.guardian.rank ?? "?"} 級】"
                : $"機關考驗（共 {site.stages?.Length ?? 1} 關・無守衛）";
            return $"【寶物秘境】{site.name}\n{guard}\n秘寶：{site.treasure}";
        }

        /// <summary>Repaints every seal for its current state (taken / undiscovered / guarded / open).</summary>
        private void RefreshTreasures()
        {
            foreach (var (site, marker, _) in treasureMarkers)
            {
                foreach (Transform child in marker) Destroy(child.gameObject);
                bool taken = Claimed(site);
                var aiHolder = AiHolder(site);
                bool discovered = Discovered(site) || aiHolder != null;
                Color seal = taken ? new Color(.42f, .40f, .37f)
                    : aiHolder != null ? new Color(.62f, .42f, .18f)
                    : !discovered ? new Color(.24f, .30f, .36f)
                    : site.Guarded ? MapUi.Red : MapUi.Paper;
                MapUi.Panel(marker, "印框", 0, 0, 30, 30, taken ? MapUi.Ink : new Color(.93f, .76f, .30f)).GetComponent<Image>().raycastTarget = false;
                MapUi.Panel(marker, "印面", 3, 3, 24, 24, seal).GetComponent<Image>().raycastTarget = false;
                if (aiHolder != null)
                {
                    var seized = MapUi.Text(marker, "奪", 0, 0, 30, 30, 17, MapUi.Paper, TextAnchor.MiddleCenter, "Names");
                    seized.raycastTarget = false;
                }
                else if (!taken && !discovered)
                {
                    var q = MapUi.Text(marker, "？", 0, 0, 30, 30, 17, MapUi.Paper, TextAnchor.MiddleCenter, "Names");
                    q.raycastTarget = false;
                }
                else
                {
                    var emblem = MapUi.Rect(marker, "寶物秘境圖示", 4, 4, 22, 22).gameObject.AddComponent<RawImage>();
                    emblem.texture = UiKit.Icon(site.Guarded ? "realm_guardian" : "realm_treasure");
                    emblem.color = taken ? new Color(.58f, .58f, .58f) : Color.white;
                    emblem.raycastTarget = false;
                }
                marker.SetAsLastSibling();
            }
        }

        /// <summary>Keeps seals a constant on-screen size beside their stronghold (called from LayoutLabels).</summary>
        private void LayoutTreasures()
        {
            foreach (var (site, marker, point) in treasureMarkers)
            {
                marker.localScale = Vector3.one / zoom;
                Vector2 local = point + new Vector2(site.dx, site.dy) * IconScale / zoom;
                marker.anchoredPosition = new Vector2(local.x, -local.y);
            }
        }

        private void ShowTreasure(TreasureSite site)
        {
            if (traveling || !data.Nodes.TryGetValue(site.node ?? "", out var node)) return;
            bool taken = Claimed(site);
            var aiHolder = AiHolder(site);
            bool discovered = Discovered(site);
            var game = host as GameState;
            if (!taken && aiHolder != null)
            {
                var seizedPanel = Card(site.name, $"寶物秘境・{node.Label}　已被奪得");
                FocusMarker(node);
                var sBox = MapUi.Panel(seizedPanel, "被奪", 20, 120, 72, 72, new Color(.62f, .42f, .18f));
                sBox.GetComponent<Image>().raycastTarget = false;
                MapUi.Text(sBox, "奪", 0, 0, 72, 72, 38, MapUi.Paper, TextAnchor.MiddleCenter, "Names");
                MapUi.Text(seizedPanel, "秘寶去向", 104, 118, 300, 28, 18, MapUi.Red);
                MapUi.Text(seizedPanel, $"已被 {aiHolder.Label} 奪得", 104, 148, 302, 42, 24, MapUi.Ink, TextAnchor.MiddleLeft, "Names");
                var sMsg = MapUi.Text(seizedPanel,
                    $"{aiHolder.Label}已先行派高手探入此秘境並取走「{site.treasure}」。\n\n・武力征服：攻破{aiHolder.Label}總壇或所屬城池即可將秘笈全數繳獲。\n・友好路線：與該派交好達友善（40）以上或結盟後，可於外交「秘笈交換」中以抄本或厚禮換取。",
                    20, 212, 386, 220, 18, MapUi.Ink, TextAnchor.UpperLeft, "Narration");
                sMsg.horizontalOverflow = HorizontalWrapMode.Wrap;
                cardActions.Add(MapUi.Button(seizedPanel, "前往外交（秘笈交換）", 20, 610, 196, 48, () => OpenDiplomacy(aiHolder), MapUi.Red, 16));
                cardActions.Add(MapUi.Button(seizedPanel, "查看該派總壇", 226, 610, 146, 48, () => FocusFaction(aiHolder), null, 16));
                return;
            }
            if (!taken && !discovered)
            {
                var hiddenPanel = Card("未探明秘境", $"古蹟傳聞・{node.Label}　尚未探索");
                FocusMarker(node);
                var qBox = MapUi.Panel(hiddenPanel, "未探明", 20, 120, 72, 72, new Color(.24f, .30f, .36f));
                qBox.GetComponent<Image>().raycastTarget = false;
                MapUi.Text(qBox, "？", 0, 0, 72, 72, 38, MapUi.Paper, TextAnchor.MiddleCenter, "Names");
                MapUi.Text(hiddenPanel, "傳聞密藏", 104, 118, 300, 28, 18, MapUi.Red);
                MapUi.Text(hiddenPanel, "虛實未明（待探索）", 104, 148, 302, 42, 24, MapUi.Ink, TextAnchor.MiddleLeft, "Names");
                var msg = MapUi.Text(hiddenPanel,
                    "此地傳聞藏有前人遺刻或江湖秘寶，須先控制該地（佔領據點，或與當地門派結盟），再派人探索查明其中虛實與守衛強度，方可入境取寶。",
                    20, 212, 386, 130, 18, MapUi.Ink, TextAnchor.UpperLeft, "Narration");
                msg.horizontalOverflow = HorizontalWrapMode.Wrap;
                string access = game?.TreasureAccessBlock(site);
                string scoutBlock = game?.TreasureScoutBlock(site);
                var statusTxt = MapUi.Text(hiddenPanel, access ?? "已具備探索資格，點擊下方「探索秘境」查明秘寶與守衛。",
                    20, 360, 386, 80, 18, access != null ? MapUi.Red : MapUi.Jade, TextAnchor.UpperLeft);
                statusTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
                var scoutBtn = MapUi.Button(hiddenPanel, "探索秘境\n行動力 1", 20, 610, 136, 48, () =>
                {
                    if (game == null) return;
                    string result = game.ScoutTreasure(site);
                    UpdateAp();
                    RefreshTreasures();
                    status.text = result;
                    ShowTreasure(site);
                }, MapUi.Red, 16);
                scoutBtn.name = "探索秘境";
                scoutBtn.interactable = game != null && scoutBlock == null;
                cardActions.Add(scoutBtn);
                cardActions.Add(MapUi.Button(hiddenPanel, "查看該地", 166, 610, 116, 48, () => ShowNode(node), null, 16));
                return;
            }
            var panel = Card(site.name, $"寶物秘境・{node.Label}　{site.KindLabel}　{(taken ? "已取" : "未取")}");
            FocusMarker(node);
            var icon = UiKit.Icon(site.TypeIcon);
            if (icon != null)
            {
                var image = MapUi.Rect(panel, "寶物", 20, 116, 72, 72).gameObject.AddComponent<RawImage>();
                image.texture = icon;
                image.raycastTarget = false;
            }
            MapUi.Text(panel, site.TypeLabel, 104, 112, 300, 28, 18, MapUi.Red);
            MapUi.Text(panel, site.treasure, 104, 140, 302, 48, 24, MapUi.Ink, TextAnchor.MiddleLeft, "Names");
            var gameRef = game;
            int y = 200;
            if (site.Guarded)
            {
                var keeper = site.guardian;
                var face = keeper.portrait != null && !keeper.portrait.StartsWith("beast_", StringComparison.Ordinal)
                    ? PortraitService.Resolve(keeper.portrait, keeper.gender) : null;
                MapUi.Portrait(panel, face, 20, y, 84, 104);
                if (face == null) MapUi.Text(panel, "獸", 20, y, 84, 104, 40, MapUi.Paper, TextAnchor.MiddleCenter, "Names");
                MapUi.Text(panel, "鎮守", 116, y, 290, 24, 18, MapUi.Red);
                MapUi.Text(panel, $"【{keeper.rank ?? "?"} 級】{keeper.name}", 116, y + 24, 290, 32, 24, MapUi.Ink, TextAnchor.MiddleLeft, "Names");
                string powerLine = gameRef != null
                    ? gameRef.SandboxOpposition(RealmContent.Battle(keeper))
                    : $"守關強度：{keeper.rank ?? "?"} 級（{Mathf.Max(1, keeper.count)} 人）";
                var pTxt = MapUi.Text(panel, powerLine, 116, y + 58, 290, 48, 16, new Color(.62f, .24f, .10f), TextAnchor.UpperLeft);
                pTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
                y += 114;
            }
            else
            {
                MapUi.Text(panel, $"無人鎮守・機關考驗（共 {site.stages?.Length ?? 1} 關屬性檢定）", 20, y, 386, 30, 18, MapUi.Jade);
                y += 36;
            }
            var intro = MapUi.Text(panel, site.intro, 20, y, 386, 124, 18, MapUi.Ink, TextAnchor.UpperLeft, "Narration");
            intro.verticalOverflow = VerticalWrapMode.Truncate;
            y += 130;
            MapUi.Text(panel, "取得", 20, y, 60, 26, 18, MapUi.Red);
            MapUi.Text(panel, EffectText.Describe(site.rewards, gameRef), 80, y, 326, 56, 17, MapUi.Jade, TextAnchor.UpperLeft);
            y += 62;

            string block = gameRef?.TreasureBlock(site);
            if (gameRef != null && gameRef.Story.fieldDispatches.Any(mission => mission.site == site.id))
                block = "已有隊伍外派至此，可在人事查看進度。";
            string message = block ?? "選擇最多三人出發，腳程依隊伍輕功而定。";
            MapUi.Text(panel, message, 20, y, 386, 40, 18, block == null ? MapUi.Jade : MapUi.Ink, TextAnchor.UpperLeft);

            var enter = MapUi.Button(panel, "入境探寶\n行動力 1", 20, 610, 124, 48, () => TreasureRequested?.Invoke(site), MapUi.Red, 16);
            enter.name = "入境探寶";
            enter.interactable = gameRef != null && block == null && TreasureRequested != null;
            cardActions.Add(enter);
            var stronghold = MapUi.Button(panel, "查看據點", 151, 610, 124, 48, () => ShowNode(node), null, 18);
            cardActions.Add(stronghold);
        }

        /// <summary>Capture hook: opens a treasure card by id (or the first one).</summary>
        internal void CaptureTreasure(string id = null)
        {
            var site = RealmContent.Treasure(id) ?? RealmContent.Data.treasures.FirstOrDefault();
            if (site != null)
            {
                if (data.Nodes.TryGetValue(site.node, out var node)) CenterOn(node.id);
                ShowTreasure(site);
            }
        }
    }
}
