using System.Collections.Generic;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class Courtyard
    {
        private readonly List<(Renderer renderer, bool broadleaf, int variation)> canopies = new();
        private readonly List<Renderer> blossoms = new();
        private Renderer meadowSurface, yardSurface;
        private static readonly string[] Meadow = { "#A4B894", "#6D957E", "#BAAB79", "#CDD4D2" };
        private static readonly string[] Earth = { "#FAF4E4", "#E8EADB", "#FFE8CB", "#DBE4ED" };
        private static readonly string[] Fir = { "#AAC3B6", "#83AAA0", "#9AAE96", "#A5B9BE" };
        private static readonly string[][] Leaves =
        {
            new[] { "#BDCC9D", "#B1C895", "#C1CEAA", "#D5C1B4" },
            new[] { "#739477", "#7E9E80", "#8BA988", "#799D88" },
            new[] { "#DDB96D", "#CC945E", "#D5AC71", "#BE795F" }
        };

        internal void RegisterCanopy(Renderer renderer, bool broadleaf, float seed)
        {
            int variation = Mathf.Abs(Mathf.RoundToInt(seed * 137)) % 4;
            canopies.Add((renderer, broadleaf, variation));
            Paint(renderer, broadleaf ? "Broadleaf" : "Fir", Tint(broadleaf ? Leaves[0][variation] : Fir[0]));
        }

        internal void RegisterBlossoms(Renderer renderer) => blossoms.Add(renderer);

        internal void SetSeason(SectSeason season)
        {
            int index = (int)season;
            foreach (var (renderer, broadleaf, variation) in canopies)
            {
                renderer.enabled = !broadleaf || season != SectSeason.Winter;
                if (renderer.enabled)
                    Paint(renderer, broadleaf ? "Broadleaf" : "Fir",
                        Tint(broadleaf ? Leaves[index][variation] : Fir[index]));
            }
            foreach (var blossom in blossoms)
            {
                blossom.enabled = season != SectSeason.Winter;
                if (blossom.enabled)
                    Paint(blossom, "Broadleaf", Tint(season == SectSeason.Spring ? "#E2B6B5" : Leaves[index][1]));
            }
            if (meadowSurface != null) Paint(meadowSurface, "Grass", Tint(Meadow[index]));
            if (yardSurface != null) PaintEarth(yardSurface, new Vector4(-1, -1, 1, 1), Tint(Earth[index]));
        }
    }
}
