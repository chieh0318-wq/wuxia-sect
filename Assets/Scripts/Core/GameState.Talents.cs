using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    internal static class TalentRules
    {
        private static readonly Dictionary<string, CreationOption> Options =
            (M2Data.Load<TalentCatalog>("talents").talents ?? Array.Empty<CreationOption>())
            .Where(option => option != null).ToDictionary(option => option.id);

        internal static IEnumerable<CreationOption> All => Options.Values;

        internal static bool CreationTalent(CreationOption option) =>
            option != null && !Innate.Contains(option.id) && option.legendClass != "laterOnly";

        internal static CreationOption Option(string id) =>
            !string.IsNullOrEmpty(id) && Options.TryGetValue(id, out var option) ? option : null;

        /// <summary>Checks exclusive groups and optionally the one-legend creation rule.</summary>
        internal static bool Compatible(string id, IEnumerable<string> owned, bool oneLegend = true, bool hero = true)
        {
            var option = Option(id);
            return option == null || Compatible(option, (owned ?? Array.Empty<string>()).Where(other => other != id)
                .Select(Option).Where(other => other != null), oneLegend, hero);
        }

        internal static bool Compatible(CreationOption option, IEnumerable<CreationOption> selected, bool oneLegend = true, bool hero = true) =>
            !selected.Any(previous =>
                (oneLegend && option.rarity == "legendary" && previous.rarity == "legendary") ||
                (!string.IsNullOrEmpty(option.exclusive) && option.exclusive == previous.exclusive) ||
                (hero && !string.IsNullOrEmpty(option.heroExclusive) && option.heroExclusive == previous.heroExclusive));

        internal static float Sum(IEnumerable<string> ids, string key, float cap, bool hero) => Mathf.Min(cap,
            ids.Distinct().SelectMany(id => Options.TryGetValue(id, out var option) ?
                option.modifiers ?? Array.Empty<GameEffect>() : Array.Empty<GameEffect>())
                .Where(effect => effect.key == key && (hero || !effect.heroOnly)).Sum(effect => effect.value));

        internal static readonly string[] Innate = { "late_bloomer", "perfect_recall", "handy_builder" };

        private static readonly Dictionary<string, string[]> Signature = new()
        {
            ["master"] = new[] { "diamond_body", "patient_teacher" },
            ["uncle_schemer"] = new[] { "keen_eye", "broad_qi" },
            ["lin"] = new[] { "heavy_force", "iron_shirt" },
            ["xu"] = new[] { "patient_teacher", "trade_skill" },
            ["friend_m"] = new[] { "needle_gap", "sure_promise", "travel_light" },
            ["friend_f"] = new[] { "needle_gap", "sure_promise", "travel_light" },
            ["luo"] = new[] { "swift_feet", "inspect_iron" },
            ["du"] = new[] { "stone_body", "handy_builder" },
            ["han"] = new[] { "weighted_strike", "read_harvest" },
            ["kang"] = new[] { "trade_skill" },
            ["pei"] = new[] { "keen_eye" },
            ["shen"] = new[] { "side_step" },
            ["song"] = new[] { "broad_qi" },
            ["wei"] = new[] { "brute_force" },
            ["cui"] = new[] { "sure_promise" },
            ["qiao"] = new[] { "pure_forge" }
        };

        private static readonly string[] Temperaments = { "keen_eye", "side_step", "swift_feet",
            "stone_body", "weighted_strike", "heavy_force", "wind_speed", "needle_gap", "iron_shirt", "broad_qi" };

        internal static string[] Fixed(string id)
        {
            if (string.IsNullOrEmpty(id) || id.StartsWith("recruit_", StringComparison.Ordinal))
                return Array.Empty<string>();
            if (Signature.TryGetValue(id, out string[] talents)) return talents;
            uint index = 0;
            foreach (char letter in id) index = unchecked(index * 31 + letter);
            return new[] { Temperaments[index % Temperaments.Length] };
        }
    }

    public sealed partial class GameState
    {
        internal string[] TalentsOf(string id)
        {
            if (id == HeroId)
                return (Protagonist.talents ?? Array.Empty<string>())
                    .Concat(TalentRules.Innate).Distinct().ToArray();
            var acquired = Disciples.Find(member => member.id == id)?.talents ?? Array.Empty<string>();
            return acquired.Concat(TalentRules.Fixed(id)).Distinct().ToArray();
        }

        internal float TalentValue(string id, string key, float cap) => TalentRules.Sum(TalentsOf(id), key, cap, id == HeroId);

        internal BattleCombatant ApplyBattleTalents(string id, BattleCombatant unit)
        {
            float attackBonus = TalentValue(id, "attack", 12);
            float attackMultiplier = 1 + TalentValue(id, "attackPct", 20) / 100f;
            unit.attack = Mathf.RoundToInt((unit.attack + attackBonus) * attackMultiplier);
            if (unit.internalAttack > 0)
                unit.internalAttack = Mathf.RoundToInt((unit.internalAttack + attackBonus) * attackMultiplier);
            unit.speed = Mathf.RoundToInt((unit.speed + TalentValue(id, "speed", 8)) *
                (1 + TalentValue(id, "speedPct", 20) / 100f));
            unit.hp = unit.maxHp += Mathf.RoundToInt(TalentValue(id, "hp", 40));
            unit.qi = unit.maxQi = Mathf.RoundToInt(unit.maxQi * (1 + TalentValue(id, "qiPct", 20) / 100f));
            // v1126e #1: 「防禦」 talents raise 外防 and 內防 alike; 外防／內防 keys raise one side.
            int defense = Mathf.RoundToInt(TalentValue(id, "defense", 10));
            unit.outerDefense += defense + Mathf.RoundToInt(TalentValue(id, "outerDefense", 10));
            unit.innerDefense += defense + Mathf.RoundToInt(TalentValue(id, "innerDefense", 10));
            unit.dodge += TalentValue(id, "dodge", 12) / 100f;
            unit.talentHit = TalentValue(id, "hit", 12) / 100f;
            unit.talentCrit = TalentValue(id, "crit", 12) / 100f;
            unit.talentReduction = TalentValue(id, "reduction", 20) / 100f;
            unit.talentBasicAttack = Mathf.RoundToInt(TalentValue(id, "basicAttack", 12));
            return unit;
        }
    }
}
