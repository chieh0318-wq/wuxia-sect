using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    internal static class SeasonArt
    {
        private static readonly string[] Names = { "孟春", "孟夏", "孟秋", "孟冬" };
        private static readonly string[] Verses =
        {
            "山門一夜春風入，驛路桃花照客衣。",
            "松陰滿地人聲遠，一樹新蟬過劍廬。",
            "霜葉隨溪出山去，關城斜日又聞砧。",
            "一徑寒雲埋舊石，雪中猶見劍門燈。"
        };
        private static readonly Texture2D[] Washes = new Texture2D[4];

        internal static string Name(SectSeason season) => Names[(int)season];
        internal static string Verse(SectSeason season) => Verses[(int)season];
        internal static string Suffix(SectSeason season) => season.ToString().ToLowerInvariant();

        internal static RawImage Layer(RectTransform parent, SectSeason season, float opacity)
        {
            var rect = MapUi.Rect(parent, "四時墨色", 0, 0, 0, 0);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = rect.gameObject.AddComponent<RawImage>();
            image.texture = Washes[(int)season] ??= Resources.Load<Texture2D>("Seasons/" + Suffix(season));
            image.enabled = image.texture != null;
            image.color = new Color(1, 1, 1, opacity);
            image.raycastTarget = false;
            return image;
        }
    }
}
