using System;
using System.Linq;

namespace Wuxia
{
    public sealed partial class GameState
    {
        // Save data stores the original additive talent effects alongside rewards in Story.apBonus.
        // Apply the same-key rule at read time so old saves keep their non-talent AP.
        private (string name, int amount)[] TalentApSources() =>
            OwnedTalentsOf(HeroId).Distinct().Select(TalentRules.Option).Where(option => option != null)
                .Select(option => (option.name, amount: (option.effects ?? Array.Empty<GameEffect>())
                    .Where(effect => effect?.key == "apMax").Sum(effect => UnityEngine.Mathf.RoundToInt(effect.value))))
                .Where(entry => entry.amount != 0).ToArray();

        private int TalentApAdjustment()
        {
            var sources = TalentApSources();
            return (int)TalentRules.Combine(sources.Select(source => (float)source.amount)) - sources.Sum(source => source.amount);
        }

        private string ApBonusDescription()
        {
            var sources = TalentApSources();
            var best = sources.OrderByDescending(source => source.amount).FirstOrDefault(source => source.amount > 0);
            int rest = Story.apBonus - sources.Sum(source => source.amount);
            return (best.amount > 0 ? $"\n天賦・{best.name} +{best.amount}" : "") +
                string.Concat(sources.Where(source => source.amount < 0).Select(source => $"\n天賦・{source.name} {source.amount}")) +
                (rest != 0 ? $"\n際遇 {rest:+0;-0}" : "");
        }

        /// <summary>
        /// v1126e #5: whether any monthly action can still be afforded (AP and its silver / food). The 月底結算 guide step
        /// and the 「結束本月」 confirmation wait on this.
        /// </summary>
        internal bool HasAffordableAction => ActionPoints > 0 && (Data.Actions ?? Array.Empty<ActionData>())
            .Any(action => action != null && action.apCost > 0 && action.apCost <= ActionPoints &&
                (action.cost == null || CanPay(action.cost)));

#if UNITY_EDITOR
        /// <summary>v1126e #6 audit: the key a 「studyPct」 effect is stored under.</summary>
        internal string StudyKeyForAudit(string id) => StudyKey(id);
#endif
    }
}
