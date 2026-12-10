using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class WorldMapScreen : MonoBehaviour
    {
        private const float ViewWidth = 1552, ViewHeight = 720;
        // The San10-style terrain painting is 16:9.
        private const float MapWidth = 1280, MapHeight = 720;
        // Fill the viewport width at the widest zoom so no empty bars show beside the terrain.
        private const float MinZoom = ViewWidth/MapWidth, MaxZoom = 3.25f;
        private WorldMapData data;
        private IWorldMapHost host;
        private Canvas canvas;
        private RectTransform frame, viewport, map, card, party, routeLayer, iconLayer, plateLayer, territoryLayer, territoryFlagsLayer;
        private Text ap, status, victoryStrip, diplomacyLabel, territoryToggleLabel;
        private IntelPanel intel;
        private DiplomacyPanel diplomacy;
        private MapFaction cardFaction;
        private readonly List<(MapNode node, RectTransform plate, Text label, Vector2 point)> labels = new();
        private readonly Dictionary<string, Image> plateAccents = new();
        private readonly Dictionary<string, (Image paper, Text label, bool isCapital)> plateVisuals = new();
        private readonly Dictionary<string, Text> factionAlerts = new();
        private readonly List<RectTransform> regionNames = new();
        private RectTransform openedCard;
        private readonly List<(RectTransform marker, float size)> nodeMarkers = new();
        private readonly List<(RectTransform flag, Vector2 point, int seatOrder, string nodeId)> flags = new();
        private readonly List<(RectTransform badge, Vector2 point, int order)> minorBadges = new();
        private static Sprite softCircleSprite;
        private Texture2D voronoiTex;
        private bool showTerritoryColors = true;
        private readonly List<Button> cardActions = new();
        private Vector2 pan, lastMouse, targetPan;
        private float zoom = MinZoom, targetZoom = MinZoom;
        private bool traveling;
        private string selected;
        internal event Action<BattleRequest, Action<bool>> BattleRequested;
        internal event Action<MapNode, MapFaction, Action<string>> CampaignRequested;
        private bool changingScreen, dragFromMap;
        private RectTransform focusMarker;
        private Vector2 focusedPoint;
        private HashSet<string> seats;
        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;
        internal Canvas CaptureCanvas => canvas;
        public event Action Closed;
        internal bool CloseIntel()
        {
            if (diplomacy != null && diplomacy.IsOpen)
            {
                diplomacy.Close();
                return true;
            }
            if (intel == null || !intel.IsOpen) return false;
            intel.Close();
            return true;
        }

        public void Open(IWorldMapHost host)
        {
            this.host = host ?? throw new ArgumentNullException(nameof(host));
            data ??= WorldMapData.Load();
            seats ??= new HashSet<string>(data.Factions.Select(f => f.seat));
            if (canvas == null) Build();
            RefreshSeason();
            RefreshTerritoryVisuals();
            canvas.gameObject.SetActive(true);
            intel.Close();
            diplomacy.Close();
            if (!data.Nodes.ContainsKey(host.PartyNode ?? ""))
                host.PartyNode = data.Nodes.ContainsKey(host.StartNode ?? "") ? host.StartNode : data.DefaultNode;
            SyncParty();
            UpdateAp();
            RefreshTreasures(); // v1124 C16
            if (HomeNode != null && !traveling) CenterOnHome(); // v1125 #6: open on our own mountain gate
            else CenterOn(host.PartyNode);
            // v1126 #15: one short line.
            if (!traveling) status.text = $"隊伍駐於{data.NodeLabel(host.PartyNode)}。點選據點或旗幟查看詳情。";
            if (!traveling && host is GameState game && game.PendingDiploEvent != null)
                status.text = $"外交急報待決：{game.PendingDiploEvent.title}（{game.PendingDiploTarget?.Label}）。點右上「外交」處理。";
            ApplyView();
            AudioManager.Music("jianghu_map");
        }

        public void Close()
        {
            if (!IsOpen || diplomacy.TalkCommitted) return;
            if (traveling) FinishTravel(selected);
            StopAllCoroutines();
            ClearCard();
            canvas.gameObject.SetActive(false);
            AudioManager.Music("courtyard");
            Closed?.Invoke();
        }

        private void OnDestroy()
        {
            StopAllCoroutines();
            if (voronoiTex != null) Destroy(voronoiTex);
            if (canvas != null) Destroy(canvas.gameObject);
        }

        private void Build()
        {
            var obj = new GameObject("World map canvas",typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            obj.transform.SetParent(transform,false);
            canvas = obj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            var scaler = obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600,900);
            scaler.matchWidthOrHeight = .5f;
            var backdrop = MapUi.Panel(canvas.transform,"Map backdrop",0,0,0,0,new Color(.05f,.09f,.10f));
            backdrop.anchorMin = Vector2.zero;
            backdrop.anchorMax = Vector2.one;
            backdrop.offsetMin = backdrop.offsetMax = Vector2.zero;
            frame = MapUi.Docket(canvas.transform,"Map frame",0,0,1600,900,false);
            frame.anchorMin = frame.anchorMax = frame.pivot = new Vector2(.5f,.5f);
            frame.anchoredPosition = Vector2.zero;
            var top = MapUi.Kit(frame,"Map top bar",12,8,1576,64,"Wood");
            MapUi.Text(top,"江湖地圖",26,4,170,56,34,MapUi.Paper);
            // Both victory routes side by side, always visible on the map.
            victoryStrip = MapUi.Text(top,"",200,6,340,52,17,MapUi.Gold,TextAnchor.MiddleLeft,"Numbers"); // V1169B: two fixed lines, no stray wrap
            ap = MapUi.Text(top,"",540,8,250,48,21,MapUi.Paper,TextAnchor.MiddleRight,"Numbers");
            var terrBtn = MapUi.Button(top,"勢力版圖：開",800,10,146,44,ToggleTerritoryOverlay,MapUi.Red,17);
            territoryToggleLabel = terrBtn.GetComponentInChildren<Text>();
            var diplomacyButton = MapUi.Button(top,"外交",956,10,104,44,() => OpenDiplomacy(null),MapUi.Red);
            diplomacyButton.name = "地圖外交";
            diplomacyLabel = diplomacyButton.GetComponentInChildren<Text>();
            MapUi.Button(top,"情報",1070,10,116,44,OpenIntel,MapUi.Red);
            MapUi.Button(top,"全圖",1196,10,96,44,() => { targetZoom = MinZoom; targetPan = Vector2.zero; });
            MapUi.Button(top,"返回宗門　M",1302,10,256,44,Close,MapUi.Red);
            MapUi.Kit(frame,"Map border",14,71,ViewWidth+20,ViewHeight+12,"Wood",false);
            viewport = MapUi.Panel(frame,"Map viewport",24,77,ViewWidth,ViewHeight,new Color(.34f,.39f,.36f));
            viewport.gameObject.AddComponent<RectMask2D>();
            map = MapUi.Rect(viewport,"Projected map",0,0,MapWidth,MapHeight);
            map.pivot = new Vector2(.5f,.5f);
            worldMapImage = map.gameObject.AddComponent<RawImage>();
            worldMapImage.texture = Resources.Load<Texture2D>("WorldMap/world_map_san10") ?? M2RuntimeAssets.Load()?.map;
            worldMapImage.raycastTarget = false;
            var regions = MapUi.Rect(map,"Region names",0,0,MapWidth,MapHeight);
            var roads = MapUi.Rect(map,"Post roads",0,0,MapWidth,MapHeight);
            routeLayer = MapUi.Rect(map,"Travel route",0,0,MapWidth,MapHeight);
            foreach (var region in data.Nodes.Values.GroupBy(node => node.region).Where(group => group.Count() >= 3))
            {
                var points = region.Select(Position).ToArray();
                Vector2 center = new(points.Average(point => point.x), points.Average(point => point.y));
                var name = MapUi.Text(regions, region.Key, center.x - 90, center.y - 48, 180, 30, 20,
                    new Color(1, .95f, .82f, .62f), TextAnchor.MiddleCenter, "Names");
                regionNames.Add(name.rectTransform);
                var outline = name.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(.10f, .08f, .05f, .55f);
                outline.effectDistance = new Vector2(1, -1);
            }
            territoryLayer = MapUi.Rect(map, "Territory overlay", 0, 0, MapWidth, MapHeight);
            // Subtle post roads: a soft earth-brown bed with a pale dashed track on top.
            foreach (var road in data.Roads)
            {
                var a = Position(data.Nodes[road.a]);
                var b = Position(data.Nodes[road.b]);
                Line(roads, a, b, new Color(.24f, .17f, .10f, .42f), 3f, false);
                Line(roads, a, b, new Color(.99f, .90f, .70f, .72f), 1.2f, true);
            }
            iconLayer = MapUi.Rect(map,"Stronghold icons",0,0,MapWidth,MapHeight);
            plateLayer = MapUi.Rect(map,"Nameplates",0,0,MapWidth,MapHeight);
            territoryFlagsLayer = MapUi.Rect(map, "Territory flags", 0, 0, MapWidth, MapHeight);
            foreach (var node in data.Nodes.Values.OrderBy(node => Position(node).y)) AddNode(node);
            AddResourceMarkers();
            BuildTreasures(); // v1124 C16 寶物秘境 seals
            BuildHome(); // v1125 #6 本門 banner, ring and 回到本門
            focusMarker = MapUi.Rect(map,"Selected seat",0,0,36,36);
            var focusText = MapUi.Text(focusMarker,"◯",0,0,36,36,32,MapUi.Red,TextAnchor.MiddleCenter);
            focusText.fontStyle = FontStyle.Bold;
            focusMarker.gameObject.SetActive(false);
            party = MapUi.Panel(map,"Party",0,0,28,28,MapUi.Red);
            party.GetComponent<Image>().raycastTarget = false;
            party.pivot = Vector2.one*.5f;
            MapUi.Text(party,"行",0,0,28,28,18,MapUi.Paper,TextAnchor.MiddleCenter);
            card = MapUi.Rect(frame,"Map card",1113,96,426,680);
            var footer = MapUi.Kit(frame,"Map status bar",12,808,1576,82,"Wood",false);
            // v1126 #15: one short line; the controls show on hover; the legend is a box in the map corner.
            status = MapUi.Text(footer,"",22,6,1360,70,22,MapUi.Paper,TextAnchor.MiddleLeft,"Narration");
            BuildFooterHelp(footer);
            BuildLegend();
            if (data.Nodes.Count == 0) status.text = "地圖資料尚未載入。";
            intel = new IntelPanel(frame,data,FocusFaction);
            diplomacy = new DiplomacyPanel(frame,data,UpdateAp,FocusFaction);
            diplomacy.Closed += () =>
            {
                UpdateAp();
                if (openedCard != null && cardFaction != null) ShowFaction(cardFaction);
            };
            ApplyView();
        }

        private Vector2 Position(MapNode node)
        {
            Vector2 uv = data.Bounds.Uv(node);
            return new Vector2(uv.x*MapWidth,(1-uv.y)*MapHeight);
        }

        private static readonly Dictionary<string, Texture2D> Icons = new();

        private Texture2D Icon(string type)
        {
            string id = type switch
            {
                "capital" or "city" => "map_city_major",
                "sect" or "mountain" => "map_sect_peak",
                "pass" => "map_pass_gate",
                _ => "map_city_minor"
            };
            if (host is GameState game)
            {
                string seasonal = id + "_" + SeasonArt.Suffix(game.Season);
                if (!Icons.TryGetValue(seasonal, out var variant))
                    Icons[seasonal] = variant = Resources.Load<Texture2D>("WorldMap/" + seasonal);
                if (variant != null) return variant;
            }
            if (!Icons.TryGetValue(id, out var texture) || texture == null)
                Icons[id] = texture = Resources.Load<Texture2D>("WorldMap/" + id);
            return texture;
        }

        /// <summary>On-screen icon width per node type (before the gentle zoom growth).</summary>
        private static float IconWidth(string type) => type switch
        {
            "capital" => 78, "city" => 62, "sect" => 50, "mountain" => 44, "pass" => 48, _ => 38
        };

        /// <summary>
        /// v1129 #12/#13: Differentiate grand Tang cities > major sects > small gangs > bandit stockades,
        /// and visibly scale up player-owned strongholds as the sect expands.
        /// </summary>
        private Texture2D IconFor(MapNode node)
        {
            if (node == null) return Icon("town");
            if (host is GameState gs && gs.OwnedStrongholds().Contains(node.id))
                return Icon(node.type is "capital" or "city" ? "city" : "sect");
            var fac = data?.Factions?.FirstOrDefault(f => f.seat == node.id);
            if (fac != null)
            {
                if (Diplomacy.Group(fac) == "bandit") return Icon("town");
                if (fac.reputation < 75 && fac.disciples < 120 && node.type is not ("capital" or "city")) return Icon("town");
            }
            return Icon(node.type);
        }

        private float IconWidthFor(MapNode node)
        {
            if (node == null) return 38;
            if (host is GameState gs && gs.OwnedStrongholds().Contains(node.id))
                return 46f + gs.SectScale * 8f;
            var fac = data?.Factions?.FirstOrDefault(f => f.seat == node.id);
            if (fac != null)
            {
                if (Diplomacy.Group(fac) == "bandit") return 30f;
                if (fac.reputation < 75 && fac.disciples < 120 && node.type is not ("capital" or "city")) return 36f;
            }
            return IconWidth(node.type);
        }

        private static string TypeName(string type) => type switch
        {
            "capital" => "京畿重鎮", "city" => "州城", "town" => "縣鎮", "outpost" => "邊鎮驛站",
            "sect" => "門派山門", "mountain" => "名山", "pass" => "關隘", _ => "據點"
        };

        private static string OutlawGuard(MapNode node) => node.type is "capital" or "city" or "pass" ? "丙" : "丁";

        internal static BattleRequest OutlawEncounter(MapNode node, MapFaction faction)
        {
            bool fortified = OutlawGuard(node) == "丙";
            var request = BattleRequest.MapAssault(faction.Label, faction.leader, faction.PortraitId,
                fortified ? .9f : .7f);
            request.gateFaction = faction;
            request.ground = fortified ? BattleGround.Fortification
                : node.type == "sect" ? BattleGround.MountainGate : BattleGround.Road;
            return request;
        }

        private static string Defence(string type) => type switch
        {
            "capital" => "甲上", "pass" => "甲", "city" => "乙", "sect" => "乙", "outpost" => "丙", _ => "丁"
        };

        /// <summary>A small faction banner: ink pole, cloth in the faction's own pigment colour and first glyph.</summary>
        private RectTransform Banner(MapFaction faction, bool isCapital = true)
        {
            float clothSize = isCapital ? 25f : 19f;
            float w = clothSize + 6f, h = clothSize + 10f;
            var button = MapUi.Button(territoryFlagsLayer, "", 0, 0, w, h, () => FocusFaction(faction), Color.clear);
            var rect = (RectTransform)button.transform;
            rect.pivot = new Vector2(.5f, 1);
            MapUi.Panel(rect, "Pole", 2, 0, isCapital ? 2.5f : 2f, h, MapUi.Ink).GetComponent<Image>().raycastTarget = false;
            DrawFlag(rect, KindOf(faction), faction.Label.Substring(0, 1), 4.5f, 1, clothSize, Beige(faction), faction.Tint, isCapital);
            Hover(button.gameObject, () => FlagTip(faction));
            return rect;
        }

        private RectTransform MinorBadge(MapFaction faction)
        {
            var button = MapUi.Button(territoryFlagsLayer, "", 0, 0, 20, 20, () => FocusFaction(faction), Color.clear);
            var rect = (RectTransform)button.transform;
            rect.pivot = new Vector2(.5f, 1);
            DrawMinorSeal(rect, faction.Label.Substring(0, 1), 1, 1, 18, faction.Tint);
            Hover(button.gameObject, () => FlagTip(faction));
            return rect;
        }

        private static Sprite SoftCircleSprite()
        {
            if (softCircleSprite != null) return softCircleSprite;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                float a = d >= 1f ? 0f : Mathf.Pow(1f - d, 1.35f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
            tex.Apply();
            softCircleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return softCircleSprite;
        }

        private void ToggleTerritoryOverlay()
        {
            showTerritoryColors = !showTerritoryColors;
            if (territoryToggleLabel != null)
                territoryToggleLabel.text = showTerritoryColors ? "勢力版圖：開" : "勢力版圖：關";
            RefreshTerritoryVisuals();
        }

        private static Color VividFactionColor(Color raw)
        {
            Color.RGBToHSV(raw, out float h, out float s, out float v);
            if (s < 0.55f) s = Mathf.Clamp(Mathf.Max(s * 1.35f, 0.58f), 0.58f, 0.96f);
            if (v < 0.45f) v = Mathf.Clamp(Mathf.Max(v * 1.25f, 0.46f), 0.46f, 0.94f);
            return Color.HSVToRGB(h, s, v);
        }

        internal void RefreshTerritoryVisuals()
        {
            if (territoryLayer == null || territoryFlagsLayer == null || data == null) return;
            MapUi.Clear(territoryLayer);
            MapUi.Clear(territoryFlagsLayer);
            flags.Clear();
            minorBadges.Clear();

            var ownerMap = new Dictionary<string, (string key, Color tint, MapFaction faction, bool isPlayer)>();
            var playerTint = new Color(0.92f, 0.22f, 0.16f);
            foreach (var node in data.Nodes.Values)
            {
                if (host != null && host.HoldsNode(node.id))
                {
                    ownerMap[node.id] = ("__player__", playerTint, null, true);
                    continue;
                }
                var fac = (host is GameState gs ? gs.FactionControllers(node) : data.Controllers(node)).FirstOrDefault();
                if (fac != null && !fac.IsMinorPower)
                    ownerMap[node.id] = (fac.id, VividFactionColor(fac.Tint), fac, false);
            }

            if (showTerritoryColors)
            {
                // Procedural Voronoi political territory overlay with crisp borders.
                const int W = 320, H = 180;
                const float MaxRadiusSq = 82f * 82f;
                if (voronoiTex == null)
                    voronoiTex = new Texture2D(W, H, TextureFormat.RGBA32, false)
                    {
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp
                    };

                var ownedList = new List<(Vector2 pos, string key, Color tint, bool isPlayer)>(ownerMap.Count);
                foreach (var kv in ownerMap)
                    if (data.Nodes.TryGetValue(kv.Key, out var n))
                        ownedList.Add((Position(n), kv.Value.key, kv.Value.tint, kv.Value.isPlayer));

                var grid = new int[W * H];
                var distSqGrid = new float[W * H];
                for (int i = 0; i < grid.Length; i++) grid[i] = -1;

                if (ownedList.Count > 0)
                {
                    for (int y = 0; y < H; y++)
                    {
                        float py = (1f - (y + 0.5f) / H) * MapHeight;
                        for (int x = 0; x < W; x++)
                        {
                            float px = (x + 0.5f) / W * MapWidth;
                            int best = -1;
                            float bestD2 = MaxRadiusSq;
                            for (int k = 0; k < ownedList.Count; k++)
                            {
                                Vector2 np = ownedList[k].pos;
                                float dx = px - np.x, dy = py - np.y;
                                float d2 = dx * dx + dy * dy;
                                if (d2 < bestD2) { bestD2 = d2; best = k; }
                            }
                            int idx = y * W + x;
                            grid[idx] = best;
                            distSqGrid[idx] = bestD2;
                        }
                    }
                }

                var pixels = new Color32[W * H];
                for (int y = 0; y < H; y++)
                {
                    for (int x = 0; x < W; x++)
                    {
                        int idx = y * W + x;
                        int owner = grid[idx];
                        if (owner < 0)
                        {
                            pixels[idx] = new Color32(0, 0, 0, 0);
                            continue;
                        }
                        var o = ownedList[owner];
                        bool interBorder = false, outerBorder = false;
                        for (int dy = -1; dy <= 1 && !interBorder; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || nx >= W || ny < 0 || ny >= H) { outerBorder = true; continue; }
                            int nOwner = grid[ny * W + nx];
                            if (nOwner < 0) outerBorder = true;
                            else if (ownedList[nOwner].key != o.key) { interBorder = true; break; }
                        }

                        Color c;
                        if (interBorder)
                        {
                            c = Color.Lerp(o.tint, Color.white, 0.25f);
                            c.a = 0.88f;
                        }
                        else if (outerBorder)
                        {
                            c = o.tint;
                            c.a = 0.78f;
                        }
                        else
                        {
                            float falloff = Mathf.Lerp(1f, 0.76f, Mathf.Sqrt(distSqGrid[idx]) / 82f);
                            c = o.tint;
                            c.a = (o.isPlayer ? 0.44f : 0.38f) * falloff;
                        }
                        pixels[idx] = c;
                    }
                }
                voronoiTex.SetPixels32(pixels);
                voronoiTex.Apply();

                var overlayRect = MapUi.Rect(territoryLayer, "VoronoiTerritory", 0, 0, MapWidth, MapHeight);
                var raw = overlayRect.gameObject.AddComponent<RawImage>();
                raw.texture = voronoiTex;
                raw.raycastTarget = false;

                // Same-faction territory road corridors underneath post roads.
                foreach (var road in data.Roads)
                {
                    if (ownerMap.TryGetValue(road.a, out var oa) && ownerMap.TryGetValue(road.b, out var ob) && oa.key == ob.key)
                        Line(territoryLayer, Position(data.Nodes[road.a]), Position(data.Nodes[road.b]),
                            new Color(oa.tint.r, oa.tint.g, oa.tint.b, 0.72f), 5f, false);
                }
            }

            // Update city nameplates & spawn banners for all owned strongholds.
            foreach (var node in data.Nodes.Values)
            {
                bool owned = ownerMap.TryGetValue(node.id, out var own);
                bool paintPlate = showTerritoryColors && owned;
                if (plateAccents.TryGetValue(node.id, out var accent))
                {
                    bool isCap = own.isPlayer || (own.faction != null && node.id == own.faction.seat);
                    accent.color = paintPlate ? (isCap ? MapUi.Gold : Color.Lerp(own.tint, Color.white, 0.35f)) : Color.clear;
                }
                if (plateVisuals.TryGetValue(node.id, out var pv))
                {
                    if (paintPlate)
                    {
                        Color bg = Color.Lerp(own.tint, new Color(0.10f, 0.08f, 0.06f), 0.18f);
                        float lum = bg.r * 0.299f + bg.g * 0.587f + bg.b * 0.114f;
                        pv.paper.color = bg;
                        pv.label.color = lum > 0.65f ? MapUi.Ink : MapUi.Paper;
                    }
                    else
                    {
                        pv.paper.color = pv.isCapital ? new Color(.62f, .22f, .15f) : new Color(.95f, .89f, .76f);
                        pv.label.color = pv.isCapital ? MapUi.Paper : MapUi.Ink;
                    }
                }
                if (!owned) continue;

                Vector2 p = Position(node);
                if (!own.isPlayer && own.faction != null)
                {
                    bool isCap = node.id == own.faction.seat;
                    flags.Add((Banner(own.faction, isCap), p, 0, node.id));
                }
            }

            // Minor powers (朝廷 / 方鎮 / 外族 諸勢力): compact non-territorial seals.
            foreach (var group in data.Factions.Where(f => f.IsMinorPower).GroupBy(f => f.seat))
            {
                if (!data.Nodes.TryGetValue(group.Key ?? "", out var node)) continue;
                Vector2 p = Position(node);
                int idx = 0;
                foreach (var mp in group)
                    minorBadges.Add((MinorBadge(mp), p, idx++));
            }

            LayoutLabels();
        }

        private static void Line(Transform root,Vector2 a,Vector2 b,Color color,float width,bool dashed)
        {
            float distance = Vector2.Distance(a,b);
            if (distance < .1f) return;
            Vector2 direction = (b-a)/distance;
            float step = dashed ? 9 : distance;
            for (float offset=0; offset<distance; offset+=step)
            {
                var p = a + direction*offset;
                var segment = MapUi.Panel(root,"Road",p.x,p.y,Mathf.Min(dashed ? 5 : distance,distance-offset),width,color);
                segment.localRotation = Quaternion.Euler(0,0,-Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg);
                segment.GetComponent<Image>().raycastTarget = false;
            }
        }

        internal void FocusNode(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || data == null || !data.Nodes.TryGetValue(nodeId, out var node)) return;
            CenterOn(nodeId);
            targetZoom = Mathf.Max(targetZoom, 1.85f);
            ShowNode(node);
        }

        private void AddResourceMarkers()
        {
            var resList = GameState.RegionalResources;
            if (resList == null || resList.Length == 0) return;
            var perNodeCount = new Dictionary<string, int>();
            foreach (var res in resList)
            {
                if (res == null || string.IsNullOrEmpty(res.parentNode) || !data.Nodes.TryGetValue(res.parentNode, out var node))
                    continue;
                int idx = perNodeCount.TryGetValue(res.parentNode, out int c) ? c : 0;
                perNodeCount[res.parentNode] = idx + 1;
                Vector2 p = Position(node) + new Vector2(36 + idx * 24, -28);
                string glyph = res.kind switch
                {
                    "mine" => "礦",
                    "logging" or "lumber" => "木",
                    "spring" => "泉",
                    "herb" or "herbs" => "藥",
                    "tea" => "茶",
                    "salt" => "鹽",
                    "horse" => "馬",
                    "silk" => "絲",
                    "water" => "漕",
                    "kiln" => "瓷",
                    "market" => "市",
                    _ => "田"
                };
                bool mine = host is GameState gs && gs.PlayerOwnsResource(res.id);
                Color bgCol = mine ? new Color(0.14f, 0.45f, 0.30f, 0.96f) : new Color(0.55f, 0.36f, 0.12f, 0.96f);
                var btn = MapUi.Button(iconLayer, glyph, p.x - 13, p.y - 13, 26, 26, () => ShowNode(node), bgCol, 15);
                var outline = btn.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(0.95f, 0.80f, 0.35f, 0.90f);
                outline.effectDistance = new Vector2(1.5f, -1.5f);
                var rect = (RectTransform)btn.transform;
                rect.pivot = new Vector2(.5f, .5f);
                nodeMarkers.Add((rect, 26));
                var capturedRes = res;
                Hover(btn.gameObject, () =>
                {
                    // v1129 S2ECON: show the current holder (AI conquest / 無主 claims), not just the authored parent.
                    string owner = host is GameState g ? g.ResourceHolderLabel(capturedRes)
                        : GameState.FindFaction(capturedRes.parentFaction)?.Label ?? "無主";
                    return $"【資源點】{capturedRes.name}（{owner}）\n{capturedRes.desc}";
                });
            }
        }

        private readonly List<(MapNode node, RawImage image)> seasonalMarkers = new();
        private RawImage worldMapImage;

        internal void RefreshSeason()
        {
            if (worldMapImage != null)
                worldMapImage.color = worldMapImage.texture == null ? MapUi.Paper : (host as GameState)?.Season switch
                {
                    SectSeason.Spring => Courtyard.Tint("#F4F2DF"),
                    SectSeason.Summer => Courtyard.Tint("#DAF0E7"),
                    SectSeason.Autumn => Courtyard.Tint("#FFE2B9"),
                    SectSeason.Winter => Courtyard.Tint("#DDE4FD"),
                    _ => Color.white
                };
            foreach (var (node, image) in seasonalMarkers)
                image.texture = IconFor(node);
        }

        private void AddNode(MapNode node)
        {
            Vector2 p = Position(node);
            var texture = IconFor(node);
            float width = IconWidthFor(node);
            float height = texture == null ? width * .6f : width * texture.height / texture.width;
            // The icon's foot (bottom-centre) stands on the node's map coordinate.
            var button = MapUi.Button(iconLayer, "", p.x, p.y, width, height, () => ShowNode(node), Color.clear);
            var marker = (RectTransform)button.transform;
            marker.pivot = new Vector2(.5f, .18f);
            nodeMarkers.Add((marker, width));
            var shade = MapUi.Rect(marker, "Ground shadow", width * .14f, height * .70f, width * .72f, height * .22f)
                .gameObject.AddComponent<Image>();
            shade.sprite = null;
            shade.color = new Color(0, 0, 0, .28f);
            shade.raycastTarget = false;
            var art = MapUi.Rect(marker, "據點圖示", 0, 0, width, height).gameObject.AddComponent<RawImage>();
            art.texture = texture;
            seasonalMarkers.Add((node, art));
            art.color = texture == null ? MapUi.Ink : Color.white;
            art.raycastTarget = true;
            var alert = MapUi.Text(marker, "戰", width - 12, -14, 28, 28, 21, Color.white,
                TextAnchor.MiddleCenter, "Names");
            alert.raycastTarget = false;
            var alertBacking = alert.gameObject.AddComponent<Outline>();
            alertBacking.effectColor = MapUi.Red;
            alertBacking.effectDistance = new Vector2(2, 2);
            alert.gameObject.SetActive(false);
            factionAlerts[node.id] = alert;

            bool major = node.type is "capital" or "city" or "sect";
            var plate = MapUi.Panel(plateLayer, "Nameplate", 0, 0, 80, 30, MapUi.Ink);
            plate.pivot = new Vector2(0, 1);
            var paper = MapUi.Panel(plate, "Plate paper", 1.5f, 1.5f, 77, 21,
                node.type == "capital" ? new Color(.62f, .22f, .15f) : new Color(.95f, .89f, .76f));
            paper.anchorMin = Vector2.zero;
            paper.anchorMax = Vector2.one;
            paper.offsetMin = new Vector2(1.5f, 1.5f);
            paper.offsetMax = new Vector2(-1.5f, -1.5f);
            paper.GetComponent<Image>().raycastTarget = false;
            var accent = MapUi.Panel(plate, "Territory accent", 1.5f, 1.5f, 5f, 27f, Color.clear).GetComponent<Image>();
            accent.raycastTarget = false;
            plateAccents[node.id] = accent;
            var label = MapUi.Text(plate, node.Label, 0, 0, 80, 30, major ? 20 : 18,
                node.type == "capital" ? MapUi.Paper : MapUi.Ink, TextAnchor.MiddleCenter, "Names");
            plateVisuals[node.id] = (paper.GetComponent<Image>(), label, node.type == "capital");
            label.resizeTextForBestFit = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            var labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
            if (major) label.fontStyle = FontStyle.Bold;
            Hover(button.gameObject, () => NodeTip(node)); // v1126 #13: stronghold kind / holder on hover
            Hover(plate.gameObject, () => NodeTip(node));
            var plateButton = plate.gameObject.AddComponent<Button>();
            plateButton.transition = Selectable.Transition.None;
            plateButton.onClick.AddListener(() => { UiSfx.Play("click"); ShowNode(node); });
            labels.Add((node, plate, label, p));
        }

        private void Update()
        {
            if (IsOpen) PulseHome(); // v1125 #6
            if (!IsOpen || intel.IsOpen || diplomacy.IsOpen) return;
            Vector2 mouse = Input.mousePosition;
            // The node/faction card floats over the viewport: wheel and drags that start on it must not move the map.
            bool overMap = RectTransformUtility.RectangleContainsScreenPoint(viewport,mouse,canvas.worldCamera) && !OverCard(mouse);
            float wheel = Input.mouseScrollDelta.y;
            if (overMap && Mathf.Abs(wheel) > .01f)
            {
                // Zoom towards the cursor; the view eases to the new target below.
                RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport,mouse,canvas.worldCamera,out Vector2 point);
                Vector2 relative = point - new Vector2(ViewWidth/2,-ViewHeight/2);
                float next = Mathf.Clamp(targetZoom*Mathf.Pow(1.18f,wheel),MinZoom,MaxZoom);
                targetPan = relative + (targetPan-relative)*(next/targetZoom);
                targetZoom = next;
            }
            bool pressed = Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2) || Input.GetMouseButtonDown(0);
            if (pressed) dragFromMap = overMap;
            bool held = Input.GetMouseButton(1) || Input.GetMouseButton(2) || Input.GetMouseButton(0);
            if (!pressed && dragFromMap && held && mouse != lastMouse)
            {
                Vector2 delta = (mouse-lastMouse)/canvas.scaleFactor;
                pan += delta;
                targetPan += delta;
                changingScreen = true;
            }
            if (!held) dragFromMap = false;
            lastMouse = mouse;
            Vector2 move = new((Input.GetKey(KeyCode.A)?1:0)-(Input.GetKey(KeyCode.D)?1:0),
                (Input.GetKey(KeyCode.S)?1:0)-(Input.GetKey(KeyCode.W)?1:0));
            if (move != Vector2.zero)
                targetPan += move.normalized * Time.unscaledDeltaTime * 620;
            float ease = 1 - Mathf.Exp(-Time.unscaledDeltaTime * 11);
            if (Mathf.Abs(targetZoom - zoom) > .0005f || (targetPan - pan).sqrMagnitude > .01f)
            {
                zoom = Mathf.Lerp(zoom, targetZoom, ease);
                pan = Vector2.Lerp(pan, targetPan, ease);
                changingScreen = true;
            }
            if (changingScreen) ApplyView();
        }

        private bool OverCard(Vector2 mouse)
        {
            for (int i=0;i<card.childCount;i++)
            {
                var child = (RectTransform)card.GetChild(i);
                if (child.gameObject.activeSelf && RectTransformUtility.RectangleContainsScreenPoint(child,mouse,canvas.worldCamera))
                    return true;
            }
            return false;
        }

        private void ApplyView()
        {
            float x = Mathf.Max(0,(MapWidth*zoom-ViewWidth)/2);
            float y = Mathf.Max(0,(MapHeight*zoom-ViewHeight)/2);
            pan = new Vector2(Mathf.Clamp(pan.x,-x,x),Mathf.Clamp(pan.y,-y,y));
            float tx = Mathf.Max(0,(MapWidth*targetZoom-ViewWidth)/2), ty = Mathf.Max(0,(MapHeight*targetZoom-ViewHeight)/2);
            targetPan = new Vector2(Mathf.Clamp(targetPan.x,-tx,tx),Mathf.Clamp(targetPan.y,-ty,ty));
            map.anchoredPosition = new Vector2(ViewWidth/2,-ViewHeight/2)+pan;
            map.localScale = Vector3.one*zoom;
            LayoutLabels();
            if (!traveling) SyncParty();
            changingScreen = false;
        }

        /// <summary>Icons grow gently as the map zooms in, but never balloon with the terrain.</summary>
        private float IconScale => Mathf.Lerp(.82f, 1.25f, Mathf.InverseLerp(MinZoom, MaxZoom, zoom));

        private void LayoutLabels()
        {
            var occupied = new List<Rect>();
            float iconScale = IconScale;
            foreach (var (marker, _) in nodeMarkers) marker.localScale = Vector3.one * iconScale / zoom;
            party.localScale = Vector3.one/zoom;
            focusMarker.localScale = Vector3.one/zoom;
            focusMarker.anchoredPosition = new Vector2(focusedPoint.x - 18 / zoom, -focusedPoint.y + 18 / zoom);
            LayoutTreasures(); // v1124 C16
            LayoutHome(); // v1125 #6
            Vector2 offset = new((ViewWidth-MapWidth*zoom)/2+pan.x,(ViewHeight-MapHeight*zoom)/2-pan.y);
            if (party.gameObject.activeSelf && data.Nodes.TryGetValue(host?.PartyNode ?? "",out var partyNode))
                occupied.Add(new Rect(Position(partyNode)*zoom + offset + new Vector2(-30.5f,3.5f),new Vector2(23,23)));
            foreach (var (flag,point,seatOrder,nodeId) in flags)
            {
                flag.gameObject.SetActive(host == null || !host.HoldsNode(nodeId));
                flag.localScale = Vector3.one/zoom;
                Vector2 marker = point*zoom + offset;
                Vector2 position = new(14 + seatOrder % 3 * 22, -46 * iconScale - seatOrder / 3 * 30);
                var bounds = new Rect(marker + position - new Vector2(12, 1), new Vector2(24, 30));
                int guard = 0;
                while (occupied.Any(other => other.Overlaps(bounds)) && guard++ < 6)
                {
                    position.y -= 30;
                    bounds.y -= 30;
                }
                Vector2 local = point + position/zoom;
                flag.anchoredPosition = new Vector2(local.x,-local.y);
                occupied.Add(bounds);
            }
            foreach (var (badge, point, order) in minorBadges)
            {
                badge.localScale = Vector3.one / zoom;
                Vector2 pos = new(-20 - order % 3 * 20, -40 * iconScale - order / 3 * 20);
                Vector2 local = point + pos / zoom;
                badge.anchoredPosition = new Vector2(local.x, -local.y);
            }
            Rect cardBounds = openedCard == null ? default :
                new Rect(card.anchoredPosition.x - viewport.anchoredPosition.x,
                    viewport.anchoredPosition.y - card.anchoredPosition.y, openedCard.rect.width, openedCard.rect.height);
            bool IsVisible(Rect bounds) => bounds.xMin >= 3 && bounds.xMax <= ViewWidth - 3 &&
                bounds.yMin >= 3 && bounds.yMax <= ViewHeight - 3 &&
                (openedCard == null || !cardBounds.Overlaps(bounds));

            foreach (var region in regionNames)
            {
                Vector2 topLeft = new(region.anchoredPosition.x, -region.anchoredPosition.y);
                region.gameObject.SetActive(IsVisible(new Rect(topLeft * zoom + offset, region.sizeDelta * zoom)));
            }

            foreach (var (node,plate,label,point) in labels.OrderBy(entry => entry.node.id == host?.PartyNode ? -1 : LabelPriority(entry.node)))
            {
                plate.localScale = Vector3.one/zoom;
                float width = Mathf.Clamp(Mathf.Ceil(label.preferredWidth) + 20, 48, 210);
                plate.sizeDelta = new Vector2(width,30);
                Vector2 marker = point*zoom+offset;
                float icon = IconWidthFor(node) * iconScale;
                Vector2[] candidates = {
                    new(-width/2, 10), new(icon/2, -12), new(-width-icon/2, -12), new(-width/2, -icon*.62f - 26)
                };
                bool shown = false;
                if (LabelPriority(node) < 3 || seats.Contains(node.id) || zoom >= 1.7f || node.id == host?.PartyNode)
                    foreach (var position in candidates)
                    {
                        var bounds = new Rect(marker+position,new Vector2(width,30));
                        if (!IsVisible(bounds) || occupied.Any(other => other.Overlaps(bounds))) continue;
                        Vector2 local = point + position/zoom;
                        plate.anchoredPosition = new Vector2(local.x,-local.y);
                        occupied.Add(bounds);
                        shown = true;
                        break;
                    }
                if (plate.gameObject.activeSelf != shown) plate.gameObject.SetActive(shown);
            }
        }

        private static int LabelPriority(MapNode node) => node.type switch
        {
            "capital" => 0,
            "city" => 1,
            "sect" => 2,
            _ => 3
        };

        private void ClearCard()
        {
            MapUi.Clear(card);
            openedCard = null;
            LayoutLabels();
            cardActions.Clear();
            MapUi.Clear(routeLayer);
            focusMarker.gameObject.SetActive(false);
        }

        private RectTransform Card(string title,string subtitle)
        {
            ClearCard();
            var panel = MapUi.Docket(card,title,0,0,426,680);
            MapUi.Kit(panel, "門楣", 9, 9, 408, 94, "Wood", false);
            openedCard = panel;
            LayoutLabels();
            cardFaction = null;
            MapUi.Text(panel,title,20,16,342,48,31,MapUi.Paper);
            MapUi.Text(panel,subtitle,20,66,382,32,19,MapUi.Gold,TextAnchor.MiddleLeft,"Names");
            var divider = MapUi.Rect(panel,"Divider",20,100,386,8).gameObject.AddComponent<Image>();
            divider.sprite = UiKit.Sprite("Divider");
            divider.raycastTarget = false;
            if (divider.sprite == null) divider.color = MapUi.Gold;
            MapUi.Button(panel,"×",370,18,38,38,ClearCard,MapUi.Red,22);
            return panel;
        }

        /// <summary>San10-style stronghold command card: banner, leader, garrison, roads and scout / intel / march actions.</summary>
        private void ShowNode(MapNode node)
        {
            if (traveling) return;
            var factions = (host is GameState game ? game.FactionControllers(node) : data.Controllers(node)).ToArray();
            var faction = factions.FirstOrDefault();
            bool held = host.HoldsNode(node.id);
            bool outlaw = faction != null && faction.Outlaw && !held;
            var panel = Card(node.Label, $"{TypeName(node.type)}　{node.region ?? ""}");
            FocusMarker(node);
            bool known = faction != null && host.IsFactionKnown(faction.id);
            // Faction banner hanging from the card's top edge (the sect's own banner once taken).
            var banner = MapUi.Panel(panel, "勢力旗", 300, 0, 58, 92,
                held ? new Color(.55f, .16f, .12f) : faction?.Tint ?? new Color(.45f, .42f, .36f));
            banner.GetComponent<Image>().raycastTarget = false;
            MapUi.Panel(banner, "旗緣", 0, 86, 58, 6, MapUi.Gold).GetComponent<Image>().raycastTarget = false;
            MapUi.Text(banner, held ? host.SectLabel.Substring(0, 1) : faction == null ? "無" : faction.Label.Substring(0, 1),
                0, 8, 58, 70, 40, MapUi.Paper, TextAnchor.MiddleCenter, "Names");
            if (held)
            {
                MapUi.Text(panel, "控制勢力", 20, 116, 386, 24, 18, MapUi.Red);
                MapUi.Text(panel, host.SectLabel, 20, 145, 386, 40, 26, MapUi.Ink);
            }
            else if (faction != null)
            {
                var gameRef = host as GameState;
                string fPortrait = gameRef != null ? gameRef.FactionPortrait(faction) : faction.PortraitId;
                string fLeader = gameRef != null ? gameRef.FactionLeaderName(faction) : (faction.leader ?? "不詳");
                MapUi.Portrait(panel, known ? PortraitService.Resolve(fPortrait) : null, 20, 116, 104, 138);
                if (!known) MapUi.Text(panel, "？", 20, 116, 104, 138, 54, MapUi.Paper, TextAnchor.MiddleCenter);
                MapUi.Text(panel, "控制勢力", 140, 112, 140, 24, 18, MapUi.Red);
                MapUi.Text(panel, faction.Label, 140, 134, 266, 34, 26, MapUi.Ink);
                MapUi.Text(panel, known ? $"首領　{fLeader}" : "首領　尚待打探", 140, 168, 266, 26, 19, MapUi.Ink);
                string relation = faction.RelationWith(host.RelationShift(faction.id));
                MapUi.Text(panel, $"關係　{relation}", 140, 194, 150, 26, 19,
                    relation == "敵對" ? MapUi.Red : relation == "友善" ? MapUi.Jade : MapUi.Ink);
                var talks = MapUi.Button(panel, "外交", 300, 190, 106, 32, () => OpenDiplomacy(faction), MapUi.Red, 18);
                talks.name = "據點外交";
                talks.interactable = host is GameState;
                cardActions.Add(talks);
            }
            else
                MapUi.Text(panel, "此地沒有已知的控制勢力", 20, 120, 386, 34, 21, MapUi.Jade);
            if (host is GameState campaign && campaign.FactionMapNotice(node.id) is string notice)
                MapUi.Text(panel, notice, 140, 222, 266, 30, 16, MapUi.Red);
            else if (held || outlaw)
                MapUi.Text(panel, held ? $"【本派據點・{host.SectLabel}】" : "【草莽據點・易攻】", 140, 222, 266, 30, 20,
                    held ? MapUi.Jade : MapUi.Red, TextAnchor.MiddleLeft, "Names");

            // Local per-city defences and strategic intelligence.
            int y = faction == null && !held ? 160 : 260;
            var cityGame = host as GameState;
            bool isSeat = faction != null && cityGame != null && cityGame.IsFactionSeat(faction, node.id);
            if (held && cityGame != null)
            {
                int garrisonCount = cityGame.PeopleAt(node.id).Length;
                int incomingCount = cityGame.PeopleBoundFor(node.id) - garrisonCount;
                int builtCount = cityGame.ActiveStrongholdId == node.id
                    ? cityGame.Buildings.Count(b => b != null)
                    : cityGame.GetOrCreateStronghold(node.id, "player").buildingIds.Count(id => !string.IsNullOrEmpty(id));
                Stat(20, "據點定位", node.id == cityGame.StartNode ? "本門總舵" : "轄下分城");
                Stat(150, "城內", incomingCount > 0 ? $"{garrisonCount}+{incomingCount}人" : $"{garrisonCount}人");
                Stat(280, "城內建築", $"{builtCount}棟");
            }
            else if (faction != null)
            {
                Stat(20, "據點定位", outlaw ? "草莽寨" : isSeat ? "勢力總壇" : "轄下分城");
                int realmDef = cityGame?.FindRealm(faction.id)?.defenses ?? 15;
                Stat(150, "實際城防", !known ? "？" : outlaw ? OutlawGuard(node) : $"防 {realmDef}");
                string estGarrison = "待打探";
                if (known && cityGame != null)
                {
                    var estReq = cityGame.AssaultBattleRequest(faction, targetNode: node);
                    var estRoster = cityGame.SandboxEncounterRoster(estReq);
                    string estLeadRank = estRoster.Length > 0 ? cityGame.FighterRank(estRoster[0]) : "B";
                    estGarrison = $"{estRoster.Length}人・{estLeadRank}";
                }
                else if (known)
                {
                    estGarrison = faction.leaderRank == "B+" ? "B" : (faction.leaderRank ?? "—");
                }
                Stat(280, "預估守軍", estGarrison);
            }
            else
            {
                Stat(20, "據點定位", TypeName(node.type));
                Stat(150, "守備", Defence(node.type));
                Stat(280, "控制勢力", "無主");
            }
            y += 54;
            if (!held && factions.Length > 1)
            {
                MapUi.Text(panel, "另有勢力　" + string.Join("、", factions.Skip(1).Select(f => f.Label)), 20, y, 386, 22, 16, MapUi.Ink);
                y += 22;
            }
            var minors = (host is GameState mState ? mState.MinorPowersAt(node) : data.MinorPowersAt(node)).ToArray();
            if (minors.Length > 0)
            {
                string minorText = "諸勢力駐地：" + string.Join("、", minors.Select(m => m.Label)) + "（征伐可跨過）";
                var minorBtn = MapUi.Button(panel, minorText, 20, y, 386, 24, () => ShowFaction(minors[0]), new Color(.28f, .22f, .16f, .90f), 14);
                cardActions.Add(minorBtn);
                y += 26;
            }
            var descTxt = MapUi.Text(panel, node.desc ?? "", 20, y, 386, 38, 16, MapUi.Ink, TextAnchor.UpperLeft, "Narration");
            descTxt.resizeTextForBestFit = true;
            descTxt.resizeTextMinSize = 13;
            descTxt.resizeTextMaxSize = 16;
            y += 40;

            var cityRes = GameState.RegionalResources.Where(r => r.parentNode == node.id).ToArray();
            string resSummary = cityRes.Length == 0
                ? "附屬產區：無（交通要道）"
                : "附屬產區：" + string.Join("、", cityRes.Select(r =>
                {
                    var parts = new List<string>();
                    if (r.silverPerXun > 0) parts.Add($"銀+{r.silverPerXun}");
                    if (r.foodPerXun > 0) parts.Add($"糧+{r.foodPerXun}");
                    if (r.materialsPerXun > 0) parts.Add($"材+{r.materialsPerXun}");
                    string yieldStr = parts.Count > 0 ? $"（{string.Join(" ", parts)}）" : "";
                    return r.name + yieldStr;
                }));
            string cityDetailLine = "";
            if (held && cityGame != null)
            {
                var stationed = cityGame.PeopleAt(node.id).Select(cityGame.SparName).ToArray();
                cityDetailLine = stationed.Length > 0
                    ? "城內門人：" + string.Join("、", stationed.Take(4)) + (stationed.Length > 4 ? $" 等{stationed.Length}人" : "")
                    : "城內門人：目前空城（可自總舵調派門人前來）";
            }
            else if (faction != null && known && cityGame != null)
            {
                if (isSeat)
                {
                    int capBooks = cityGame.AiTradeableManuals(faction.id).Length;
                    cityDetailLine = $"總壇重地：{cityGame.FactionLeaderName(faction)}親鎮；攻克可奪鎮派武學" + (capBooks > 0 ? $"及{capBooks}冊藏書" : "");
                }
                else
                {
                    cityDetailLine = $"分城防務：守將率部防禦（首領坐鎮{data.NodeLabel(cityGame.FactionSeat(faction))}）；攻克即奪產區";
                }
            }
            else if (faction != null)
            {
                cityDetailLine = "單城虛實：尚待派人打探守軍人數與城防";
            }
            var intelStrip = MapUi.Kit(panel, "單城情報", 20, y, 386, 44, "Xuan", false);
            intelStrip.GetComponent<Image>().raycastTarget = false;
            var intelTxt = MapUi.Text(intelStrip, string.IsNullOrEmpty(cityDetailLine) ? resSummary : resSummary + "\n" + cityDetailLine,
                8, 3, 370, 38, 14, MapUi.Ink, TextAnchor.MiddleLeft, "Narration");
            intelTxt.resizeTextForBestFit = true;
            intelTxt.resizeTextMinSize = 12;
            intelTxt.resizeTextMaxSize = 14;
            y += 48;

            // Connected roads as chips; clicking one jumps to that stronghold.
            MapUi.Text(panel, "相通驛路", 20, y, 200, 24, 18, MapUi.Red);
            var treasure = RealmContent.Data.treasures.FirstOrDefault(site => site.node == node.id && !Claimed(site));
            if (treasure != null)
                cardActions.Add(MapUi.Button(panel, "入境探寶", 280, y - 4, 126, 30, () => ShowTreasure(treasure), null, 16));
            y += 28;
            var roads = data.Connections(node);
            if (roads.Count == 0) MapUi.Text(panel, "沒有相連道路", 20, y, 386, 26, 18, MapUi.Ink);
            int chip = 0;
            foreach (var road in roads.GroupBy(road => road.Other(node.id)).Select(group => group.First()).Take(6))
            {
                var other = data.Nodes[road.Other(node.id)];
                var button = MapUi.Button(panel, $"{other.Label}　{road.days}日", 20 + chip % 3 * 130, y + chip / 3 * 33, 124, 29,
                    () => ShowNode(other), null, 15);
                cardActions.Add(button);
                chip++;
            }
            y += Mathf.Max(1, (chip + 2) / 3) * 33 + 4;

            var route = data.Route(host.PartyNode, node.id);
            string message = node.id == host.PartyNode ? "隊伍就在此地" : route == null ? "沒有可通的道路" :
                $"行軍　{route.Days} 日" + (host.TravelCost(route.Ap) > 0 ? $"　行動力 {host.TravelCost(route.Ap)}" : "");
            MapUi.Text(panel, message, 20, y, 386, 22, 19, MapUi.Jade);
            y += 22;
            if (outlaw)
            {
                MapUi.Text(panel, $"戰力 {host.SectPower}・攻討 2 點", 20, y, 386, 16, 16, MapUi.Jade);
                y += 16;
            }
            if (route != null)
            {
                // v1126 #12: the path line only shows when it cannot reach the attack note above the buttons.
                if (y + 24 <= 560)
                    MapUi.Text(panel, string.Join(" → ", route.Nodes.Select(data.NodeLabel)), 20, y, 386, Mathf.Min(40, 560 - y), 18,
                        MapUi.Ink, TextAnchor.UpperLeft);
                for (int i = 1; i < route.Nodes.Count; i++)
                    Line(routeLayer, Position(data.Nodes[route.Nodes[i - 1]]), Position(data.Nodes[route.Nodes[i]]), MapUi.Red, 3, false);
            }

            // v1126 #12: command row — attack (every stronghold; grey with the reason when not possible) /
            // scout or visit / intel / march. The reason line sits right above the buttons.
            Action campaignRun = CampaignRequested == null || faction == null ? null : () =>
                CampaignRequested.Invoke(node, faction, result =>
                {
                    UpdateAp();
                    RefreshTerritoryVisuals();
                    ShowNode(node);
                    status.text = result;
                });
            var attack = AttackOption(node, faction, campaignRun);
            var note = MapUi.Text(panel, attack.note, 20, 560, 386, 48, 17, attack.blocked ? MapUi.Red : MapUi.Jade, TextAnchor.LowerLeft);
            note.name = "攻打說明";
            const int buttonY = 612, buttonW = 92, buttonH = 48;
            var attackButton = MapUi.Button(panel, attack.label, 20, buttonY, buttonW, buttonH, attack.run ?? (() => { }), MapUi.Red, 15);
            attackButton.name = "攻打";
            attackButton.interactable = !attack.blocked && attack.run != null;
            cardActions.Add(attackButton);
            if (held)
            {
                var enterBtn = MapUi.Button(panel, "進入內政", 118, buttonY, buttonW, buttonH, () => EnterStrongholdRequested?.Invoke(node.id), MapUi.Red, 16);
                enterBtn.name = "進入內政";
                cardActions.Add(enterBtn);
            }
            else if (faction != null && !known)
            {
                var scout = MapUi.Button(panel, "派人打探\n行動力 1", 118, buttonY, buttonW, buttonH, () =>
                {
                    if (!host.TrySpendAp(1, "scout:" + faction.id)) return;
                    host.SetFactionKnown(faction.id);
                    UpdateAp();
                    AudioManager.Play("page");
                    ShowNode(node);
                }, null, 15);
                scout.interactable = host.ActionPoints >= 1;
                cardActions.Add(scout);
            }
            else
            {
                var leader = MapUi.Button(panel, "拜會首領", 118, buttonY, buttonW, buttonH, () => LeaderSelected?.Invoke(faction), null, 16);
                leader.interactable = faction != null;
                cardActions.Add(leader);
            }
            var intelButton = MapUi.Button(panel, "勢力情報", 216, buttonY, buttonW, buttonH, () =>
            {
                if (faction != null) ShowFaction(faction);
                else OpenIntel();
            }, null, 16);
            cardActions.Add(intelButton);
            var confirm = MapUi.Button(panel, "確認啟程", 314, buttonY, buttonW, buttonH, () => StartTravel(route, node.id), MapUi.Red, 16);
            confirm.interactable = route != null && host.ActionPoints >= host.TravelCost(route.Ap);
            if (host is GameState { ChooseMapParty: not null } staging && staging.HoldsNode(staging.PartyNode))
                confirm.interactable |= staging.OwnedStrongholds().Where(id => id != staging.PartyNode && staging.PeopleAt(id).Length > 0)
                    .Select(id => data.Route(id, node.id)).Any(trip => trip != null && host.ActionPoints >= host.TravelCost(trip.Ap));
            cardActions.Add(confirm);

            void Stat(int x, string caption, string value)
            {
                var box = MapUi.Kit(panel, caption, x, y, 120, 50, "Wood", false);
                MapUi.Text(box, caption, 10, 3, 100, 19, 16, MapUi.Gold);
                var valTxt = MapUi.Text(box, value, 10, 22, 100, 26, 21, MapUi.Paper, TextAnchor.MiddleRight, "Numbers");
                valTxt.resizeTextForBestFit = true;
                valTxt.resizeTextMinSize = 13;
                valTxt.resizeTextMaxSize = 21;
            }
        }

        internal event Action<MapFaction> LeaderSelected;
        internal event Action<string> EnterStrongholdRequested;

        internal void ShowFaction(MapFaction faction)
        {
            if (traveling) return;
            var world = host as GameState;
            string curSeat = world != null ? world.FactionSeat(faction) : faction.seat;
            var panel = Card(faction.Label,$"{faction.TypeName}・{faction.AiStyleLabel}　{data.NodeLabel(curSeat)}");
            bool known = host.IsFactionKnown(faction.id);
            int shift = host.RelationShift(faction.id);
            string current = faction.StanceWith(shift);
            var stance = current == "friendly" ? new Color(.20f,.39f,.28f) :
                current == "hostile" ? MapUi.Red : MapUi.Ink;
            cardFaction = faction;
            string attitude = host is GameState game ? $" {game.Attitude(faction):+0;-0;0}" : "";
            var icon = MapUi.Rect(panel, "勢力圖示", 20, 107, 28, 28).gameObject.AddComponent<RawImage>();
            icon.texture = UiKit.Icon(UiKit.FactionIcon(faction));
            icon.raycastTarget = false;
            MapUi.Text(panel,"關係　"+faction.RelationWith(shift)+attitude,54,105,142,32,19,stance);
            var talks = MapUi.Button(panel,"外交",200,107,96,36,() => OpenDiplomacy(faction),MapUi.Red);
            talks.name = "門派外交";
            talks.interactable = host is GameState;
            if (!known)
            {
                MapUi.Text(panel,"尚待打探首領與門人",20,166,386,48,23,MapUi.Ink);
                var scout = MapUi.Button(panel,"派人打探　行動力 1",20,599,386,48,() =>
                {
                    if (!host.TrySpendAp(1,"scout:"+faction.id)) return;
                    host.SetFactionKnown(faction.id);
                    UpdateAp();
                    AudioManager.Play("page");
                    ShowFaction(faction);
                },MapUi.Red);
                scout.interactable = host.ActionPoints >= 1;
                return;
            }
            string curPortrait = world != null ? world.FactionPortrait(faction) : faction.PortraitId;
            string curLeader = world != null ? world.FactionLeaderName(faction) : (faction.leader ?? "—");
            MapUi.Portrait(panel, PortraitService.Resolve(curPortrait), 20, 149, 100, 119);
            MapUi.Text(panel,$"首領　{curLeader}",133,149,GameState.IsMaster(faction) ? 166 : 274,32,22,MapUi.Ink);
            MasterChallengeButton(panel, faction); // v1126b 決定 3: 天下第一
            MapUi.Button(panel,"掌門",303,105,103,34,() => LeaderSelected?.Invoke(faction),MapUi.Red);
            var leader = world != null && !string.IsNullOrEmpty(curLeader) ? world.FactionFighter(faction, curLeader) : null;
            string rank = leader == null ? (world != null ? world.FactionLeaderRank(faction) : faction.leaderRank) : world.FighterRank(leader);
            string cap = leader == null ? faction.leaderCap : GameState.FighterCap(leader);
            MapUi.Text(panel, RankSystem.FormatKnown(rank, cap), 133, 183, 270, 30, 22, RankSystem.Color(rank));
            if (!string.IsNullOrEmpty(faction.leaderWeapon))
                MapUi.Text(panel,"神兵　"+faction.WeaponLabel,133,213,270,24,18,MapUi.Red);
            var stats = new[]
            {
                ("hud_rep", faction.reputation), ("hud_disciple", faction.disciples), ("hud_silver", faction.money)
            };
            for (int index = 0; index < stats.Length; index++)
            {
                int x = 133 + 91 * index;
                var symbol = MapUi.Rect(panel, "勢力資源", x, 243, 22, 22).gameObject.AddComponent<RawImage>();
                symbol.texture = UiKit.Icon(stats[index].Item1);
                symbol.raycastTarget = false;
                MapUi.Text(panel, stats[index].Item2.ToString(), x + 26, 239, 63, 29, 18, MapUi.Ink);
            }
            MapUi.Text(panel,"絕學　"+faction.Arts,20,276,386,54,19,MapUi.Ink,TextAnchor.UpperLeft);
            bool hasLines = faction.leaderLines?.Any(line => line != null) == true;
            string keqing = host is GameState econ ? econ.KeqingSummary(faction) : null; // v1129 S2ECON 客卿
            string artsRule = host is GameState artsHost ? artsHost.FactionArtsUnlockText(faction) : null; // v1129 T42B
            string aiManuals = host is GameState aiHost ? aiHost.AiCapturedManualSummary(faction) : null;
            string extraDesc = (faction.desc ?? "") + (keqing != null ? "\n" + keqing : "") + (artsRule != null ? "\n秘笈　" + artsRule : "") + (aiManuals != null ? "\n" + aiManuals : "");
            MapUi.Text(panel, extraDesc, 20, 337, 386, hasLines ? 104 : 212, 20, MapUi.Ink, TextAnchor.UpperLeft, "Narration");
            if (hasLines)
            {
                MapUi.Panel(panel,"Skill divider",20,444,386,1,new Color(.65f,.51f,.34f));
                DrawFamily(panel,leader?.lines ?? faction.leaderLines?.Where(l => l != null).Select(l => new SkillLine { id = l.id, rank = l.rank, cap = l.cap }).ToArray(),"戰鬥技能",MapSkillLine.Combat,20);
                DrawFamily(panel,leader?.lines ?? faction.leaderLines?.Where(l => l != null).Select(l => new SkillLine { id = l.id, rank = l.rank, cap = l.cap }).ToArray(),"生產技能",MapSkillLine.Production,222);
            }
            MapUi.Panel(panel,"Notables divider",20,553,386,1,new Color(.65f,.51f,.34f));
            int row = 0;
            foreach (var notable in (faction.notables ?? Array.Empty<FactionNotable>()).Where(n => n != null).Take(2))
            {
                int y = 562 + row++*51;
                MapUi.Text(panel,$"{notable.name}　{notable.title}",20,y,250,29,19,MapUi.Ink);
                var fighter = world?.FactionFighter(faction, notable.name);
                string grade = fighter == null ? notable.rank : world.FighterRank(fighter);
                MapUi.Text(panel, RankSystem.FormatKnown(grade, fighter == null ? notable.cap : GameState.FighterCap(fighter)),
                    273, y, 135, 29, 19, RankSystem.Color(grade));
                MapUi.Text(panel,notable.desc ?? "",20,y+26,386,25,18,MapUi.Ink);
            }
        }

        private static void DrawFamily(Transform panel,SkillLine[] training,string title,
            IReadOnlyDictionary<string,string> names,int x)
        {
            MapUi.Text(panel,title,x,450,184,29,18,MapUi.Red);
            int row = 0;
            var lines = (training ?? Array.Empty<SkillLine>())
                .Where(line => line != null && names.ContainsKey(line.id ?? ""))
                .OrderByDescending(line => RankSystem.Order(line.rank)).Take(2);
            foreach (var line in lines)
            {
                int y = 480 + row++*28;
                MapUi.Text(panel,names[line.id],x,y,77,21,18,MapUi.Ink);
                Color tier = RankSystem.Color(line.rank);
                MapUi.Text(panel,RankSystem.FormatKnown(line.rank,line.cap),x+77,y,102,21,18,tier);
                float cap = Mathf.Clamp01((RankSystem.Order(line.cap)+1)/7f);
                float rank = Mathf.Min(cap,Mathf.Clamp01((RankSystem.Order(line.rank)+1)/7f));
                if (cap > 0) MapUi.Panel(panel,"Rank cap",x,y+22,184*cap,3,new Color(.72f,.63f,.49f));
                if (rank > 0) MapUi.Panel(panel,"Current rank",x,y+22,184*rank,3,tier);
            }
            if (row == 0) MapUi.Text(panel,"—",x,478,185,26,18,MapUi.Ink);
        }

        private void OpenIntel()
        {
            if (traveling) return;
            AudioManager.Play("page");
            intelFromSect = false;
            intel.Open(host);
        }

        /// <summary>v1125 #19: intel opened from the sect toolbar; going back from it returns straight to the sect.</summary>
        internal void OpenIntelOverview()
        {
            OpenIntel();
            intelFromSect = true;
        }

        private bool intelFromSect;

        /// <summary>
        /// v1125 #16: one step back — diplomacy / intel first (toolbar intel closes the whole map), then the open
        /// stronghold or faction card, then the map itself.
        /// </summary>
        internal void Back()
        {
            if (diplomacy != null && diplomacy.IsOpen)
            {
                if (!diplomacy.TalkCommitted) diplomacy.Close();
                return;
            }
            if (intel != null && intel.IsOpen)
            {
                intel.Close();
                if (intelFromSect)
                {
                    intelFromSect = false;
                    Close();
                }
                return;
            }
            if (openedCard != null)
            {
                ClearCard();
                return;
            }
            Close();
        }
        internal void CaptureIntel() => OpenIntel();
        internal void CapturePeopleIntel() => intel.CapturePeopleTab();

        internal void CaptureStronghold(MapFaction faction)
        {
            CenterOn(faction.seat);
            ApplyView();
            ShowNode(data.Nodes[faction.seat]);
        }

        internal void FocusFaction(MapFaction faction)
        {
            if (traveling) return;
            intel.Close();
            if (data.Nodes.TryGetValue(faction.seat ?? "",out var node))
            {
                zoom = targetZoom = 1.85f;
                Vector2 p = Position(node);
                pan = targetPan = new Vector2((MapWidth/2-p.x)*zoom-150,(p.y-MapHeight/2)*zoom);
                ApplyView();
            }
            ShowFaction(faction);
            if (data.Nodes.TryGetValue(faction.seat ?? "",out var focused))
                FocusMarker(focused);
        }

        private void FocusMarker(MapNode node)
        {
            focusedPoint = Position(node);
            focusMarker.anchoredPosition = new Vector2(focusedPoint.x - 18 / zoom, -focusedPoint.y + 18 / zoom);
            LayoutTreasures(); // v1124 C16
            focusMarker.gameObject.SetActive(true);
        }

        private void CenterOn(string id)
        {
            if (!data.Nodes.TryGetValue(id ?? "",out var node)) return;
            zoom = targetZoom = Mathf.Max(zoom,MinZoom);
            Vector2 p = Position(node);
            pan = targetPan = new Vector2((MapWidth/2-p.x)*zoom,(p.y-MapHeight/2)*zoom);
        }

        private void UpdateAp()
        {
            if (host is GameState campaign)
            {
                foreach (var (node, label) in factionAlerts)
                    label.gameObject.SetActive(campaign.FactionMapNotice(node) != null);
            }
            ap.text = $"{host.DateText}　行動力 {host.ActionPoints}";
            if (host is not GameState game) return;
            victoryStrip.text = RouteStrip(game); // v1126b 決定 3: the four routes
            if (diplomacyLabel != null) diplomacyLabel.text = game.PendingDiploEvent != null ? "外交・急報" : "外交";
        }

        internal void OpenDiplomacy(MapFaction faction, bool openEvent = false)
        {
            if (traveling || host is not GameState game) return;
            intel.Close();
            AudioManager.Play("page");
            diplomacy.Open(game, faction);
            if (openEvent && game.PendingDiploEvent != null) diplomacy.OpenPendingEvent();
        }

        internal DiplomacyPanel CaptureDiplomacy => diplomacy;
        private void SyncParty()
        {
            bool found = data.Nodes.TryGetValue(host.PartyNode ?? "",out var node);
            party.gameObject.SetActive(found);
            if (found) MoveParty(Position(node));
        }
        private void MoveParty(Vector2 p) => party.anchoredPosition = new Vector2(p.x-19/zoom,-p.y-15/zoom);

        private void StartTravel(MapRoute route,string destination, string[] assigned = null)
        {
            if (traveling) return;
            if (assigned == null && host is GameState { ChooseMapParty: not null } selecting)
            { selecting.ChooseMapParty($"行軍前往・{data.NodeLabel(destination)}", party => StartTravel(route, destination, party)); return; }
            if (assigned != null && host is GameState state)
            {
                var origins = assigned.Select(state.PersonNode).Distinct().ToArray();
                if (origins.Length != 1 || origins[0] == null)
                {
                    status.text = "請選同一出發地的隊員。";
                    return;
                }
                string origin = origins[0];
                if (origin == destination)
                {
                    status.text = "所選隊員已在目的地。";
                    return;
                }
                route = data.Route(origin, destination);
                if (route == null)
                {
                    status.text = "出發地與目的地之間沒有道路。";
                    return;
                }
                if (!state.CommitMapTravel(assigned, host.TravelCost(route.Ap), destination, origin))
                {
                    status.text = $"無法出發。此路程 {route.Days} 日，需 {host.TravelCost(route.Ap)} 點行動力。";
                    return;
                }
            }
            else if (route == null || !host.TrySpendAp(host.TravelCost(route.Ap), "travel:" + destination)) return;
            selected = destination;
            traveling = true;
            host.AdvanceDays(route.Days);
            foreach (var button in cardActions) button.interactable = false;
            UpdateAp();
            status.text = "一行人正在趕路……";
            AudioManager.Play("departure");
            StartCoroutine(Animate(route,destination));
        }

        private IEnumerator Animate(MapRoute route,string destination)
        {
            for (int i=1;i<route.Nodes.Count;i++)
            {
                Vector2 a = Position(data.Nodes[route.Nodes[i-1]]);
                Vector2 b = Position(data.Nodes[route.Nodes[i]]);
                for (float t=0;t<1;t+=Time.unscaledDeltaTime/.46f)
                {
                    MoveParty(Vector2.Lerp(a,b,t));
                    yield return null;
                }
            }
            FinishTravel(destination);
            ShowNode(data.Nodes[destination]);
        }

        private void FinishTravel(string destination)
        {
            host.PartyNode = destination;
            traveling = false;
            SyncParty();
            AudioManager.Play("arrival");
            string[] events = { "行旅在茶棚交換沿途消息。","驛路旁傳來商隊的鈴聲。","暮色漸深，隨行弟子尋了處歇腳地。" };
            string fortune = host.TravelFortune();
            status.text = $"抵達{data.NodeLabel(destination)}。{fortune ?? events[UnityEngine.Random.Range(0,events.Length)]}";
        }
    }
}
