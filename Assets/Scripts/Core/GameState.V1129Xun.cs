using UnityEngine;

namespace Wuxia
{
    public sealed partial class StoryProgress
    {
        // v1129 X: fractional remainders of per-旬 action yields (silver, food, materials, reputation).
        // Old saves lack these fields → 0, which is the correct starting remainder.
        public float xunCarrySilver, xunCarryFood, xunCarryMaterials, xunCarryReputation;
    }

    /// <summary>
    /// v1129 X: one turn = one 旬 (1/3 month) and action points / assignment charges refill every 旬, so a month now
    /// holds ~3× as many actions as the monthly design the economy and the martial curve were tuned for.
    /// Everything that accrues PER ACTION is multiplied by <see cref="TurnScale"/> (with fractional carry, so small yields
    /// are never rounded up to 1 per 旬), and everything that accrues PER MONTH but is ticked every 旬 is split into
    /// exact thirds (<see cref="XunShare"/>), so the per-month totals match the original year scale.
    /// </summary>
    public sealed partial class GameState
    {
        internal const int XunPerMonth = 3;

        /// <summary>Editor balance-sim A/B only: true reproduces the pre-X per-旬 rules (full per-action gains,
        /// Max(1, round(x/3)) income split, monthly chances rolled every 旬). Never set in the game.</summary>
        internal static bool LegacyXunScaling;

        internal static float TurnScale => LegacyXunScaling ? 1f : 1f / XunPerMonth;

        /// <summary>
        /// The part of a MONTHLY amount that falls on 旬 <paramref name="xun"/> (0..2). The three shares always add up to
        /// exactly <paramref name="monthly"/> (e.g. 1/month → 0,0,1; 4/month → 1,1,2), so nothing is inflated by rounding.
        /// </summary>
        internal static int XunShare(int monthly, int xun)
        {
            if (LegacyXunScaling) return monthly > 0 ? Mathf.Max(1, Mathf.RoundToInt(monthly / 3f)) : 0;
            xun = Mathf.Clamp(xun, 0, XunPerMonth - 1);
            return FloorDiv(monthly * (xun + 1), XunPerMonth) - FloorDiv(monthly * xun, XunPerMonth);

            static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
        }

        internal int XunShare(int monthly) => XunShare(monthly, XunIndex);

        /// <summary>
        /// Per-旬 chance equivalent to a monthly chance: rolling it on each of the 3 旬 gives the same probability of at
        /// least one success per month as the old once-a-month roll.
        /// </summary>
        internal static float XunChance(float monthlyChance) => LegacyXunScaling ? monthlyChance :
            1f - Mathf.Pow(1f - Mathf.Clamp01(monthlyChance), TurnScale);

        /// <summary>The yield an action really grants this 旬: base × quality × <see cref="TurnScale"/> with carry.</summary>
        internal Yield ActionYield(ActionData action, float quality, bool commit)
        {
            var effect = action?.effect ?? new Yield();
            return new Yield
            {
                silver = Carry(ref Story.xunCarrySilver, effect.silver * quality),
                food = Carry(ref Story.xunCarryFood, effect.food * quality),
                materials = Carry(ref Story.xunCarryMaterials, effect.materials * quality),
                reputation = action?.id == "medicine"
                    ? Carry(ref Story.xunCarryGoodFame, effect.reputation * quality)
                    : Carry(ref Story.xunCarryReputation, effect.reputation * quality)
            };

            int Carry(ref float remainder, float perMonthAction)
            {
                float exact = remainder + perMonthAction * TurnScale;
                int whole = exact >= 0 ? Mathf.FloorToInt(exact + 1e-4f) : -Mathf.FloorToInt(-exact + 1e-4f);
                if (commit) remainder = exact - whole;
                return whole;
            }
        }

        /// <summary>Expected (fractional) per-旬 yield for previews.</summary>
        internal static float ExpectedActionYield(int baseValue, float quality) => baseValue * quality * TurnScale;
    }
}
