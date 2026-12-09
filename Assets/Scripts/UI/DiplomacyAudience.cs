using System;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    internal sealed class DiplomacyAudience : MonoBehaviour
    {
        internal const string SettingKey = "wuxia.ui.diplomacyAudience";
        internal static bool Enabled
        {
            get => PlayerPrefs.GetInt(SettingKey, 1) != 0;
            set
            {
                PlayerPrefs.SetInt(SettingKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        internal static int FinishedFrame { get; private set; } = -1;
        internal const string Accepted = "成", Refused = "拒", Replied = "已覆", Hostile = "交惡";
        internal static string Stamp(bool success) => success ? Accepted : Refused;

        internal static string Stamp(GameState.EnvoyOutcome outcome) => outcome switch
        {
            GameState.EnvoyOutcome.Accepted => Accepted,
            GameState.EnvoyOutcome.Refused => Refused,
            GameState.EnvoyOutcome.Hostile => Hostile,
            _ => null
        };

        internal sealed class Scene
        {
            internal string Title, Envoy, Host, Stamp;
            internal string[] Lines;
            internal Texture2D Background, EnvoyPortrait, HostPortrait;
        }

        internal static Scene Compose(GameState state, MapFaction faction, string title, bool incoming,
            string request, string reply, string stamp, int attitude, DiscipleData assigned = null)
        {
            var hero = state.Protagonist;
            var ownPortrait = assigned == null
                ? PortraitService.Resolve(PortraitService.IdOrDefault(hero.portrait, hero.lookId), hero.gender)
                : PortraitService.Resolve(PortraitService.IdOrDefault(assigned.portrait, assigned.id), assigned.gender);
            string venue = faction.id switch
            {
                "wulong" or "louguan" => "daoist",
                "shaolin" => "buddhist",
                _ => faction.type switch
                {
                    "merchant" => "guild",
                    "court" => "courthouse",
                    "military" => "office",
                    "foreign" => "yurt",
                    "bandit" or "outlaw" => "stockade",
                    _ => "sword"
                }
            };
            string generic = venue switch
            {
                "daoist" => "npc_tao01",
                "buddhist" => "npc_monk01",
                "guild" => "npc_mer01",
                "courthouse" or "office" => "npc_off01",
                "yurt" => "npc_mer02",
                "stockade" => "npc_em05",
                _ => "npc_ym01"
            };
            var otherPortrait = (!incoming ? PortraitService.FindPortrait(state.FactionPortrait(faction)) : null)
                ?? PortraitService.Resolve(generic);
            string envoy = incoming ? faction.Label + "使者" : assigned?.name ?? hero.name;
            string host = incoming ? hero.name : state.FactionLeaderName(faction);
            string greeting = attitude < 0 ? "所來何事？請直言。" :
                attitude < 25 ? "請入座，道明來意。" : "遠來辛苦，請上座。";
            return new Scene
            {
                Title = title, Envoy = envoy, Host = host, Stamp = stamp,
                Lines = new[] { host + "　「" + greeting + "」", envoy + "　" + request, reply },
                Background = (incoming ? Resources.Load<Texture2D>("DiplomacyVenues/v1169_audience") : null)
                    ?? Resources.Load<Texture2D>("DiplomacyVenues/" + (incoming ? "home" : venue))
                    ?? Resources.Load<Texture2D>("DiplomacyVenues/home"),
                EnvoyPortrait = incoming ? otherPortrait : ownPortrait,
                HostPortrait = incoming ? ownPortrait : otherPortrait
            };
        }

        internal static bool Show(RectTransform overlay, Scene scene, Action finished)
        {
            if (!Enabled) return false;
            MapUi.Clear(overlay);
            overlay.gameObject.SetActive(true);
            overlay.SetAsLastSibling();
            var page = MapUi.Docket(overlay, "外交過場", 26, 18, 1548, 864, false);
            var art = MapUi.Rect(page, "接見布景", 10, 10, 1528, 844).gameObject.AddComponent<RawImage>();
            art.texture = scene.Background;
            art.raycastTarget = false;
            var header = MapUi.Kit(page, "刊首", 38, 32, 1472, 72, "Wood", false);
            MapUi.Text(header, scene.Title, 28, 0, 1416, 72, 36, MapUi.Paper, TextAnchor.MiddleCenter);
            Card(82, scene.Envoy, scene.EnvoyPortrait);
            Card(1194, scene.Host, scene.HostPortrait);
            var dialogue = MapUi.Kit(page, "對白", 284, 498, 980, 306, "Lacquer", false);
            MapUi.Text(dialogue, string.Join("\n\n", scene.Lines), 30, 24, 920, 250, 24, MapUi.Paper,
                TextAnchor.UpperLeft, "Narration");
            var seal = MapUi.Kit(page, "結果印", 706, 357, 136, 110,
                scene.Stamp == Refused || scene.Stamp == Hostile ? "Vermilion" : "Wood", false);
            MapUi.Text(seal, scene.Stamp, 0, 0, 136, 110, 42, MapUi.Paper, TextAnchor.MiddleCenter);
            var playback = page.gameObject.AddComponent<DiplomacyAudience>();
            playback.finished = finished;
            playback.fade = page.gameObject.AddComponent<CanvasGroup>();
            playback.fade.alpha = 0;
            playback.started = Time.unscaledTime;
            playback.openedFrame = Time.frameCount;
            var skip = MapUi.Kit(page, "跳過過場", 1280, 742, 220, 56, "Vermilion");
            MapUi.Text(skip, "跳過過場", 0, 0, 220, 56, 24, MapUi.Paper, TextAnchor.MiddleCenter);
            var button = skip.gameObject.AddComponent<Button>();
            button.targetGraphic = skip.GetComponent<Image>();
            button.onClick.AddListener(playback.Finish);
            return true;

            void Card(int x, string name, Texture2D portrait)
            {
                MapUi.Portrait(page, portrait, x, 138, 272, 318);
                var plate = MapUi.Kit(page, name, x, 432, 272, 54, "Wood", false);
                MapUi.Text(plate, name, 8, 0, 256, 54, 26, MapUi.Paper, TextAnchor.MiddleCenter, "Names");
            }
        }

        private Action finished;
        private CanvasGroup fade;
        private float started;
        private int openedFrame;

        private void Update()
        {
            float elapsed = Time.unscaledTime - started;
            fade.alpha = Mathf.Clamp01(elapsed / .3f);
            if (elapsed >= 6f || (Time.frameCount > openedFrame && Input.anyKeyDown)) Finish();
        }

        private void Finish()
        {
            var callback = finished;
            finished = null;
            if (callback == null) return;
            FinishedFrame = Time.frameCount;
            callback();
        }
    }
}
