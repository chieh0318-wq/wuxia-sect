using System;

namespace Wuxia
{
    internal enum SectSeason { Spring, Summer, Autumn, Winter }

    public sealed partial class GameState
    {
        internal SectSeason Season => (SectSeason)((Month - 1) / 3);
        internal string SeasonDate => $"開元{(Year == 1 ? "元" : ChineseNumber(Year))}年　{SeasonArt.Name(Season)}";
        internal event Action<SectSeason, string> SeasonChanged;
    }
}
