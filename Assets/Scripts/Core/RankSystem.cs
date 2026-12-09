using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable] public sealed class SkillLine { public string id, rank, cap; public float progress, capProgress; }
    [Serializable] internal sealed class RankTier { public string id, color; public float statMul; }
    [Serializable] internal sealed class RankCatalog
    {
        public RankTier[] tiers;
        public Breakthrough[] breakthroughs;
        public ProtagonistPath protagonistPath;
    }
    [Serializable] internal sealed class Breakthrough
    {
        public string id, name, type, target, requirement, desc;
        /// <summary>v1124 C14: the martial art (martial_arts.json id) this breakthrough teaches.</summary>
        public string art;
        /// <summary>
        /// v1129 T40: when set, the breakthrough teaches one art drawn uniformly at random (game RNG) from this pool
        /// instead of always <see cref="art"/>; arts the recipient already knows are skipped.
        /// </summary>
        public string[] artPool;
        public int capDelta, effectiveRankDelta;
        public float chance;
        public bool oneTime;
    }
    [Serializable] internal sealed class ProtagonistPath
    {
        public string defaultRank, defaultCap;
        public FocusStep[] martialFocusSteps;
    }
    [Serializable] internal sealed class FocusStep { public string breakthrough, condition; }
    [Serializable] internal sealed class SkillCategory { public string id, name, family; }

    public static class RankSystem
    {
        private static readonly string[] Tiers = { "E", "D", "C", "B", "A", "A+", "S", "SS", "SSS" };
        private static readonly string[] FallbackColors =
            { "#6a6a66", "#7a7568", "#7c776d", "#a37649", "#548461", "#4a918a", "#aa4234", "#db894e", "#e7bd64" };
        private static readonly float[] Multipliers = { .65f, .80f, 1f, 1.35f, 1.85f, 2.20f, 2.70f, 3.55f, 4.60f };
        private static readonly float[] HpMultipliers = { .75f, .88f, 1f, 1.28f, 1.68f, 1.95f, 2.35f, 3.00f, 3.80f };
        /// <summary>Primary sect art (劍) base tiers before any creation pick; every other line starts one tier lower.</summary>
        internal const string PrimaryRank = "C", PrimaryCap = "B", BaseRank = "D", BaseCap = "C";
        internal static string Top => Tiers[Tiers.Length - 1];
        internal static int Count => Tiers.Length;
        internal static readonly RankCatalog Catalog = M2Data.Load<RankCatalog>("ranks");
        internal static readonly SkillCategory[] Categories = M2Data.Load<SkillCatalog>("skills").categories
            ?? new[]
            {
                Category("fist", "拳掌"), Category("blade", "刀"), Category("sword", "劍"),
                Category("hidden", "暗器"), Category("qinggong", "輕功"), Category("neigong", "內功"),
                Category("polearm", "槍棍"), Category("music", "音律"),
                Category("medicine", "醫術", true), Category("alchemy", "煉丹製藥", true),
                Category("forging", "鍛造", true), Category("commerce", "經商", true),
                Category("farming", "耕作", true), Category("construction", "建築", true),
                Category("teaching", "教導", true)
            };

        private static SkillCategory Category(string id, string name, bool production = false) =>
            new() { id = id, name = name, family = production ? "production" : "combat" };

        // Saves from the 7-tier era may still hold "S+"; it was the tier just above S, now named SS.
        internal static int Index(string tier) => Math.Max(0, Array.IndexOf(Tiers, tier == "S+" ? "SS" : tier));
        internal static string At(int index) => Tiers[Mathf.Clamp(index, 0, Tiers.Length - 1)];
        public static string Format(string rank, string cap) => $"{At(Index(rank))} / {At(Index(cap))}";
        /// <summary>Tier order, or -1 for a missing/unknown tier (used for sorting intel).</summary>
        internal static int Order(string tier) => Array.IndexOf(Tiers, tier == "S+" ? "SS" : tier);
        /// <summary>Like <see cref="Format"/> but shows "?" for missing data instead of defaulting to C.</summary>
        internal static string FormatKnown(string rank, string cap) =>
            $"{(Order(rank) < 0 ? "?" : rank)} / {(Order(cap) < 0 ? "?" : cap)}";
        public static Color Color(string tier)
        {
            var configured = Catalog.tiers?.FirstOrDefault(entry => entry.id == tier)?.color;
            ColorUtility.TryParseHtmlString(configured ?? FallbackColors[Index(tier)], out var color);
            return color;
        }

        public static float Multiplier(string tier)
        {
            float value = Catalog.tiers?.FirstOrDefault(entry => entry.id == tier)?.statMul ?? 0;
            return value > 0 ? value : Multipliers[Index(tier)];
        }

        public static float HpMultiplier(string tier) => HpMultipliers[Index(tier)];

        internal static SkillLine[] ProtagonistSeed()
        {
            // v1128: protagonist's advantage — minimum rank C / cap B on every line (others start at D / C),
            // while keeping higher starting life skills (醫術、經商、教導 A / A+).
            var path = Catalog.protagonistPath;
            string startRank = path?.defaultRank ?? PrimaryRank;
            string startCap = path?.defaultCap ?? PrimaryCap;
            var lines = Seed(null, startRank, startCap, startCap, startRank);
            foreach (var line in lines.Where(line => line.id is "medicine" or "commerce" or "teaching"))
            {
                line.rank = "A";
                line.cap = "A+";
            }
            return lines;
        }

        internal static SkillLine[] Seed(SkillLine[] existing, string rank, string cap, string defaultCap,
            string defaultRank = null)
        {
            var primary = Categories.Any(entry => entry.id == "sword") ? "sword" :
                Categories.FirstOrDefault(entry => entry.family == "combat")?.id;
            bool quickSeed = existing == null || existing.Length == 0;
            return Categories.Select(category =>
            {
                var line = existing?.FirstOrDefault(entry => entry != null && entry.id == category.id);
                string current = line?.rank ?? (quickSeed && category.id == primary ? rank : null) ?? defaultRank;
                string ceiling = line?.cap ?? (quickSeed && category.id == primary ? cap : null) ?? defaultCap;
                return new SkillLine { id = category.id, rank = At(Math.Min(Index(current), Index(ceiling))),
                    cap = At(Index(ceiling)), progress = line?.progress ?? 0 };
            }).ToArray();
        }

        /// <summary>v1124 C12: the protagonist's chosen 主修 line, falling back to the strongest combat line.</summary>
        internal static SkillLine Major(SkillLine[] lines, string major) =>
            (IsCombat(major) ? Array.Find(lines ?? Array.Empty<SkillLine>(), line => line?.id == major) : null)
            ?? BestCombat(lines ?? Array.Empty<SkillLine>());

        internal static SkillLine BestCombat(SkillLine[] lines) =>
            lines.Where(line => IsCombat(line.id)).OrderByDescending(line => Index(line.rank))
                .ThenByDescending(line => Index(line.cap)).FirstOrDefault();

        internal static bool IsCombat(string id) => Categories.Any(category => category.id == id && category.family == "combat");

        internal const string CreationMaxRank = "A", CreationMaxCap = "A+", NormalMaxCap = "SS";

        internal static bool IsHighTierSkill(CreationOption art) =>
            art != null && !string.IsNullOrEmpty(art.category) && art.cost >= 3
            && Categories.Any(category => category.id == art.category);

        /// <summary>
        /// v1129 T40: only a 3-point <b>non-combat</b> (life / production) pick still starts mastered at Lv 10 with its
        /// skills.json effects applied at creation. A 3-point combat pick is still unique-1 (<see cref="IsHighTierSkill"/>)
        /// but starts at <see cref="SkillMastery.CreationStartLevel"/> and unlocks its effects at Lv 10 like 1/2-point skills.
        /// </summary>
        internal static bool StartsMastered(CreationOption art) => IsHighTierSkill(art) && !IsCombat(art.category);

        /// <summary>
        /// v1128: Martial rank is the true highest combat tier (plus weaponDelta); dual-line mastery now grants a
        /// combat stat bonus (<see cref="DualMasteryBonus"/>) instead of inflating the displayed tier for free.
        /// </summary>
        internal static string Martial(SkillLine[] lines, bool cap = false, int weaponDelta = 0)
        {
            var best = lines.Where(line => IsCombat(line.id)).Select(line => Index(cap ? line.cap : line.rank))
                .OrderByDescending(tier => tier).Take(2).ToArray();
            int tier = best.Length == 0 ? 0 : best[0];
            return At(tier + (cap ? 0 : weaponDelta));
        }

        /// <summary>v1128: dual-line combat synergy (+4%/+6%/+9%/+12% attack & qiPower when 2nd combat line >= A/A+/S/SS).</summary>
        internal static float DualMasteryBonus(SkillLine[] lines)
        {
            if (lines == null) return 0f;
            var best = lines.Where(line => line != null && IsCombat(line.id))
                .Select(line => Index(line.rank)).OrderByDescending(tier => tier).Take(2).ToArray();
            if (best.Length < 2) return 0f;
            int second = best[1];
            if (second >= Index("SS")) return 0.12f;
            if (second >= Index("S")) return 0.09f;
            if (second >= Index("A+")) return 0.06f;
            if (second >= Index("A")) return 0.04f;
            return 0f;
        }

        internal static int FlushProgress(SkillLine line)
        {
            if (line == null) return 0;
            int gained = 0;
            while (Index(line.rank) < Index(line.cap))
            {
                int need = BalanceV1126c.ProgressMaxFor(Index(line.rank));
                if (line.progress < need) break;
                line.progress -= need;
                line.rank = At(Index(line.rank) + 1);
                gained++;
            }
            return gained;
        }

        internal static void Shift(SkillLine line, int delta, bool cap)
        {
            if (line == null)
                return;
            if (cap)
                line.cap = At(Index(line.cap) + delta);
            line.rank = At(Math.Min(Index(line.cap), Index(line.rank) + (cap ? 0 : delta)));
            if (cap && delta > 0)
                FlushProgress(line);
        }

        /// <summary>
        /// Additive climb: the cap rises by <paramref name="capDelta"/> and the rank by <paramref name="rankDelta"/>;
        /// if the rank would pass the cap, the cap is carried up with it. Both clamp at the top tier (SSS).
        /// </summary>
        internal static void Raise(SkillLine line, int rankDelta, int capDelta)
        {
            if (line == null)
                return;
            int cap = Mathf.Clamp(Index(line.cap) + capDelta, 0, Tiers.Length - 1);
            int rank = Mathf.Clamp(Index(line.rank) + rankDelta, 0, Tiers.Length - 1);
            line.cap = At(Math.Max(cap, rank));
            line.rank = At(rank);
            if (capDelta > 0)
                FlushProgress(line);
        }

        /// <summary>v1151: steep life-skill cap curve (can reach SSS via practice alone, steep at high tiers).</summary>
        internal static int LifeCapProgressMaxFor(int capTier) => capTier switch
        {
            0 => 40,   // E -> D
            1 => 65,   // D -> C
            2 => 100,  // C -> B
            3 => 170,  // B -> A
            4 => 300,  // A -> A+
            5 => 550,  // A+ -> S
            6 => 1000, // S -> SS
            _ => 1800  // SS -> SSS
        };

        internal static float AddLifeCapProgress(SkillLine line, float amount)
        {
            if (line == null || amount <= 0f) return 0f;
            int maxCap = Tiers.Length - 1;
            float left = amount;
            while (left > 0f && Index(line.cap) < maxCap)
            {
                int needMax = LifeCapProgressMaxFor(Index(line.cap));
                float need = needMax - line.capProgress;
                if (left < need) { line.capProgress += left; return 0f; }
                left -= need;
                line.capProgress = 0f;
                line.cap = At(Index(line.cap) + 1);
            }
            return left;
        }

        /// <summary>v1129: progressive potential XP needed to raise a line's cap by 1 tier (harder at higher tiers).</summary>
        internal static int CapProgressMaxFor(int capTier) => capTier switch
        {
            0 => 40,   // E -> D
            1 => 60,   // D -> C
            2 => 90,   // C -> B
            3 => 150,  // B -> A
            4 => 240,  // A -> A+
            5 => 400,  // A+ -> S
            6 => 650,  // S -> SS
            _ => 1000  // SS -> SSS
        };

        /// <summary>v1129: potential XP contributed by learning a skill (replaces flat +1/+2 cap jumps).</summary>
        internal static int LearnCapXp(CreationOption art) => (art?.cost ?? 0) switch
        {
            >= 3 => 220,
            2 => 130,
            _ => 70
        };

        /// <summary>v1128: starting XP earned by a creation skill pick (replaces 1-point-per-tier instant jumps).</summary>
        internal static int LearnProgress(CreationOption art) => (art?.cost ?? 0) switch
        {
            >= 3 => 220,
            2 => 125,
            _ => 55
        };

        /// <summary>Legacy step count kept for compatibility; creation uses <see cref="LearnProgress"/>.</summary>
        internal static int LearnSteps(CreationOption art) => Mathf.Clamp(art?.cost ?? 0, 1, 3);

        internal static int LearnCap(CreationOption art) => Mathf.Clamp(art.capBonus, 0, art.cost >= 3 ? 2 : 1);

        /// <summary>Advances a line's potential cap gradually against <see cref="CapProgressMaxFor"/>; returns leftover cap XP past <paramref name="maxCap"/>.</summary>
        internal static float AddCapProgress(SkillLine line, float amount, int maxCap)
        {
            if (line == null || amount <= 0f) return 0f;
            float left = amount;
            bool rose = false;
            while (left > 0f && Index(line.cap) < maxCap)
            {
                int needMax = CapProgressMaxFor(Index(line.cap));
                float need = needMax - line.capProgress;
                if (left < need) { line.capProgress += left; left = 0f; break; }
                left -= need;
                line.capProgress = 0f;
                line.cap = At(Index(line.cap) + 1);
                rose = true;
            }
            if (rose) FlushProgress(line);
            return left;
        }

        internal readonly struct CreationOverflow
        {
            public readonly string LineId;
            public readonly int CapOverflow, RankOverflow;
            public int BonusProgress => CapOverflow * 120 + RankOverflow * 150;
            public int BonusStudyPct => CapOverflow * 10 + RankOverflow * 8;
            public CreationOverflow(string lineId, int capOverflow, int rankOverflow)
            { LineId = lineId; CapOverflow = capOverflow; RankOverflow = rankOverflow; }
        }

        internal static void Learn(SkillLine[] lines, CreationOption art, bool creation = false)
        {
            var line = Array.Find(lines, entry => entry.id == art.category);
            if (line == null) return;
            // v1129: gradual potential XP instead of flat +1/+2 cap jumps; ClampCreation measures any overflow past A+.
            int capLimit = Tiers.Length - 1;
            int rankLimit = creation ? Index(CreationMaxRank) : Tiers.Length - 1;
            AddCapProgress(line, LearnCapXp(art), capLimit);

            // Add starting XP and advance tiers smoothly against the tiered XP table.
            float left = LearnProgress(art);
            while (left > 0f && Index(line.rank) < Math.Min(Index(line.cap), rankLimit))
            {
                int needMax = BalanceV1126c.ProgressMaxFor(Index(line.rank));
                float need = needMax - line.progress;
                if (left < need) { line.progress += left; left = 0f; break; }
                left -= need;
                line.progress = 0f;
                line.rank = At(Index(line.rank) + 1);
            }
            if (left > 0f && Index(line.rank) >= Math.Min(Index(line.cap), rankLimit))
            {
                int needMax = BalanceV1126c.ProgressMaxFor(Index(line.rank));
                line.progress = Mathf.Min(needMax - 1f, line.progress + left);
            }
        }

        /// <summary>v1128: enforces the creation ceiling (cap <= A+, rank <= A) and compensates any overflow steps.</summary>
        internal static void ClampCreation(SkillLine[] lines) => ClampCreation(lines, out _);

        internal static void ClampCreation(SkillLine[] lines, out System.Collections.Generic.List<CreationOverflow> overflows)
        {
            overflows = new System.Collections.Generic.List<CreationOverflow>();
            if (lines == null) return;
            int maxCap = Index(CreationMaxCap), maxRank = Index(CreationMaxRank);
            foreach (var line in lines)
            {
                if (line == null) continue;
                int rawCap = Index(line.cap);
                int rawRank = Index(line.rank);
                int capOver = Math.Max(0, rawCap - maxCap);
                int rankOver = Math.Max(0, rawRank - maxRank);
                int cap = Math.Min(rawCap, maxCap);
                int rank = Math.Min(rawRank, Math.Min(cap, maxRank));
                line.cap = At(cap);
                line.rank = At(rank);
                if (capOver > 0 || rankOver > 0)
                {
                    var ov = new CreationOverflow(line.id, capOver, rankOver);
                    overflows.Add(ov);
                    int needMax = BalanceV1126c.ProgressMaxFor(rank);
                    line.progress = Mathf.Min(needMax - 1f, line.progress + ov.BonusProgress);
                }
                else if (rank >= cap)
                {
                    line.progress = 0f;
                }
            }
        }
    }
}
