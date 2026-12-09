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
            return TalentsOf(memberId).Where(id => id != excludeTalentId).Distinct()
                .SelectMany(id => TalentRules.Option(id)?.modifiers ?? Array.Empty<GameEffect>())
                .Where(e => e != null && e.key == key && (hero || !e.heroOnly))
                .Sum(e => e.value);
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
            return parts.Count == 0 ? null : "百分比天賦總計／上限（固定數值無上限）：" + string.Join("・", parts);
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
                float add = option.modifiers.Where(e => e != null && e.key == key && (hero || !e.heroOnly)).Sum(e => e.value);
                if (add <= 0f) continue;
                var contributors = new List<string>();
                float cur = 0f;
                foreach (string oid in ownedIds)
                {
                    var o = TalentRules.Option(oid);
                    float v = o?.modifiers?.Where(e => e != null && e.key == key && (hero || !e.heroOnly)).Sum(e => e.value) ?? 0f;
                    if (v > 0f)
                    {
                        cur += v;
                        contributors.Add($"{o.name} {v:0.#}{(pct ? "%" : "")}");
                    }
                }
                if (cur + add > cap + 0.01f)
                {
                    float over = cur + add - cap;
                    string u = pct ? "%" : "";
                    string src = contributors.Count > 0 ? $"［{string.Join("＋", contributors)}］" : "";
                    warnings.Add($"{label}上限 {cap:0.#}{u}（現有 {cur:0.#}{u}{src}＋新悟 {add:0.#}{u}＝{cur + add:0.#}{u}，超出 {over:0.#}{u} 不疊加）");
                }
            }
            return warnings.Count == 0 ? null : "⚠ 疊加上限提醒：" + string.Join("；", warnings);
        }
    }
}
