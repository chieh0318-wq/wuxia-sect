using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 Skill-Book 4-Move Progression (Lv 1 / Lv 4 / Lv 7 / Lv 10):
    /// - Every martial/medicine/music skill unlocks up to 4 moves at Lv 1, 4, 7, and 10.
    /// - Earlier moves grow stronger with skill level (+6% power/heal per level).
    /// - Designated Lv 7/10 moves evolve from single-target into full AoE (all = true),
    ///   and medicine/neigong/music provide single &amp; party-wide heals and buffs.
    /// </summary>
    internal static class SkillMoveCatalog
    {
        internal readonly struct TierMoveDef
        {
            public readonly int unlockLv;
            public readonly string suffix, label, element, status;
            public readonly int qi, restoreQi, heal;
            public readonly float power;
            public readonly bool all, allyTarget, inner;
            public readonly int evolveAllAtLv;

            public TierMoveDef(int unlockLv, string suffix, string label, float power, int qi, string element,
                string status = "", bool all = false, bool allyTarget = false, int heal = 0, int restoreQi = 0,
                bool inner = false, int evolveAllAtLv = 0)
            {
                this.unlockLv = unlockLv; this.suffix = suffix; this.label = label;
                this.power = power; this.qi = qi; this.element = element; this.status = status;
                this.all = all; this.allyTarget = allyTarget; this.heal = heal;
                this.restoreQi = restoreQi; this.inner = inner; this.evolveAllAtLv = evolveAllAtLv;
            }
        }

        private static readonly Dictionary<string, TierMoveDef[]> CategoryMoves = new()
        {
            ["sword"] = new[]
            {
                new TierMoveDef(1,  "lv1",  "清風刺",   1.18f, 10, "木", evolveAllAtLv: 7),
                new TierMoveDef(4,  "lv4",  "劍陣齊鳴", 0f,    14, "金", status: "focus", all: true, allyTarget: true),
                new TierMoveDef(7,  "lv7",  "萬劍歸流", 1.35f, 22, "水", all: true),
                new TierMoveDef(10, "lv10", "崤山斷嶽劍", 1.85f, 30, "金", status: "shatter", all: true)
            },
            ["blade"] = new[]
            {
                new TierMoveDef(1,  "lv1",  "斷水斬",   1.22f, 10, "水", evolveAllAtLv: 7),
                new TierMoveDef(4,  "lv4",  "裂甲狂刀", 1.38f, 16, "金", status: "shatter"),
                new TierMoveDef(7,  "lv7",  "橫掃千軍", 1.40f, 24, "火", all: true),
                new TierMoveDef(10, "lv10", "血戰八方斬", 1.90f, 32, "火", status: "bleed", all: true)
            },
            ["fist"] = new[]
            {
                new TierMoveDef(1,  "lv1",  "開碑勁",   1.20f, 10, "土", evolveAllAtLv: 8),
                new TierMoveDef(4,  "lv4",  "金鐘護體陣", 0f,   14, "金", status: "guard", all: true, allyTarget: true),
                new TierMoveDef(7,  "lv7",  "震山羅漢印", 1.35f, 22, "土", status: "stun", all: true),
                new TierMoveDef(10, "lv10", "般若降魔掌", 1.85f, 30, "火", all: true)
            },
            ["polearm"] = new[]
            {
                new TierMoveDef(1,  "lv1",  "回馬挑槍", 1.20f, 10, "木", evolveAllAtLv: 7),
                new TierMoveDef(4,  "lv4",  "長槍列陣", 0f,    14, "土", status: "guard", all: true, allyTarget: true),
                new TierMoveDef(7,  "lv7",  "梨花暴雨槍", 1.38f, 22, "水", all: true),
                new TierMoveDef(10, "lv10", "破陣霸王槊", 1.88f, 30, "金", status: "shatter", all: true)
            },
            ["hidden"] = new[]
            {
                new TierMoveDef(1,  "lv1",  "追星飛鏢", 1.15f, 8,  "金", status: "poison", evolveAllAtLv: 7),
                new TierMoveDef(4,  "lv4",  "透骨銀針", 1.30f, 14, "水", status: "seal"),
                new TierMoveDef(7,  "lv7",  "漫天花雨", 1.32f, 20, "木", status: "poison", all: true),
                new TierMoveDef(10, "lv10", "暴雨梨花劫", 1.78f, 28, "火", status: "bleed", all: true)
            },
            ["qinggong"] = new[]
            {
                new TierMoveDef(1,  "lv1",  "掠影點穴", 1.12f, 8,  "木"),
                new TierMoveDef(4,  "lv4",  "疾風步韻", 0f,    12, "木", status: "haste", all: true, allyTarget: true),
                new TierMoveDef(7,  "lv7",  "殘影連環襲", 1.32f, 20, "火", all: true),
                new TierMoveDef(10, "lv10", "凌虛無影斬", 1.75f, 26, "金", all: true)
            },
            ["neigong"] = new[]
            {
                // v1129 T40: 內功 hits harder than 音律 at every offensive rank and inflicts 內傷 (all stats down, no tick).
                new TierMoveDef(1,  "lv1",  "丹田掌風", 1.25f, 10, "土", inner: true, evolveAllAtLv: 7),
                new TierMoveDef(4,  "lv4",  "周天行氣", 0f,    12, "水", heal: 35, restoreQi: 14, all: true, allyTarget: true, inner: true),
                new TierMoveDef(7,  "lv7",  "紫氣東來", 1.52f, 24, "火", status: "wound", all: true, inner: true),
                new TierMoveDef(10, "lv10", "玄元歸一震", 2.05f, 32, "金", status: "wound", all: true, inner: true)
            },
            ["medicine"] = new[]
            {
                new TierMoveDef(1,  "lv1",  "金創急救", 0f,    10, "水", heal: 55, allyTarget: true, inner: true),
                new TierMoveDef(4,  "lv4",  "回春妙手", 0f,    16, "水", heal: 85, status: "guard", allyTarget: true, inner: true),
                new TierMoveDef(7,  "lv7",  "甘霖普濟", 0f,    22, "水", heal: 70, all: true, allyTarget: true, inner: true),
                new TierMoveDef(10, "lv10", "千金續命陣", 0f,  28, "水", heal: 115, restoreQi: 12, status: "guard", all: true, allyTarget: true, inner: true)
            },
            ["music"] = new[]
            {
                // v1129 T40: 音律 trades power for wider status coverage — 五音配五行 (角木/宮土/羽水/商金).
                new TierMoveDef(1,  "lv1",  "清角破音", 1.15f, 10, "木", status: "confuse", inner: true, evolveAllAtLv: 7),
                new TierMoveDef(4,  "lv4",  "清心普善咒", 0f,  14, "土", heal: 42, restoreQi: 16, status: "focus", all: true, allyTarget: true, inner: true),
                new TierMoveDef(7,  "lv7",  "碧海潮生曲", 1.34f, 22, "水", status: "madness", all: true, inner: true),
                new TierMoveDef(10, "lv10", "廣陵絕響", 1.78f, 30, "金", status: "shatter", all: true, inner: true)
            }
        };

        internal static IReadOnlyList<TierMoveDef> MovesFor(string category) =>
            CategoryMoves.TryGetValue(category, out var moves) ? moves : Array.Empty<TierMoveDef>();

        internal static int LevelFromRank(string rank)
        {
            int index = RankSystem.Index(rank);
            return index < 1 ? 0 : Mathf.Clamp(index * 2 - 1, 1, SkillMastery.MaxLevel);
        }

        internal static bool IsInstrumentName(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) return false;
            return weaponName.Contains("琴") || weaponName.Contains("笛") || weaponName.Contains("簫") || weaponName.Contains("琵琶");
        }

        /// <summary>
        /// Builds &amp; registers scaled 1/4/7/10 moves for a combatant based on their skill levels (and instrument weapon).
        /// </summary>
        internal static string[] RegisterCombatantMoves(BattleCatalog catalog, string ownerKey, SkillProgress[] skillLevels,
            SkillLine[] lines, bool hasInstrument)
        {
            var result = new List<string>();
            var catMaxLevel = new Dictionary<string, int>();

            foreach (var sp in skillLevels ?? Array.Empty<SkillProgress>())
            {
                if (sp == null) continue;
                var opt = SkillMastery.Find(sp.id);
                if (opt == null || string.IsNullOrEmpty(opt.category)) continue;
                if (opt.category == "music" && sp.level <= 0) continue;
                int lv = Mathf.Clamp(sp.level, 1, SkillMastery.MaxLevel);
                if (!catMaxLevel.TryGetValue(opt.category, out int prev) || lv > prev)
                    catMaxLevel[opt.category] = lv;
            }

            // Fallback for disciples without explicit skillLevels: derive effective level from their top SkillLine ranks.
            // v1129 X: a category that has a learned 秘笈 is governed by that book's level only (moves unlock at book
            // Lv 1/4/7/10 — "升滿才學全"); before, a high line rank (e.g. A+ → Lv 9) silently overrode a Lv 3 book.
            var bookCategories = new HashSet<string>(catMaxLevel.Keys);
            foreach (var line in lines ?? Array.Empty<SkillLine>())
            {
                // A seeded music line alone does not unlock music moves.
                if (line == null || line.id == "music" || !CategoryMoves.ContainsKey(line.id) || bookCategories.Contains(line.id)) continue;
                int derivedLv = LevelFromRank(line.rank);
                if (derivedLv == 0) continue;
                if (!catMaxLevel.TryGetValue(line.id, out int prev) || derivedLv > prev)
                    catMaxLevel[line.id] = derivedLv;
            }

            // Instrument weapons also unlock music, using the higher of neigong and the existing level floor.
            if (hasInstrument)
            {
                int neiLv = catMaxLevel.TryGetValue("neigong", out int n) ? n : 4;
                int instrumentLevel = Mathf.Clamp(Mathf.Max(neiLv, 4), 1, SkillMastery.MaxLevel);
                catMaxLevel.TryGetValue("music", out int learnedLevel);
                catMaxLevel["music"] = Mathf.Max(instrumentLevel, learnedLevel);
            }

            // Pick top 2 categories (always keeping music / medicine if present) so combat toolbar stays crisp (max 6-8 moves)
            var orderedCats = catMaxLevel
                .Where(kv => CategoryMoves.ContainsKey(kv.Key))
                .OrderByDescending(kv => kv.Key == "music" ? 100 : kv.Key == "medicine" ? 90 : kv.Value)
                .Take(2)
                .ToArray();

            foreach (var (cat, lv) in orderedCats)
            {
                float scale = 1f + (lv - 1) * 0.06f;
                foreach (var def in CategoryMoves[cat])
                {
                    if (lv < def.unlockLv) continue;
                    string id = $"sm_{ownerKey}_{cat}_{def.suffix}";
                    bool evolvedAll = def.all || (def.evolveAllAtLv > 0 && lv >= def.evolveAllAtLv);
                    var skill = new BattleSkill
                    {
                        id = id,
                        category = cat,
                        label = def.label,
                        element = def.element,
                        status = def.status,
                        qi = def.qi,
                        restoreQi = def.restoreQi,
                        heal = def.heal > 0 ? Mathf.RoundToInt(def.heal * scale) : 0,
                        power = def.power > 0f ? def.power * scale : 0f,
                        all = evolvedAll,
                        allyTarget = def.allyTarget,
                        inner = def.inner || cat == "music" || cat == "neigong"
                    };
                    catalog.Skills[id] = skill;
                    result.Add(id);
                }
            }
            return result.ToArray();
        }
    }
}
