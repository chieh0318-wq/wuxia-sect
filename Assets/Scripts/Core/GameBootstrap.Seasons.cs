using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private readonly Queue<(SectSeason season, string date)> seasonQueue = new();
        private Coroutine seasonPlayback;
        private Canvas seasonCanvas;

        private void ResetSeasonPresentation(GameState next)
        {
            if (state != null) state.SeasonChanged -= OnSeasonChanged;
            if (seasonPlayback != null) StopCoroutine(seasonPlayback);
            seasonPlayback = null;
            seasonQueue.Clear();
            HideSeasonCard();
            if (next != null) next.SeasonChanged += OnSeasonChanged;
        }

        private void OnSeasonChanged(SectSeason season, string date)
        {
            ApplyCourtyardSeason();
            map?.RefreshSeason();
            if (Application.isBatchMode || Application.isEditor || capturing) return;
            seasonQueue.Enqueue((season, date));
            seasonPlayback ??= StartCoroutine(PlaySeasonCards());
        }

        private IEnumerator PlaySeasonCards()
        {
            // Wait until the action/report that advanced the calendar finishes constructing its UI.
            yield return null;
            while (seasonQueue.Count > 0)
            {
                var (season, date) = seasonQueue.Dequeue();
                var button = ShowSeasonCard(season, date);
                bool skipped = false;
                button.onClick.AddListener(() => skipped = true);
                float end = Time.unscaledTime + 2.8f;
                var ink = seasonCanvas.GetComponent<CanvasGroup>();
                float started = Time.unscaledTime;
                while (!skipped && Time.unscaledTime < end)
                {
                    ink.alpha = Mathf.Clamp01(Mathf.Min(Time.unscaledTime - started, end - Time.unscaledTime) / .28f);
                    yield return null;
                }
                HideSeasonCard();
            }
            seasonPlayback = null;
        }

        private Button ShowSeasonCard(SectSeason season, string date)
        {
            var obj = new GameObject("Season interlude", typeof(Canvas), typeof(CanvasScaler),
                typeof(CanvasGroup), typeof(GraphicRaycaster));
            obj.transform.SetParent(transform, false);
            seasonCanvas = obj.GetComponent<Canvas>();
            seasonCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            seasonCanvas.sortingOrder = 1000;
            var scaler = obj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.matchWidthOrHeight = .5f;
            var paper = MapUi.Panel(obj.transform, "宣紙", 0, 0, 0, 0, Courtyard.Tint("#E8E1D3"));
            paper.anchorMin = Vector2.zero;
            paper.anchorMax = Vector2.one;
            paper.offsetMin = paper.offsetMax = Vector2.zero;
            SeasonArt.Layer(paper, season, 1);
            var title = MapUi.Text(paper, date, 0, 0, 0, 0, 74, MapUi.Ink, TextAnchor.MiddleCenter);
            Place(title.rectTransform, .15f, .52f, .85f, .69f);
            var verse = MapUi.Text(paper, SeasonArt.Verse(season), 0, 0, 0, 0, 34, MapUi.Ink, TextAnchor.MiddleCenter);
            Place(verse.rectTransform, .1f, .40f, .9f, .51f);
            var hint = MapUi.Text(paper, "點擊繼續", 0, 0, 0, 0, 20, MapUi.Ink, TextAnchor.MiddleCenter);
            Place(hint.rectTransform, .35f, .09f, .65f, .15f);
            return paper.gameObject.AddComponent<Button>();

            static void Place(RectTransform rect, float left, float bottom, float right, float top)
            {
                rect.anchorMin = new Vector2(left, bottom);
                rect.anchorMax = new Vector2(right, top);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
        }

        private void HideSeasonCard()
        {
            if (seasonCanvas == null) return;
            seasonCanvas.gameObject.SetActive(false);
            Destroy(seasonCanvas.gameObject);
            seasonCanvas = null;
        }

        private void ApplyCourtyardSeason()
        {
            int index = (int)state.Season;
            world?.SetSeason(state.Season);
            var horizon = Courtyard.Tint(SkyHorizon[index]);
            var zenith = Courtyard.Tint(SkyZenith[index]);
            view.backgroundColor = horizon;
            RenderSettings.fogColor = horizon;
            RenderSettings.fogStartDistance = index == 3 ? 37 : 55;
            RenderSettings.fogEndDistance = index == 3 ? 152 : 190;
            RenderSettings.ambientSkyColor = Color.Lerp(zenith, horizon, .5f);
            RenderSettings.ambientEquatorColor = Color.Lerp(zenith, horizon, .7f) * .82f;
            RenderSettings.ambientGroundColor = Courtyard.Tint(AmbientGround[index]);
            if (mountainSky != null)
            {
                mountainSky.SetColor("_Horizon", horizon);
                mountainSky.SetColor("_Zenith", zenith);
            }
        }

        private static readonly string[] SkyHorizon = { "#C5CBB9", "#A7BDC1", "#DBBA91", "#D2D4D5" };
        private static readonly string[] SkyZenith = { "#748E91", "#567E91", "#8C7D75", "#87949F" };
        private static readonly string[] AmbientGround = { "#535A4C", "#45554C", "#625548", "#555B62" };
    }
}
