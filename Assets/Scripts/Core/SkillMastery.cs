using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 10-level skill mastery system:
    /// - Every learned skill has levels 1–10 (creation 1/2-pt skills and the unique 3-pt combat skill start at Lv 3; a 3-pt life skill starts at Lv 10).
    /// - Every level grants immediate flat/percentage stat bonuses (outer/inner attack, HP, Qi, speed, defense, crit, hit, dodge, or life yield).
    /// - Full attribute/sect rewards in skills.json unlock ONLY upon reaching Level 10 (mastery).
    /// </summary>
    internal static class SkillMastery
    {
        internal const int MaxLevel = 10;
        internal const int CreationStartLevel = 3;

        private static Dictionary<string, CreationOption> skillCatalog;

        internal static Dictionary<string, CreationOption> Skills => skillCatalog ??=
            (M2Data.Load<SkillCatalog>("skills")?.skills ?? Array.Empty<CreationOption>())
            .Where(s => s != null && !string.IsNullOrEmpty(s.id))
            .GroupBy(s => s.id).ToDictionary(g => g.Key, g => g.First());

        internal static CreationOption Find(string id) =>
            !string.IsNullOrEmpty(id) && Skills.TryGetValue(id, out var opt) ? opt : null;

        internal static int StartingLevel(CreationOption opt) =>
            RankSystem.StartsMastered(opt) ? MaxLevel : CreationStartLevel;

        internal static int XpForNextLevel(int level, int cost = 1)
        {
            int lv = Mathf.Max(0, level - 1);
            return cost >= 3 ? 90 + lv * 40 : cost == 2 ? 65 + lv * 30 : 45 + lv * 20;
        }

        internal static SkillProgress[] InitCreationLevels(IEnumerable<string> skillIds)
        {
            var list = new List<SkillProgress>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in skillIds ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                var opt = Find(id);
                int lv = opt != null ? StartingLevel(opt) : CreationStartLevel;
                list.Add(new SkillProgress { id = id, level = lv, xp = 0f, mastered = lv >= MaxLevel });
            }
            return list.ToArray();
        }

        internal static int LevelOf(IEnumerable<SkillProgress> levels, string id)
        {
            if (levels != null)
            {
                foreach (var entry in levels)
                    if (entry != null && entry.id == id) return Mathf.Clamp(entry.level, 1, MaxLevel);
            }
            var opt = Find(id);
            return opt != null ? StartingLevel(opt) : CreationStartLevel;
        }

        private static int? StoredLevel(IEnumerable<SkillProgress> levels, string id) =>
            levels?.FirstOrDefault(entry => entry != null && entry.id == id) is { } entry
                ? Mathf.Clamp(entry.level, 1, MaxLevel) : (int?)null;

        internal readonly struct Bonus
        {
            public readonly float AttackPct, QiPowerPct;
            public readonly int FlatAttack, FlatQiPower, FlatHp, FlatQi, FlatOuterDef, FlatInnerDef, Speed, QiRegen;
            public readonly float Dodge, Hit, Crit;

            public Bonus(float attackPct, float qiPowerPct, int flatAttack, int flatQiPower, int flatHp, int flatQi,
                int flatOuterDef, int flatInnerDef, int speed, int qiRegen, float dodge, float hit, float crit)
            {
                AttackPct = attackPct; QiPowerPct = qiPowerPct;
                FlatAttack = flatAttack; FlatQiPower = flatQiPower; FlatHp = flatHp; FlatQi = flatQi;
                FlatOuterDef = flatOuterDef; FlatInnerDef = flatInnerDef;
                Speed = speed; QiRegen = qiRegen; Dodge = dodge; Hit = hit; Crit = crit;
            }
        }

        private static int TierWeight(int cost) => cost >= 3 ? 3 : cost == 2 ? 2 : 1;

        private static int ArtWeight(MartialArt art)
        {
            int idx = RankSystem.Index(art?.tier);
            return idx >= RankSystem.Index("S") ? 3 : idx >= RankSystem.Index("A") ? 2 : 1;
        }

        /// <summary>Computes cumulative passive bonuses from all learned skills (scaled by level 1–10), manuals, and dual-line mastery.</summary>
        internal static Bonus Compute(SkillLine[] lines, IEnumerable<string> skillIds,
            IEnumerable<string> artIds = null, IEnumerable<SkillProgress> skillLevels = null)
        {
            float flatAtk = 0f, flatQiPow = 0f, flatHp = 0f, flatQi = 0f, flatODef = 0f, flatIDef = 0f, speed = 0f;
            int qiRegen = 0;
            float dodge = 0f, hit = 0f, crit = 0f;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in skillIds ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                if (Skills.TryGetValue(id, out var opt))
                {
                    int lv = LevelOf(skillLevels, id);
                    Accumulate(opt.category, TierWeight(opt.cost), lv);
                }
            }
            foreach (string id in artIds ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                var art = MartialArts.Find(id);
                // Arts learned in play count as mastered; a levelled art (青梅竹馬 starting kit) uses its stored level.
                if (art != null && art.Combat)
                    Accumulate(art.category, ArtWeight(art), StoredLevel(skillLevels, id) ?? MaxLevel);
            }

            float dual = RankSystem.DualMasteryBonus(lines);
            return new Bonus(
                dual, dual,
                Mathf.Min(Mathf.RoundToInt(flatAtk), 90),
                Mathf.Min(Mathf.RoundToInt(flatQiPow), 90),
                Mathf.Min(Mathf.RoundToInt(flatHp), 360),
                Mathf.Min(Mathf.RoundToInt(flatQi), 260),
                Mathf.Min(Mathf.RoundToInt(flatODef), 40),
                Mathf.Min(Mathf.RoundToInt(flatIDef), 40),
                Mathf.Min(Mathf.RoundToInt(speed), 30),
                Mathf.Min(qiRegen, 6),
                Mathf.Min(dodge, 0.14f),
                Mathf.Min(hit, 0.16f),
                Mathf.Min(crit, 0.16f));

            void Accumulate(string category, int w, int lv)
            {
                switch (category)
                {
                    case "sword":
                        flatAtk += (w == 3 ? 3f : w == 2 ? 2f : 1f) * lv;
                        crit += (w == 3 ? 0.005f : w == 2 ? 0.003f : 0.002f) * lv;
                        break;
                    case "blade":
                        flatAtk += (w == 3 ? 4f : w == 2 ? 3f : 2f) * lv;
                        flatODef += (w == 3 ? 1.5f : w == 2 ? 1.0f : 0.5f) * lv;
                        break;
                    case "fist":
                        flatHp += (w == 3 ? 14f : w == 2 ? 9f : 5f) * lv;
                        flatODef += (w == 3 ? 2.0f : w == 2 ? 1.5f : 1.0f) * lv;
                        break;
                    case "polearm":
                        flatAtk += (w == 3 ? 3f : w == 2 ? 2f : 1f) * lv;
                        speed += (w == 3 ? 1.2f : w == 2 ? 0.8f : 0.5f) * lv;
                        hit += (w == 3 ? 0.005f : w == 2 ? 0.003f : 0.002f) * lv;
                        break;
                    case "hidden":
                        hit += (w == 3 ? 0.008f : w == 2 ? 0.005f : 0.003f) * lv;
                        crit += (w == 3 ? 0.005f : w == 2 ? 0.003f : 0.002f) * lv;
                        speed += (w == 3 ? 1.0f : w == 2 ? 0.7f : 0.4f) * lv;
                        break;
                    case "neigong":
                    case "music":
                        flatQiPow += (w == 3 ? 3f : w == 2 ? 2f : 1f) * lv;
                        flatQi += (w == 3 ? 11f : w == 2 ? 7f : 4f) * lv;
                        flatIDef += (w == 3 ? 1.5f : w == 2 ? 1.0f : 0.5f) * lv;
                        if (lv >= MaxLevel && w >= 2) qiRegen += w >= 3 ? 2 : 1;
                        break;
                    case "qinggong":
                        speed += (w == 3 ? 1.5f : w == 2 ? 1.0f : 0.6f) * lv;
                        dodge += (w == 3 ? 0.005f : w == 2 ? 0.003f : 0.002f) * lv;
                        break;
                }
            }
        }

        /// <summary>Cumulative life-skill production multiplier bonus from leveled production skills in <paramref name="category"/>.</summary>
        internal static float ProductionBonus(string category, IEnumerable<string> skillIds, IEnumerable<SkillProgress> skillLevels)
        {
            if (string.IsNullOrEmpty(category)) return 0f;
            float pct = 0f;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in skillIds ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(id) || !seen.Add(id)) continue;
                var opt = Find(id);
                if (opt == null || opt.cost <= 0 || opt.category != category) continue;
                int w = TierWeight(opt.cost);
                int lv = LevelOf(skillLevels, id);
                pct += (w == 3 ? 0.025f : w == 2 ? 0.015f : 0.010f) * lv;
            }
            return Mathf.Min(pct, 0.40f);
        }

        internal static DerivedStats Apply(DerivedStats raw, SkillLine[] lines,
            IEnumerable<string> skillIds, IEnumerable<string> artIds = null, IEnumerable<SkillProgress> skillLevels = null)
        {
            var b = Compute(lines, skillIds, artIds, skillLevels);
            return new DerivedStats(
                Mathf.RoundToInt(raw.Attack * (1f + b.AttackPct)) + b.FlatAttack,
                raw.Speed + b.Speed,
                raw.MaxHp + b.FlatHp,
                raw.MaxQi + b.FlatQi,
                Mathf.RoundToInt(raw.QiPower * (1f + b.QiPowerPct)) + b.FlatQiPower,
                Mathf.Clamp(raw.Dodge + b.Dodge, 0f, 0.75f),
                raw.Fortune, raw.Study,
                raw.Hit + b.Hit,
                Mathf.Clamp(raw.Crit + b.Crit, 0.02f, 0.60f),
                raw.QiRegen + b.QiRegen,
                raw.OuterDefense + b.FlatOuterDef,
                raw.InnerDefense + b.FlatInnerDef,
                raw.Insight);
        }

        /// <summary>Compact per-level bonus description shown on each creation skill card.</summary>
        internal static string DescribePerLevel(CreationOption opt)
        {
            if (opt == null || string.IsNullOrEmpty(opt.category)) return "";
            int w = TierWeight(opt.cost);
            return opt.category switch
            {
                "sword" => $"每級外功 +{(w == 3 ? 3 : w == 2 ? 2 : 1)}・暴擊 +{(w == 3 ? "0.5" : w == 2 ? "0.3" : "0.2")}%",
                "blade" => $"每級外功 +{(w == 3 ? 4 : w == 2 ? 3 : 2)}・外防 +{(w == 3 ? "1.5" : w == 2 ? "1" : "0.5")}",
                "fist" => $"每級氣血 +{(w == 3 ? 14 : w == 2 ? 9 : 5)}・外防 +{(w == 3 ? "2" : w == 2 ? "1.5" : "1")}",
                "polearm" => $"每級外功 +{(w == 3 ? 3 : w == 2 ? 2 : 1)}・先手 +{(w == 3 ? "1.2" : w == 2 ? "0.8" : "0.5")}・命中 +{(w == 3 ? "0.5" : w == 2 ? "0.3" : "0.2")}%",
                "hidden" => $"每級命中 +{(w == 3 ? "0.8" : w == 2 ? "0.5" : "0.3")}%・暴擊 +{(w == 3 ? "0.5" : w == 2 ? "0.3" : "0.2")}%・先手 +{(w == 3 ? "1" : w == 2 ? "0.7" : "0.4")}",
                "neigong" or "music" => $"每級內功 +{(w == 3 ? 3 : w == 2 ? 2 : 1)}・內力 +{(w == 3 ? 11 : w == 2 ? 7 : 4)}・內防 +{(w == 3 ? "1.5" : w == 2 ? "1" : "0.5")}" + (w >= 2 ? $"（滿級回氣 +{(w >= 3 ? 2 : 1)}）" : ""),
                "qinggong" => $"每級先手 +{(w == 3 ? "1.5" : w == 2 ? "1" : "0.6")}・閃避 +{(w == 3 ? "0.5" : w == 2 ? "0.3" : "0.2")}%",
                _ => $"每級{EffectText.LineName(opt.category)}效率 +{(w == 3 ? "2.5" : w == 2 ? "1.5" : "1")}%"
            };
        }

        internal static string DescribeOption(CreationOption opt) => DescribePerLevel(opt);
    }
}
