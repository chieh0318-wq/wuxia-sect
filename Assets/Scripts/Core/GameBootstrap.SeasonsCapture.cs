using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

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
                var scene = DiplomacyDialogue.Data.events.First(entry => entry.id == "birthday");
                var incident = new DiploEvent { id = "birthday", title = "壽宴" };

                SectSeason initial = state.Season;
                for (int turn = 0; turn < 4; turn++)
                {
                    SectSeason season = state.Season;
                    string suffix = SeasonArt.Suffix(season);
                    yield return null;
                    Shot("courtyard_" + suffix);

                    OpenWorldMap();
                    var mapCanvas = map.CaptureCanvas;
                    RouteCanvas(mapCanvas);
                    yield return null;
                    Shot("map_" + suffix);

                    foreach (var (faction, label) in new[] { (city, "city"), (sect, "sect") })
                    {
                        var visit = MapUi.Rect(mapCanvas.transform, "拜訪", 0, 0, 1600, 900);
                        _ = new DiplomacyTalk(visit, state, worldData, faction, scene, null, incident,
                            null, _ => { }, _ => { });
                        yield return null;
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
            Debug.Log("[S4] Captured all 20 seasonal screenshots.");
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
