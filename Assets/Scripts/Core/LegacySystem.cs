using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    internal sealed class LegacyItemDef
    {
        public string id, name, category, icon, desc, statsText;
        public int cost, maxQty;
        public GearItem gear;
        public int silver, food, reputation;
        public string skillId;
        public int capXp, progressXp;
    }

    /// <summary>
    /// M9 Legacy Points (積分系統 — 先輩遺澤): persistent points carried across runs,
    /// starting at 50 pts (plus earned battle/realm points) to bring gear, elixirs, and manuals into a new game.
    /// </summary>
    internal static class LegacySystem
    {
        private const string PrefKey = "Wuxia_LegacyPoints_Bonus";
        internal const int BasePoints = 50;

        internal static int TotalPoints => BasePoints + Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, 50);

        internal static void AwardFirstVictory(string encounter)
        {
            string key = PrefKey + "_First_" + encounter;
            if (PlayerPrefs.HasKey(key)) return;
            PlayerPrefs.SetInt(key, 1);
            AwardPoints(5);
        }

        internal static void AwardPoints(int delta)
        {
            if (delta <= 0) return;
            PlayerPrefs.SetInt(PrefKey, Mathf.Max(0, PlayerPrefs.GetInt(PrefKey, 0)) + delta);
            PlayerPrefs.Save();
        }

        internal static readonly LegacyItemDef[] Catalog =
        {
            // ── 武器與裝備 ──
            new()
            {
                id = "leg_qingfeng", name = "青鋒長劍", category = "武器裝備", icon = "item_sword", cost = 20, maxQty = 1,
                desc = "崤山劍門先輩留下的精鋼長劍，劍脊如秋水，開局即佩於腰間。",
                statsText = "武器・外功 +12・先手 +3・暴擊 +2%",
                gear = new GearItem { slot = "武器", name = "青鋒長劍", grade = "精良", attack = 12, speed = 3, crit = 0.02f }
            },
            new()
            {
                id = "leg_yanling", name = "雁翎寶刀", category = "武器裝備", icon = "item_blade", cost = 20, maxQty = 1,
                desc = "河西刀客遺落的弧背寶刀，剛猛無儔，破甲力強。",
                statsText = "武器・外功 +15・外防 +4・氣血 +10",
                gear = new GearItem { slot = "武器", name = "雁翎寶刀", grade = "精良", attack = 15, outerDefense = 4, hp = 10 }
            },
            new()
            {
                id = "leg_fuchen", name = "玄玉拂塵", category = "武器裝備", icon = "item_fuchen", cost = 20, maxQty = 1,
                desc = "終南道門流傳的玉柄拂塵，以內息催動如臂使指，專為內家高手打造。",
                statsText = "武器（內功）・內功 +14・內力 +30・回氣 +1",
                gear = new GearItem { slot = "武器", name = "玄玉拂塵", grade = "精良", qiPower = 14, qi = 30, qiRegen = 1 }
            },
            new()
            {
                id = "leg_flute", name = "紫竹玉笛", category = "武器裝備", icon = "item_flute", cost = 20, maxQty = 1,
                desc = "寒玉嵌節的紫竹鐵笛（樂器類・內功兵器），以音律內息傷敵並可奏曲振奮全隊。",
                statsText = "樂器・內功 +12・先手 +4・命中 +3%・內防 +4",
                gear = new GearItem { slot = "武器", name = "紫竹玉笛", grade = "精良", qiPower = 12, speed = 4, hit = 0.03f, innerDefense = 4 }
            },
            new()
            {
                id = "leg_guqin", name = "焦尾古琴", category = "武器裝備", icon = "item_guqin", cost = 22, maxQty = 1,
                desc = "名匠所斫七弦古琴（樂器類・內功兵器），弦音所至群敵震懾，亦能清心普善、調氣療傷。",
                statsText = "樂器・內功 +16・內力 +35・回氣 +1",
                gear = new GearItem { slot = "武器", name = "焦尾古琴", grade = "珍品", qiPower = 16, qi = 35, qiRegen = 1 }
            },
            new()
            {
                id = "leg_bracer", name = "玄鐵護腕", category = "武器裝備", icon = "item_bracer", cost = 15, maxQty = 1,
                desc = "以關中玄鐵鑲皮製成的護腕，格擋兵刃時穩若磐石。",
                statsText = "護腕・外功 +6・外防 +5・氣血 +25",
                gear = new GearItem { slot = "護腕", name = "玄鐵護腕", grade = "精良", attack = 6, outerDefense = 5, hp = 25 }
            },
            new()
            {
                id = "leg_robe", name = "雲紋道袍", category = "武器裝備", icon = "item_robe", cost = 20, maxQty = 1,
                desc = "蠶絲混織金線的唐式武袍，輕盈防風，兼有護體之效。",
                statsText = "衣袍・氣血 +40・內力 +20・外防 +4・內防 +4",
                gear = new GearItem { slot = "衣袍", name = "雲紋道袍", grade = "精良", hp = 40, qi = 20, outerDefense = 4, innerDefense = 4 }
            },
            new()
            {
                id = "leg_boots", name = "踏雲快靴", category = "武器裝備", icon = "item_boots", cost = 15, maxQty = 1,
                desc = "輕功名家縫製的軟底雲履，行步無聲，出招快人一步。",
                statsText = "履靴・先手 +8・閃避 +5%・命中 +2%",
                gear = new GearItem { slot = "履靴", name = "踏雲快靴", grade = "精良", speed = 8, dodge = 0.05f, hit = 0.02f }
            },
            new()
            {
                id = "leg_trinket", name = "羊脂玉佩", category = "武器裝備", icon = "item_trinket", cost = 20, maxQty = 1,
                desc = "前代掌門所賜玉佩，佩之神清氣爽，內息運轉更為流暢。",
                statsText = "飾品・內功 +10・內力 +35・內防 +4・回氣 +1",
                gear = new GearItem { slot = "飾品", name = "羊脂玉佩", grade = "珍品", qiPower = 10, qi = 35, innerDefense = 4, qiRegen = 1 }
            },

            // ── 丹藥與糧食 ──
            new()
            {
                id = "item_jinchuang", name = "金創靈藥", category = "丹藥糧食", icon = "act_item", cost = 4, maxQty = 5,
                desc = "崤山藥廬秘製外傷良藥，回合戰鬥中可立即回復大量氣血（+90 氣血）。",
                statsText = "戰鬥道具・回復 90 氣血"
            },
            new()
            {
                id = "item_jiuzhuan", name = "九轉回元丹", category = "丹藥糧食", icon = "item_pill_hp", cost = 6, maxQty = 3,
                desc = "以終南山靈芝煉就的丹藥，戰鬥中服用可同時回復氣血與內力（+120 氣血、+60 內力）。",
                statsText = "戰鬥道具・回復 120 氣血與 60 內力"
            },
            new()
            {
                id = "item_rations", name = "行軍乾糧袋", category = "丹藥糧食", icon = "item_rations", cost = 3, maxQty = 3,
                desc = "耐放的胡餅與肉乾，開局為門派多備 40 份糧食，度過荒年無憂。",
                statsText = "開局糧食 +40",
                food = 40
            },
            new()
            {
                id = "item_wine", name = "汾州青梅酒", category = "丹藥糧食", icon = "item_wine", cost = 4, maxQty = 3,
                desc = "江湖豪客最愛的陳年佳釀，開局帶入可提振門派聲望並添置銀兩。",
                statsText = "開局聲望 +8・銀兩 +35",
                reputation = 8, silver = 35
            },

            // ── 武學秘笈（對齊新版漸進潛力值與修習進度規則）──
            new()
            {
                id = "book_sword", name = "崤山劍訣手抄", category = "武學秘笈", icon = "item_manual_sword", cost = 25, maxQty = 1,
                desc = "師父早年手書的劍理批註，開局為劍法累積大量潛力與修習經驗（依漸進門檻推進，不破創角上限）。",
                statsText = "劍法潛力 +150・修習進度 +120",
                skillId = "sword", capXp = 150, progressXp = 120
            },
            new()
            {
                id = "book_neigong", name = "周天吐納古卷", category = "武學秘笈", icon = "item_manual_qi", cost = 25, maxQty = 1,
                desc = "道門失傳的內息古卷，開局為內功累積大量潛力與修習經驗（依漸進門檻推進，不破創角上限）。",
                statsText = "內功潛力 +150・修習進度 +120",
                skillId = "neigong", capXp = 150, progressXp = 120
            },
            new()
            {
                id = "book_music", name = "松風琴譜", category = "武學秘笈", icon = "item_guqin", cost = 25, maxQty = 1,
                desc = "記載音律入門要訣的手抄本。", statsText = "音律潛力 +150・修習進度 +120",
                skillId = "music", capXp = 150, progressXp = 120
            },
            new()
            {
                id = "book_blade", name = "雁行刀譜", category = "武學秘笈", icon = "skill_blade", cost = 25, maxQty = 1,
                desc = "記載刀法入門要訣的手抄本。", statsText = "刀法潛力 +150・修習進度 +120",
                skillId = "blade", capXp = 150, progressXp = 120
            },
            new()
            {
                id = "book_fist", name = "開碑拳訣", category = "武學秘笈", icon = "skill_fist", cost = 25, maxQty = 1,
                desc = "記載拳掌入門要訣的手抄本。", statsText = "拳掌潛力 +150・修習進度 +120",
                skillId = "fist", capXp = 150, progressXp = 120
            },
            new()
            {
                id = "book_hidden", name = "飛星手錄", category = "武學秘笈", icon = "skill_hidden", cost = 25, maxQty = 1,
                desc = "記載暗器入門要訣的手抄本。", statsText = "暗器潛力 +150・修習進度 +120",
                skillId = "hidden", capXp = 150, progressXp = 120
            },
            new()
            {
                id = "book_polearm", name = "六合槍譜", category = "武學秘笈", icon = "skill_polearm", cost = 25, maxQty = 1,
                desc = "記載槍棍入門要訣的手抄本。", statsText = "槍棍潛力 +150・修習進度 +120",
                skillId = "polearm", capXp = 150, progressXp = 120
            },
            new()
            {
                id = "book_qinggong", name = "踏雪步訣", category = "武學秘笈", icon = "skill_qinggong", cost = 25, maxQty = 1,
                desc = "記載輕功入門要訣的手抄本。", statsText = "輕功潛力 +150・修習進度 +120",
                skillId = "qinggong", capXp = 150, progressXp = 120
            },
            new()
            {
                id = "book_medicine", name = "千金藥方殘本", category = "武學秘笈", icon = "skill_medicine", cost = 15, maxQty = 1,
                desc = "收錄十餘道外傷內傷古方，開局為醫術累積潛力與修習經驗（超出 A+ 則自動折算修習速度）。",
                statsText = "醫術潛力 +120・修習進度 +100",
                skillId = "medicine", capXp = 120, progressXp = 100
            },
            new()
            {
                id = "book_silver", name = "長安櫃坊憑帖", category = "武學秘笈", icon = "hud_silver", cost = 6, maxQty = 2,
                desc = "可於兩京兌換的銀票憑帖，開局立即為山門注入 100 兩資金。",
                statsText = "開局銀兩 +100",
                silver = 100
            },
        };

        internal static void ApplyCarried(GameState state, Dictionary<string, int> counts)
        {
            if (state == null || counts == null) return;
            foreach (var kv in counts)
            {
                if (kv.Value <= 0) continue;
                var def = Catalog.FirstOrDefault(x => x.id == kv.Key);
                if (def == null) continue;
                for (int i = 0; i < kv.Value; i++)
                {
                    if (def.gear != null)
                    {
                        var copy = new GearItem
                        {
                            slot = def.gear.slot, name = def.gear.name, grade = def.gear.grade,
                            attack = def.gear.attack, qiPower = def.gear.qiPower,
                            outerDefense = def.gear.outerDefense, innerDefense = def.gear.innerDefense,
                            speed = def.gear.speed, hp = def.gear.hp, qi = def.gear.qi, qiRegen = def.gear.qiRegen,
                            dodge = def.gear.dodge, hit = def.gear.hit, crit = def.gear.crit
                        };
                        state.StoreFreshGear(copy);
                    }
                    if (def.silver != 0 || def.food != 0 || def.reputation != 0)
                        state.Apply(new Yield { silver = def.silver, food = def.food, reputation = def.reputation });
                    if (!string.IsNullOrEmpty(def.skillId) && (def.capXp > 0 || def.progressXp > 0))
                    {
                        var line = Array.Find(state.Protagonist.lines ?? Array.Empty<SkillLine>(), x => x?.id == def.skillId);
                        if (line != null)
                        {
                            float leftoverCap = RankSystem.AddCapProgress(line, def.capXp, RankSystem.Index(RankSystem.CreationMaxCap));
                            if (leftoverCap >= 60f)
                                state.ApplyEffects(new[] { new GameEffect { key = "studyPct", @ref = def.skillId, value = 8 } });
                            float left = def.progressXp;
                            int maxRank = Math.Min(RankSystem.Index(line.cap), RankSystem.Index(RankSystem.CreationMaxRank));
                            while (left > 0f && RankSystem.Index(line.rank) < maxRank)
                            {
                                int needMax = BalanceV1126c.ProgressMaxFor(RankSystem.Index(line.rank));
                                float need = needMax - line.progress;
                                if (left < need) { line.progress += left; left = 0f; break; }
                                left -= need;
                                line.progress = 0f;
                                line.rank = RankSystem.At(RankSystem.Index(line.rank) + 1);
                            }
                            if (left > 0f)
                            {
                                int needMax = BalanceV1126c.ProgressMaxFor(RankSystem.Index(line.rank));
                                line.progress = Mathf.Min(needMax - 1f, line.progress + left);
                            }
                        }
                    }
                    if (def.id is "item_jinchuang" or "item_jiuzhuan")
                        AddInventory(state.Story, def.id, 1);
                }
            }
        }

        internal static int GetInventory(StoryProgress story, string id)
        {
            if (story?.inventory == null) return 0;
            return Array.Find(story.inventory, x => x?.id == id)?.value ?? 0;
        }

        internal static void AddInventory(StoryProgress story, string id, int delta)
        {
            if (story == null || string.IsNullOrEmpty(id)) return;
            story.inventory ??= Array.Empty<StoryValue>();
            var entry = Array.Find(story.inventory, x => x?.id == id);
            if (entry != null)
            {
                entry.value = Mathf.Max(0, entry.value + delta);
                return;
            }
            if (delta <= 0) return;
            Array.Resize(ref story.inventory, story.inventory.Length + 1);
            story.inventory[^1] = new StoryValue { id = id, value = delta };
        }
    }
}
