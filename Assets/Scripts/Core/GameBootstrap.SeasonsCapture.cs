using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private IEnumerator CaptureSeasons(string directory)
        {
            capturing = true;
            Directory.CreateDirectory(directory);
            const int width = 1600, height = 900;
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var next = new GameState(data);
                var site = M2Data.Load<PrologueData>("prologue").locations.First();
                next.Story.locationId = site.id;
                next.Story.mapNode = site.node;
                EnterCourtyard(next, false);
                controls.enabled = false;
                view.targetTexture = target;
                view.aspect = width / (float)height;
                RouteCanvas(ui.Canvas);
                var worldData = WorldMapData.Load();
                var city = worldData.Factions.First(f => f.type == "merchant");
                var sect = GameState.FindFaction("shaolin");
                var action = GameState.DiploActionById("gift");
                var scene = DiplomacyDialogue.Data.actions.First(entry => entry.id == action.id);
                var march = new GameState(data);
                var boundaries = new System.Collections.Generic.List<SectSeason>();
                march.SeasonChanged += (season, date) =>
                {
                    if (march.Day != 1 || (march.Month - 1) % 3 != 0 || date != march.SeasonDate)
                        throw new InvalidOperationException("Season event fired outside of a first xun.");
                    boundaries.Add(season);
                };
                var expected = Enumerable.Range(1, 4).Select(offset => (SectSeason)(((int)march.Season + offset) % 4)).ToArray();
                march.AdvanceDays(360);
                if (!boundaries.SequenceEqual(expected))
                    throw new InvalidOperationException("A continuous march did not emit all four boundaries in calendar order.");
                Debug.Log("[S4] Continuous march emitted four sequential first-xun season events.");

                SectSeason initial = state.Season;
                for (int turn = 0; turn < 4; turn++)
                {
                    SectSeason season = state.Season;
                    string suffix = SeasonArt.Suffix(season);
                    if (Resources.Load<Texture2D>("Seasons/" + suffix) == null ||
                        Resources.Load<Texture2D>("WorldMap/map_city_major_" + suffix) == null ||
                        Resources.Load<Texture2D>("WorldMap/map_sect_peak_" + suffix) == null)
                        throw new InvalidOperationException("Missing seasonal textures for " + suffix);
                    ui.Refresh(state);
                    yield return null;
                    Shot("courtyard_" + suffix);

                    OpenWorldMap();
                    var mapCanvas = map.CaptureCanvas;
                    RouteCanvas(mapCanvas);
                    yield return null;
                    Shot("map_" + suffix);

                    var visits = new System.Collections.Generic.List<(MapFaction faction, string label, string texture)>
                    {
                        (city, "city", "town_" + suffix),
                        (sect, "sect", season == SectSeason.Winter ? "songshan_winter" : "songshan")
                    };
                    if (season == SectSeason.Summer)
                    {
                        visits.Add((GameState.FindFaction("huayue"), "mountain", "high_mountain"));
                        visits.Add((GameState.FindFaction("lingnan_dongzhai"), "forest", "forest"));
                        visits.Add((GameState.FindFaction("chicheng"), "waterfall", "waterfall"));
                    }
                    foreach (var (faction, label, texture) in visits)
                    {
                        var visit = MapUi.Rect(mapCanvas.transform, "拜訪", 0, 0, 1600, 900);
                        state.SetFactionKnown(faction.id);
                        state.RefillAp();
                        state.ApplyEffects(new[] { new GameEffect { key = "silver", value = 100 } });
                        var talk = new DiplomacyTalk(visit, state, worldData, faction, scene, action, null,
                            null, _ => { }, error => throw new InvalidOperationException(error));
                        for (int page = 0; !talk.Committed && page < 24; page++)
                        {
                            var advance = visit.GetComponentsInChildren<Button>().First(button => button.name == "對話繼續");
                            advance.onClick.Invoke();
                        }
                        if (!talk.Committed)
                            throw new InvalidOperationException("Capture did not reach the diplomacy venue.");
                        // Pass the arrival narration to show the venue itself with the actual visitor and host.
                        visit.GetComponentsInChildren<Button>().First(button => button.name == "對話繼續").onClick.Invoke();
                        yield return null;
                        var backdrop = visit.GetComponentsInChildren<RawImage>().Single(image => image.name == "拜訪布景");
                        if (backdrop.texture?.name != texture)
                            throw new InvalidOperationException($"Unexpected backdrop for {faction.id}: {backdrop.texture?.name} (expected {texture}).");
                        Shot($"visit_{label}_{suffix}");
                        visit.gameObject.SetActive(false);
                        Destroy(visit.gameObject);
                    }

                    map.Close();
                    controls.enabled = false;
                    state.AdvanceDays((3 - (state.Month - 1) % 3) * 30 - state.Day + 1);
                    state.PendingReports.Clear();
                    if (state.Season != (SectSeason)(((int)initial + turn + 1) % 4))
                        throw new InvalidOperationException("Season capture did not advance to the next seasonal boundary.");
                    ShowSeasonCard(state.Season, state.SeasonDate);
                    RouteCanvas(seasonCanvas);
                    yield return null;
                    Shot("interlude_" + SeasonArt.Suffix(state.Season));
                    HideSeasonCard();
                }
            }
            finally
            {
                view.targetTexture = null;
                RenderTexture.active = previous;
                Destroy(target);
                Destroy(pixels);
            }
            Debug.Log("[Seasons] Captured all 23 seasonal screenshots.");
            Application.Quit(0);

            void RouteCanvas(Canvas canvas)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = view;
                canvas.planeDistance = view.nearClipPlane + .11f;
            }

            void Shot(string name)
            {
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(view, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), pixels.EncodeToPNG());
                Debug.Log("[S4] " + name);
            }
        }
    }
}
