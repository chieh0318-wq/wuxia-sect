using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    /// <summary>
    /// Koei Nobunaga's Ambition: Shinsei / ROTK 14 visual kit:
    /// deep indigo-obsidian translucent panels, antique-gold L-corner ornaments,
    /// horizontal/vertical ink gradients, circular medallion masks, and circular AP arc dials.
    /// </summary>
    internal static class KoeiUiKit
    {
        internal static readonly Color IndigoDeep   = new(0.055f, 0.078f, 0.118f, 0.92f);
        internal static readonly Color IndigoPanel  = new(0.075f, 0.106f, 0.157f, 0.90f);
        internal static readonly Color IndigoButton = new(0.098f, 0.141f, 0.212f, 0.92f);
        internal static readonly Color IndigoRowAlt = new(0.125f, 0.168f, 0.245f, 0.55f);
        internal static readonly Color IndigoSoft   = new(0.055f, 0.078f, 0.118f, 0.72f);

        internal static readonly Color GoldBright   = new(0.945f, 0.816f, 0.522f, 1f);
        internal static readonly Color GoldAntique  = new(0.788f, 0.643f, 0.353f, 1f);
        internal static readonly Color GoldLine     = new(0.820f, 0.675f, 0.388f, 0.58f);
        internal static readonly Color GoldMuted    = new(0.710f, 0.620f, 0.460f, 1f);

        internal static readonly Color CrimsonDeep  = new(0.420f, 0.105f, 0.100f, 0.96f);
        internal static readonly Color CrimsonMid   = new(0.620f, 0.165f, 0.145f, 0.98f);
        internal static readonly Color CrimsonSeal  = new(0.720f, 0.180f, 0.150f, 1f);

        internal static readonly Color Ivory        = new(0.957f, 0.922f, 0.843f, 1f);
        internal static readonly Color IvoryMuted   = new(0.816f, 0.768f, 0.678f, 1f);
        internal static readonly Color Emerald      = new(0.420f, 0.865f, 0.560f, 1f);
        internal static readonly Color Coral        = new(1.000f, 0.455f, 0.410f, 1f);

        private static readonly Dictionary<string, Sprite> spriteCache = new();
        private static readonly Dictionary<string, Texture2D> texCache = new();

        internal static Sprite HGradient(string key, Color left, Color right)
        {
            if (spriteCache.TryGetValue(key, out var cached) && cached != null) return cached;
            const int w = 64;
            var tex = new Texture2D(w, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                var c = Color.Lerp(left, right, t);
                tex.SetPixel(x, 0, c);
                tex.SetPixel(x, 1, c);
            }
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, 2), Vector2.one * .5f, 100);
            spriteCache[key] = sp;
            return sp;
        }

        internal static Sprite VGradient(string key, Color top, Color bottom)
        {
            if (spriteCache.TryGetValue(key, out var cached) && cached != null) return cached;
            const int h = 64;
            var tex = new Texture2D(2, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            {
                float t = y / (float)(h - 1);
                var c = Color.Lerp(bottom, top, t);
                tex.SetPixel(0, y, c);
                tex.SetPixel(1, y, c);
            }
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, 2, h), Vector2.one * .5f, 100);
            spriteCache[key] = sp;
            return sp;
        }

        internal static Sprite CircleMask(int size = 128)
        {
            string key = "circle_mask_" + size;
            if (spriteCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = (size - 1) * 0.5f;
            float r = half - 1f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                float a = Mathf.Clamp01(r - d + 0.5f);
                tex.SetPixel(x, y, new Color(1, 1, 1, a));
            }
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * .5f, 100);
            spriteCache[key] = sp;
            return sp;
        }

        internal static Sprite CirclePlate(string key, int size, Color center, Color edge, Color ring, float ringPx)
        {
            if (spriteCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = (size - 1) * 0.5f;
            float outer = half - 1f;
            float inner = outer - ringPx;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                if (d > outer + 1f)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }
                float alpha = Mathf.Clamp01(outer - d + 0.7f);
                Color col;
                if (d >= inner)
                {
                    float rimT = Mathf.Clamp01((d - inner) / Mathf.Max(1f, ringPx));
                    col = Color.Lerp(GoldBright, ring, rimT);
                }
                else
                {
                    float grad = Mathf.Clamp01(d / Mathf.Max(1f, inner));
                    col = Color.Lerp(center, edge, grad * grad);
                }
                col.a *= alpha;
                tex.SetPixel(x, y, col);
            }
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * .5f, 100);
            spriteCache[key] = sp;
            return sp;
        }

        internal static Texture2D ApArcRing(int filled, int total, int size = 192)
        {
            total = Mathf.Clamp(total, 1, 12);
            filled = Mathf.Clamp(filled, 0, total);
            string key = $"ap_arc_{filled}_{total}_{size}";
            if (texCache.TryGetValue(key, out var cached) && cached != null) return cached;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = (size - 1) * 0.5f;
            float rOuter = half - 2f;
            float rInner = rOuter - 9.5f;
            float step = 360f / total;
            float gap = Mathf.Min(7f, step * 0.16f);

            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - half;
                float dy = y - half;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d < rInner - 1f || d > rOuter + 1f)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }
                // Start at 12 o'clock and go clockwise
                float deg = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg;
                if (deg < 0) deg += 360f;
                int seg = Mathf.FloorToInt(deg / step) % total;
                float local = deg - seg * step;
                if (local < gap * 0.5f || local > step - gap * 0.5f)
                {
                    tex.SetPixel(x, y, Color.clear);
                    continue;
                }
                float aa = Mathf.Clamp01(Mathf.Min(d - rInner + 0.6f, rOuter - d + 0.6f));
                Color c = seg < filled
                    ? Color.Lerp(GoldAntique, GoldBright, Mathf.Clamp01((d - rInner) / (rOuter - rInner)))
                    : new Color(0.18f, 0.22f, 0.30f, 0.72f);
                c.a *= aa;
                tex.SetPixel(x, y, c);
            }
            tex.Apply(false, true);
            texCache[key] = tex;
            return tex;
        }

        /// <summary>Adds 4 antique-gold L-corner brackets + delicate border hairlines (Koei Shinsei style).</summary>
        internal static void AddKoeiCorners(RectTransform parent, float arm = 16f, float thick = 2f, Color? color = null)
        {
            var col = color ?? GoldAntique;
            var hairline = new Color(col.r, col.g, col.b, 0.32f);

            // Subtle outer hairline
            Edge(parent, "KTop", new(0, 1), new(1, 1), new(2, -1), new(-2, 0), hairline);
            Edge(parent, "KBot", new(0, 0), new(1, 0), new(2, 0), new(-2, 1), hairline);
            Edge(parent, "KLft", new(0, 0), new(0, 1), new(0, 2), new(1, -2), hairline);
            Edge(parent, "KRgt", new(1, 0), new(1, 1), new(-1, 2), new(0, -2), hairline);

            // 4 L-brackets
            Edge(parent, "CTL_H", new(0, 1), new(0, 1), new(0, -thick), new(arm, 0), col);
            Edge(parent, "CTL_V", new(0, 1), new(0, 1), new(0, -arm), new(thick, 0), col);

            Edge(parent, "CTR_H", new(1, 1), new(1, 1), new(-arm, -thick), new(0, 0), col);
            Edge(parent, "CTR_V", new(1, 1), new(1, 1), new(-thick, -arm), new(0, 0), col);

            Edge(parent, "CBL_H", new(0, 0), new(0, 0), new(0, 0), new(arm, thick), col);
            Edge(parent, "CBL_V", new(0, 0), new(0, 0), new(0, 0), new(thick, arm), col);

            Edge(parent, "CBR_H", new(1, 0), new(1, 0), new(-arm, 0), new(0, thick), col);
            Edge(parent, "CBR_V", new(1, 0), new(1, 0), new(-thick, 0), new(0, arm), col);
        }

        private static void Edge(RectTransform parent, string name, Vector2 min, Vector2 max, Vector2 oMin, Vector2 oMax, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            var r = go.GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = min;
            r.anchorMax = max;
            r.offsetMin = oMin;
            r.offsetMax = oMax;
            go.GetComponent<LayoutElement>().ignoreLayout = true;
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        internal static Texture2D ResolveStandeeOrPortrait(string id, string gender)
        {
            if (!string.IsNullOrEmpty(id))
            {
                var st = Resources.Load<Texture2D>("Standees/" + id);
                if (st != null) return st;
                // Map common portrait ids like "hero_m1" / "friend_f"
                if (id.StartsWith("hero_") || id.StartsWith("friend_"))
                {
                    var st2 = Resources.Load<Texture2D>("Standees/" + id);
                    if (st2 != null) return st2;
                }
            }
            return PortraitService.Resolve(string.IsNullOrEmpty(id) ? "friend_f" : id, gender);
        }
    }
}
