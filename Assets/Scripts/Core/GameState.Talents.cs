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

        /// <summary>
        /// v1168 (裕傑 12/10 「同類取最大」): the talents' combined value for one modifier key. Several talents with the same
        /// key no longer add up — only the largest positive one counts; negative values (none authored yet) keep adding.
        /// The existing cap still applies. Named Sum for its many callers.
        /// </summary>
        internal static float Sum(IEnumerable<string> ids, string key, float cap, bool hero) => Mathf.Min(cap,
            Combine(ids.Distinct().Select(id => Value(Option(id), key, hero))));

        /// <summary>One talent's own value for a modifier key (its modifiers with that key added together).</summary>
        internal static float Value(CreationOption option, string key, bool hero) =>
            (option?.modifiers ?? Array.Empty<GameEffect>())
                .Where(effect => effect != null && effect.key == key && (hero || !effect.heroOnly)).Sum(effect => effect.value);

        /// <summary>Same-key talents: the largest positive value plus every negative value (v1168).</summary>
        internal static float Combine(IEnumerable<float> values)
        {
            float best = 0f, negative = 0f;
            foreach (float value in values)
            {
                if (value > best) best = value;
                else if (value < 0f) negative += value;
            }
            return best + negative;
        }

        internal static readonly string[] Innate = { "late_bloomer", "perfect_recall", "handy_builder" };

        private static readonly Dictionary<string, string[]> Signature = new()
        {
            ["master"] = new[] { "diamond_body", "patient_teacher" },
            ["uncle_schemer"] = new[] { "keen_eye", "broad_qi" },
            ["lin"] = new[] { "heavy_force", "iron_shirt" },
            ["xu"] = new[] { "patient_teacher", "trade_skill" },
            ["friend_m"] = new[] { "double_duty", "jianchi", "chuandao", "sure_promise", "travel_light" },
            ["friend_f"] = new[] { "double_duty", "feizhen", "lingxu", "yixin", "travel_light" },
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

        internal float UncappedTalentValue(string id, string key) => TalentRules.Sum(TalentsOf(id), key, float.MaxValue, id == HeroId);

        internal BattleCombatant ApplyBattleTalents(string id, BattleCombatant unit)
        {
            float attackBonus = UncappedTalentValue(id, "attack");
            float attackMultiplier = 1 + TalentValue(id, "attackPct", 80) / 100f;
            unit.attack = Mathf.RoundToInt((unit.attack + attackBonus) * attackMultiplier);
            if (unit.internalAttack > 0)
                unit.internalAttack = Mathf.RoundToInt((unit.internalAttack + attackBonus) * attackMultiplier);
            unit.speed = Mathf.RoundToInt((unit.speed + UncappedTalentValue(id, "speed")) *
                (1 + TalentValue(id, "speedPct", 80) / 100f));
            unit.hp = unit.maxHp += Mathf.RoundToInt(UncappedTalentValue(id, "hp"));
            unit.qi = unit.maxQi = Mathf.RoundToInt(unit.maxQi * (1 + TalentValue(id, "qiPct", 100) / 100f));
            // v1126e #1: 「防禦」 talents raise 外防 and 內防 alike; 外防／內防 keys raise one side.
            int defense = Mathf.RoundToInt(UncappedTalentValue(id, "defense"));
            unit.outerDefense += defense + Mathf.RoundToInt(UncappedTalentValue(id, "outerDefense"));
            unit.innerDefense += defense + Mathf.RoundToInt(UncappedTalentValue(id, "innerDefense"));
            unit.dodge += TalentValue(id, "dodge", 55) / 100f;
            unit.talentHit = TalentValue(id, "hit", 60) / 100f;
            unit.talentCrit = TalentValue(id, "crit", 75) / 100f;
            unit.talentCritDmg = TalentValue(id, "critDmg", 200) / 100f;
            unit.talentReduction = TalentValue(id, "reduction", 60) / 100f;
            unit.talentBasicAttack = Mathf.RoundToInt(UncappedTalentValue(id, "basicAttack"));
            unit.qiRegen += Mathf.RoundToInt(UncappedTalentValue(id, "qiRegen"));
            return unit;
        }

        internal static readonly (string key, string label, float cap, bool pct)[] BattleModifierCaps =
        {
            ("attackPct", "攻擊%", 80f, true),
            ("speedPct", "先手%", 80f, true),
            ("qiPct", "內力上限%", 100f, true),
            ("dodge", "閃避", 55f, true),
            ("hit", "命中", 60f, true),
            ("crit", "暴擊率", 75f, true),
            ("critDmg", "暴擊傷害", 200f, true),
            ("reduction", "減傷", 60f, true)
        };

        internal float RawBattleTalentValue(string memberId, string key, string excludeTalentId = null)
        {
            bool hero = memberId == HeroId;
            return TalentRules.Combine(TalentsOf(memberId).Where(id => id != excludeTalentId).Distinct()
                .Select(id => TalentRules.Value(TalentRules.Option(id), key, hero)));
        }

        internal string BattleTalentCapSummary(string memberId)
        {
            var parts = new List<string>();
            foreach (var (key, label, cap, pct) in BattleModifierCaps)
            {
                float raw = RawBattleTalentValue(memberId, key);
                if (raw <= 0f) continue;
                string unit = pct ? "%" : "";
                string full = raw >= cap ? "【已滿】" : "";
                parts.Add($"{label} {Mathf.Min(raw, cap):0.#}{unit}／{cap:0.#}{unit}{full}");
            }
            return parts.Count == 0 ? null : "百分比天賦（同類取最大）／上限（固定數值無上限）：" + string.Join("・", parts);
        }

        internal string TalentOverflowWarning(string memberId, string candidateId, string replacedId = null)
        {
            var option = TalentRules.Option(candidateId);
            if (option?.modifiers == null || option.modifiers.Length == 0) return null;
            bool hero = memberId == HeroId;
            var ownedIds = TalentsOf(memberId).Where(id => id != replacedId).Distinct().ToArray();
            var warnings = new List<string>();
            foreach (var (key, label, cap, pct) in BattleModifierCaps)
            {
                float add = TalentRules.Value(option, key, hero);
                if (add <= 0f) continue;
                string u = pct ? "%" : "";
                // v1168: same-key talents take the largest value, they never add up.
                var best = ownedIds.Select(TalentRules.Option).Where(o => o != null)
                    .Select(o => (o.name, v: TalentRules.Value(o, key, hero))).Where(e => e.v > 0f)
                    .OrderByDescending(e => e.v).FirstOrDefault();
                if (best.v >= add - 0.01f)
                    warnings.Add($"{label}已有 {best.v:0.#}{u}（{best.name}），新悟 {add:0.#}{u} 不疊加");
                else if (add > cap + 0.01f)
                    warnings.Add($"{label}上限 {cap:0.#}{u}（新悟 {add:0.#}{u}，超出 {add - cap:0.#}{u} 不計）");
            }
            return warnings.Count == 0 ? null : "⚠ 同類天賦只取最大：" + string.Join("；", warnings);
        }
    }
}
