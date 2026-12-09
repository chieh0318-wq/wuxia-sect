using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>One tactical option on a secret-realm floor, tested against a protagonist attribute.</summary>
    [Serializable] internal sealed class RealmChoice
    {
        public string label, attr, text, success, failure;
    }

    [Serializable] internal sealed class RealmStage
    {
        public string title, text;
        public RealmChoice[] choices;
    }

    /// <summary>A themed three-floor 江湖秘境 (qi-yu dungeon) with its signature treasure slot and martial line.</summary>
    internal sealed class RealmData
    {
        public string id, name, intro, gearSlot, line, mythicName;
        public int tier;
        public RealmData WithDepth()
        {
            if (tier == 0) return this;
            var expanded = (RealmData)MemberwiseClone();
            var passages = new List<RealmStage>();
            foreach (var (text, obstacle, attr, alternative, other) in new[]
            {
                ("碎石封住前路，只剩一條窄縫通往深處。", "移石闢路", "str", "側身穿隙", "agi"),
                ("一道暗流橫過石徑，對岸依稀可見舊路標。", "推算水勢", "wit", "涉水穩渡", "con"),
                ("岔道裡迴聲重疊，石壁上留著斷續的刻痕。", "辨認刻痕", "wit", "凝神聽風", "qi"),
                ("一段棧道早已崩塌，只餘垂索在風裏搖晃。", "攀索蕩過", "agi", "牽索架橋", "str"),
                ("前方霧氣漸濃，腳下隱約傳來機括聲。", "閉息探路", "qi", "循石縫破陣", "wit")
            })
            {
                passages.Add(new RealmStage { text = text, choices = new[] {
                    new RealmChoice { label = obstacle, attr = attr, text = obstacle, success = "你看準時機，帶隊安然通過。", failure = "隊伍雖闖過險處，卻有人受了傷。" },
                    new RealmChoice { label = alternative, attr = other, text = alternative, success = "一行人穩住陣腳，找到了去路。", failure = "途中出了岔子，好不容易才脫險。" } } });
            }
            int added = tier == 1 ? 2 : 5;
            expanded.stages = stages.Take(1).Concat(passages.Take(added)).Concat(stages.Skip(1)).ToArray();
            if (bossStage >= 1) expanded.bossStage += added;
            return expanded;
        }
        public string Heading => (tier == 0 ? "低階" : tier == 1 ? "中階" : "高階") + "江湖秘境";
        public RealmStage[] stages;
        /// <summary>v1124 C15: realms.json scene id (background) and the floor whose guardian can be fought for real.</summary>
        public string scene;
        public int bossStage = -1;
        public RealmBattle boss;
    }

    internal enum RealmSpecialKind { Cache, Spring, Stele, Merchant, SecretChamber, Ambush, RelicNote }

    internal sealed class RealmSpecialNode
    {
        public int stage;
        public RealmSpecialKind kind;
        public bool resolved;
    }

    internal readonly struct RealmRouteNode
    {
        public readonly int Index;
        public readonly string Icon;
        public readonly string Label;
        public readonly bool Completed;
        public readonly bool Current;
        public readonly bool IsBoss;
        public readonly bool IsMystery;

        public RealmRouteNode(int index, string icon, string label, bool completed, bool current, bool isBoss, bool isMystery)
        {
            Index = index;
            Icon = icon;
            Label = label;
            Completed = completed;
            Current = current;
            IsBoss = isBoss;
            IsMystery = isMystery;
        }
    }

    /// <summary>An in-progress delve: floor index, successful checks and the running log.</summary>
    internal sealed class RealmRun
    {
        public RealmData realm;
        public int stage, score;
        public int lastStageShown = -1;
        public int restsLeft;
        public bool cacheClaimed;
        public float guideBonus;
        public readonly Dictionary<int, RealmSpecialNode> specials = new();
        public readonly Dictionary<string, (int hp, int qi)> partyVitals = new();
        public int CacheStage => realm.stages.Length / 2 == realm.bossStage
            ? (realm.bossStage + 1) % realm.stages.Length : realm.stages.Length / 2;

        public void InitExpeditionState(GameState state, string[] members)
        {
            restsLeft = realm.tier == 0 ? 1 : realm.tier == 1 ? 2 : 3;
            lastStageShown = -1;
            partyVitals.Clear();
            foreach (string id in members ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(id)) continue;
                var st = state.SparStats(id);
                partyVitals[id] = (Mathf.Max(1, st.MaxHp), Mathf.Max(0, st.MaxQi));
            }
        }

        public List<RealmRouteNode> RouteNodes()
        {
            var list = new List<RealmRouteNode>();
            int len = realm?.stages?.Length ?? 0;
            for (int i = 0; i < len; i++)
            {
                bool isBoss = i == realm.bossStage && realm.boss != null;
                bool hasSp = specials.TryGetValue(i, out var sp);
                bool hiddenSpecial = hasSp && i > stage && !sp.resolved;
                string icon = isBoss ? "act_attack"
                    : hiddenSpecial ? "attr_luk"
                    : hasSp ? SecretRealms.SpecialMeta(sp.kind).icon
                    : "realm_explore";
                string label = isBoss ? "守衛"
                    : hiddenSpecial ? "?"
                    : hasSp ? SecretRealms.SpecialShortName(sp.kind)
                    : $"第{i + 1}層";
                list.Add(new RealmRouteNode(i, icon, label, i < stage, i == stage, isBoss, hiddenSpecial));
            }
            return list;
        }

        public void RollSpecials(int? seed = null)
        {
            specials.Clear();
            int len = realm?.stages?.Length ?? 0;
            if (len <= 0) return;

            var eligible = new List<int>();
            for (int i = 0; i < len; i++)
            {
                if (realm.boss != null && i == realm.bossStage) continue;
                eligible.Add(i);
            }
            if (eligible.Count == 0) return;

            int targetCount = Mathf.Min(eligible.Count, realm.tier == 0 ? 1 : realm.tier == 1 ? 2 : 3);
            var nonZero = eligible.Where(i => i > 0).ToList();
            var floorPool = nonZero.Count >= targetCount ? nonZero : eligible;

            var kindPool = realm.tier == 0
                ? new List<RealmSpecialKind>
                {
                    RealmSpecialKind.Cache, RealmSpecialKind.Spring, RealmSpecialKind.Stele,
                    RealmSpecialKind.Merchant, RealmSpecialKind.SecretChamber, RealmSpecialKind.RelicNote
                }
                : new List<RealmSpecialKind>
                {
                    RealmSpecialKind.Cache, RealmSpecialKind.Spring, RealmSpecialKind.Stele,
                    RealmSpecialKind.Merchant, RealmSpecialKind.SecretChamber, RealmSpecialKind.Ambush,
                    RealmSpecialKind.RelicNote
                };

            var rng = new System.Random(seed ?? UnityEngine.Random.Range(0, int.MaxValue));
            for (int i = floorPool.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (floorPool[i], floorPool[j]) = (floorPool[j], floorPool[i]);
            }
            for (int i = kindPool.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (kindPool[i], kindPool[j]) = (kindPool[j], kindPool[i]);
            }

            var pickedFloors = floorPool.Take(targetCount).OrderBy(x => x).ToList();
            for (int k = 0; k < pickedFloors.Count; k++)
            {
                int f = pickedFloors[k];
                specials[f] = new RealmSpecialNode { stage = f, kind = kindPool[k % kindPool.Count] };
            }
        }

        public string Route()
        {
            var nodes = new List<string>();
            for (int i = 0; i < realm.stages.Length; i++)
            {
                bool isBoss = i == realm.bossStage && realm.boss != null;
                specials.TryGetValue(i, out var sp);
                bool hiddenSpecial = sp != null && i > stage && !sp.resolved;
                string name = isBoss ? "守衛" : hiddenSpecial ? "?" : sp != null ? SecretRealms.SpecialShortName(sp.kind) : (i + 1).ToString();
                if (i == stage)
                    nodes.Add(sp != null && sp.resolved ? $"【✓{name}】" : $"【{name}】");
                else if (i < stage)
                    nodes.Add($"✓{name}");
                else
                    nodes.Add(name);
            }
            return string.Join("─", nodes);
        }
        public readonly List<string> log = new();
    }

    internal static class SecretRealms
    {
        internal static string SpecialShortName(RealmSpecialKind kind) => kind switch
        {
            RealmSpecialKind.Cache => "遺藏",
            RealmSpecialKind.Spring => "靈泉",
            RealmSpecialKind.Stele => "殘碑",
            RealmSpecialKind.Merchant => "奇商",
            RealmSpecialKind.SecretChamber => "密室",
            RealmSpecialKind.Ambush => "伏兵",
            RealmSpecialKind.RelicNote => "遺卷",
            _ => "奇遇"
        };

        internal static (string title, string prompt, string icon) SpecialMeta(RealmSpecialKind kind) => kind switch
        {
            RealmSpecialKind.Cache => ("探查石龕遺藏", "石壁後藏著前人留下的暗格與盤纏，可穩取銀兩或冒險深探。", "hud_silver"),
            RealmSpecialKind.Spring => ("山腹靈泉", "石縫間湧出清冽靈泉，泉畔生長數株藥草，可療傷調息或採藥。", "skill_medicine"),
            RealmSpecialKind.Stele => ("殘碑悟道", "苔痕斑駁的古碑上刻著劍痕心法，可凝神參悟或拓印帶回。", "skill_teaching"),
            RealmSpecialKind.Merchant => ("秘境奇商", "遇見一名在此採藥尋寶的江湖奇人，似願交易捷徑圖與傷藥。", "skill_commerce"),
            RealmSpecialKind.SecretChamber => ("古陣密室", "側壁露出一道塵封石門，內有機關捷徑直通更深層。", "attr_agi"),
            RealmSpecialKind.Ambush => ("巡洞伏兵", "暗處傳來兵刃摩擦聲，幾名守洞武人正潛伏窺伺，可迎戰奪寶或繞行。", "act_attack"),
            RealmSpecialKind.RelicNote => ("前人遺卷", "石榻旁遺留著前輩俠客的遺骨、書信與舊行囊。", "hud_rep"),
            _ => ("秘境奇遇", "前方似乎藏著不尋常的線索。", "act_item")
        };

        internal static string FloorTitle(RealmRun run) => $"第 {run.stage + 1}／{run.realm.stages.Length} 層";

        internal static readonly string[] StageTitles =
        {
            "第一層（初探秘境）", "第二層（機關／護法考驗）", "第三層（秘境深處・首領與秘寶）"
        };

        private static RealmChoice C(string label, string attr, string text, string success, string failure) =>
            new() { label = label, attr = attr, text = text, success = success, failure = failure };

        internal static readonly RealmData[] All =
        {
            new()
            {
                id = "sword_tomb", mythicName = "太阿古劍", tier = 2, name = "《前朝藏劍古塚》", gearSlot = "武器", line = "sword", scene = "realm_sword_tomb", bossStage = 2,
                boss = new RealmBattle { lead = "披甲劍俑", rank = "A", escortRank = "B", line = "sword", portrait = "npc_am01", standee = "Realms/guardian_sword_figure", count = 3, difficulty = 1.15f, boss = true, minions = new[] { "石俑", "石俑" } },
                intro = "崤函古道旁的荒塚，傳說埋著前朝劍聖的佩劍。塚口的石碑上刻著八個字：「劍在人在，劍亡人亡」。",
                stages = new[]
                {
                    new RealmStage { text = "墓道兩側的石俑手持銹劍，地上散著前人的白骨。甬道深處隱約有風聲，像是有人在低聲吟哦。",
                        choices = new[]
                        {
                            C("憑身法潛行", "agi", "貼著墓壁、踩著石俑的影子前進", "你如一縷輕煙穿過甬道，石俑始終沒有察覺。", "腳下踩碎一根枯骨，石俑齊齊轉頭，你在劍鋒間狼狽衝過。"),
                            C("憑武力強闖", "str", "一劍劈開攔路的石俑", "劍光過處石屑紛飛，你硬生生殺出一條路。", "石俑比想像中堅硬，震得你虎口迸裂。")
                        } },
                    new RealmStage { text = "劍閣中央立著九柄劍，地面刻滿機關紋路。牆上題著：「九劍擇一，錯者萬箭穿心。」",
                        choices = new[]
                        {
                            C("參悟劍意擇劍", "wit", "觀察九劍上的銹跡與劍穗，推敲劍聖心意", "你取下最樸拙的那柄木劍——機關無聲退去。", "你選錯了劍，萬箭齊發，逼得你連忙伏低。"),
                            C("運內力震開機關", "qi", "以內力貫入地面紋路，強行壓住機關", "真氣沿紋路流轉，機關一處接一處熄滅。", "真氣逆衝，機關失控，你被氣浪掀翻在地。")
                        } },
                    new RealmStage { text = "古塚最深處，一具披甲劍俑緩緩站起，手中長劍寒光不減當年。劍俑胸口嵌著一塊玉牌：「勝我者得劍」。",
                        choices = new[]
                        {
                            C("以劍會劍・正面決鬥", "str", "拔劍迎上，以崤山劍法硬撼劍俑", "三十招後劍俑轟然倒地，古劍落入你手中。", "劍俑劍招精妙，你只得退走，只搶下劍鞘裡的半卷劍譜。"),
                            C("尋其破綻・一擊制勝", "luk", "等待劍俑招式間那一瞬的停頓", "天意站在你這邊——劍俑收劍時露出空門，你一劍點中玉牌。", "破綻稍縱即逝，你失手被逼退，只撿到一些散落的陪葬。")
                        } }
                }
            },
            new()
            {
                id = "jade_cave", mythicName = "鳳凰銜珠佩", tier = 2, name = "《太白寒玉洞窟》", gearSlot = "飾品", line = "neigong", scene = "realm_ice_cave", bossStage = 1,
                boss = new RealmBattle { lead = "雪白冰蟒", rank = "A+", line = "neigong", portrait = "beast_ice_python", standee = "Realms/beast_ice_python", count = 1, difficulty = 1.1f, boss = true },
                intro = "太白山積雪終年不化，獵戶說山腹裡有一座冰洞，洞中寒玉能讓習武之人內力倍增，可進去的人多半沒再出來。",
                stages = new[]
                {
                    new RealmStage { text = "洞口寒氣逼人，冰壁光滑如鏡，腳下是看不見底的冰縫。",
                        choices = new[]
                        {
                            C("以根骨硬抗寒氣", "con", "運氣護住心脈，一步步走過冰縫", "你周身冒著白氣，穩穩走過了冰縫。", "寒氣入體，你凍得嘴唇發紫，好不容易才撐過去。"),
                            C("施展輕功飛渡", "agi", "踏冰借力，凌空掠過冰縫", "你足尖在冰柱上連點三下，輕巧落地。", "冰面一滑，你險些墜入冰縫，連忙攀住冰沿。")
                        } },
                    new RealmStage { text = "冰洞深處盤踞著一條通體雪白的冰蟒，牠守著一汪寒潭，潭底隱約透出青光。",
                        choices = new[]
                        {
                            C("以內力逼退冰蟒", "qi", "掌心吐勁，以純陽真氣逼退冰蟒", "冰蟒畏懼你掌心的熱力，緩緩退入暗處。", "冰蟒吐出寒霧，你真氣一滯，被尾巴掃中。"),
                            C("以魅力安撫靈獸", "cha", "收起兵刃，輕聲細語靠近冰蟒", "冰蟒竟低下頭，任你從身旁走過。", "冰蟒並不領情，你只得狼狽閃避。")
                        } },
                    new RealmStage { text = "寒潭底部，一塊人頭大的寒玉散發著幽光。潭水冷得刺骨，水面還結著一層薄冰。",
                        choices = new[]
                        {
                            C("潛入寒潭取玉", "con", "憋一口長氣，直潛潭底", "你抱著寒玉破冰而出，一股清涼真氣湧入四肢百骸。", "潭水太冷，你只撬下了一角碎玉便不得不浮起。"),
                            C("參透寒玉紋理", "wit", "盤坐潭邊，觀寒玉光華流轉，悟其運氣之法", "你在潭邊坐了一夜，悟出寒玉真氣的運行路線，再取玉便不費吹灰之力。", "參悟不透，只記下了些許運氣口訣。")
                        } }
                }
            },
            new()
            {
                id = "black_wind", mythicName = "金絲寶甲", tier = 2, name = "《黑風嶺密庫》", gearSlot = "衣袍", line = "fist", scene = "realm_bandit_vault", bossStage = 2,
                boss = new RealmBattle { lead = "黑風老寨主", rank = "B", escortRank = "D", line = "blade", portrait = "npc_am03", count = 3, difficulty = 1.1f, boss = true, minions = new[] { "黑風殘匪", "黑風殘匪" } },
                intro = "黑風嶺的山賊被官軍剿滅之後，他們十年劫掠來的財寶卻始終沒找著。有人說，密庫就在嶺後的斷崖底下。",
                stages = new[]
                {
                    new RealmStage { text = "斷崖下的山洞外，還有三五個漏網的嘍囉在守著，篝火上烤著野兔。",
                        choices = new[]
                        {
                            C("趁夜色摸進去", "agi", "等嘍囉打盹時從背後掠過", "你悄無聲息地溜進洞中，嘍囉們還在打呼。", "一個嘍囉忽然醒來，你只得出手打暈他們，還挨了一刀。"),
                            C("亮出名號喝退", "cha", "報上門派名號，嚇退這群烏合之眾", "嘍囉們聽說是名門正派，嚇得四散奔逃。", "嘍囉們不吃這一套，你不得不動手，費了一番工夫。")
                        } },
                    new RealmStage { text = "密庫大門是一道千斤閘，閘旁的石壁上有一排銅鈕，旁邊還躺著一具被機關射死的盜墓賊。",
                        choices = new[]
                        {
                            C("憑武力抬起千斤閘", "str", "雙臂運勁，硬生生將千斤閘抬起", "你大喝一聲，千斤閘緩緩升起，塵土簌簌落下。", "閘門太重，你力竭鬆手，閘門險些壓住肩膀，好在仍擠了進去。"),
                            C("推敲銅鈕機關", "wit", "從盜墓賊的屍體推敲出錯誤的按法", "按下第三、第七、第一個銅鈕，閘門應聲而開。", "按錯了一個鈕，毒煙噴出，你掩鼻衝了進去。")
                        } },
                    new RealmStage { text = "密庫裡堆滿箱籠，黑風寨的老寨主竟還活著——他守著財寶十年，已經半瘋，一雙鐵掌練得黝黑發亮。",
                        choices = new[]
                        {
                            C("硬接鐵掌", "str", "以掌對掌，與老寨主拚個高下", "你一掌震退老寨主，他頹然坐倒，把財寶與一件寶甲都交給了你。", "鐵掌勢大力沉，你連退數步，只搶到幾隻小箱子。"),
                            C("以巧勁周旋", "luk", "繞著箱籠遊走，引老寨主撞上機關", "老寨主一掌拍在自家機關上，被困在鐵籠裡。", "機關沒有觸發，你只得且戰且退。")
                        } }
                }
            },
            new()
            {
                id = "immortal_go", mythicName = "天蠶星冠", tier = 2, name = "《仙人弈棋殘局》", gearSlot = "冠帽", line = "qinggong", scene = "realm_immortal_go", bossStage = 1,
                boss = new RealmBattle { lead = "終南白猿", rank = "B", line = "fist", portrait = "beast_white_ape", standee = "Realms/beast_white_ape", count = 1, difficulty = 1.0f },
                intro = "終南山深處有一塊石坪，坪上刻著一局殘棋。樵夫說每逢月圓，便有兩位白衣老者在此對弈，破局者可得仙緣。",
                stages = new[]
                {
                    new RealmStage { text = "通往石坪的山路被雲霧遮蔽，岔路一條接一條，走著走著總會回到原處。",
                        choices = new[]
                        {
                            C("憑悟性辨識陣法", "wit", "觀察雲霧流向，找出迷陣的生門", "你看出這是一座八卦迷陣，從生門一路走了出去。", "陣法變化莫測，你繞了大半夜才摸到出口，累得筋疲力盡。"),
                            C("憑運氣隨意而行", "luk", "閉上眼睛，跟著直覺走", "也許真有仙緣——你閉眼走了三百步，睜眼時已站在石坪邊。", "直覺帶你走進了荊棘叢，好不容易才繞出來。")
                        } },
                    new RealmStage { text = "石坪旁守著一隻白猿，牠擋在路中，比劃著要你與牠過招。",
                        choices = new[]
                        {
                            C("以輕功與白猿追逐", "agi", "與白猿在松枝間追逐騰挪", "你與白猿在樹梢追逐了一炷香，牠拍手大樂，讓開了路。", "白猿身法比你快得多，戲弄得你摔了好幾跤。"),
                            C("以根骨硬接猿拳", "con", "站穩馬步，任由白猿捶打", "你紋絲不動，白猿打累了，佩服地讓開。", "猿拳力道驚人，你被打得眼冒金星。")
                        } },
                    new RealmStage { text = "月上中天，兩位白衣老者果然出現。其中一位指著殘局：「後生，這一子，你下在哪裡？」",
                        choices = new[]
                        {
                            C("苦思破局", "wit", "凝神看棋，推演百步之後的變化", "你落下一子，殘局豁然開朗。老者大笑，將一頂星冠與一卷步法相贈。", "你想了一夜仍無頭緒，老者搖頭，只留下一枚棋子。"),
                            C("坦言不會下棋", "cha", "老老實實說自己不會下棋，只想請教武學", "老者撫鬚：「不欺心，便是破局。」竟將步法傾囊相授。", "老者嫌你無趣，拂袖而去，只留下半句口訣。")
                        } }
                }
            },
            new()
            {
                id = "salt_camp", mythicName = "瀚海沉鐵鞲", tier = 2, name = "《鹽澤折戟營》", gearSlot = "護腕", line = "blade", scene = "realm_desert_grotto", bossStage = 2,
                boss = new RealmBattle { lead = "折戟營守將", rank = "A", line = "blade", portrait = "npc_am03", count = 1, difficulty = 1.1f, boss = true },
                intro = "河西鹽澤中有座廢營，風沙掩門。傳聞營將的護腕還埋在旗桿底下。",
                stages = new[]
                {
                    new RealmStage { text = "營門堵著鹽沙，只餘半扇木門斜掛。",
                        choices = new[]
                        {
                            C("推開營門", "str", "托住門樑，撥開積沙", "你抬起門樑，側身入營。", "落木砸下，你只得從門下爬過。"),
                            C("循牆找缺口", "wit", "沿牆察看風蝕的磚縫", "你在背風處找到一道豁口。", "你摸錯方向，翻牆時擦破了手。")
                        } },
                    new RealmStage { text = "旗桿下的石槽裡有一排鏽箭，你聽見槽底齒輪轉動。",
                        choices = new[]
                        {
                            C("拆去機簧", "wit", "沿箭槽找出扣簧", "你用刀背卡住機簧，鏽箭再也發不出。", "你碰動扣簧，一支鏽箭擦過肩頭。"),
                            C("掠過箭槽", "agi", "踏著旗石借力越過", "你翻身落於旗桿之後。", "你踏碎旗石，落地時扭了足踝。")
                        } },
                    new RealmStage { text = "一名老兵立在旗桿旁，橫刀喝問你闖營所求。",
                        choices = new[]
                        {
                            C("以刀請教", "str", "亮刀行禮，依營規過招", "你接住劈面一刀，老兵點頭讓路。", "你未能架住刀勢，只得退到旗石旁。"),
                            C("辨認軍令", "wit", "對照旗座的刻字，試答營中舊令", "你答得切合，老兵放低刀尖。", "你錯認舊令，倉促避開刀鋒。")
                        } }
                }
            },
            new()
            {
                id = "xiang_rain", mythicName = "瀟湘踏煙履", tier = 2, name = "《瀟湘煙雨樓》", gearSlot = "履靴", line = "hidden", scene = "realm_garden_villa", bossStage = 2,
                boss = new RealmBattle { lead = "聽雨樓守", rank = "B", line = "hidden", portrait = "npc_am01", count = 1, difficulty = 1.05f, boss = true },
                intro = "洞庭以南有座水上樓閣，雨聲晝夜不歇，樓梯間藏著成排暗器。",
                stages = new[]
                {
                    new RealmStage { text = "水漲淹了棧道，只露出幾截木樁。",
                        choices = new[]
                        {
                            C("踏樁登樓", "agi", "踩著樁頭直上欄杆", "你連踏數樁，穩穩落在廊下。", "你踏空落水，好不容易才攀住欄杆。"),
                            C("撐舟入廊", "str", "借竹篙頂住水流", "你撐舟抵達側廊。", "竹篙折斷，你撞上了廊柱。")
                        } },
                    new RealmStage { text = "雨滴打在樓梯銅片上，幾排細孔朝向踏板。",
                        choices = new[]
                        {
                            C("聽聲避針", "wit", "辨出雨聲裡的機簧震動", "你踩著空拍上樓，細針全落在身後。", "你將簧聲聽成雨聲，衣袖被釘住。"),
                            C("貼欄而過", "agi", "盪過樓梯旁的欄杆", "你借欄杆一盪，落在轉角。", "你滑了手，細針擦過小腿。")
                        } },
                    new RealmStage { text = "樓守坐在窗下，手邊銅盒一開，銀芒便隨雨斜飛。",
                        choices = new[]
                        {
                            C("反手接鏢", "agi", "看準銅盒一合時的空隙", "你兩指接住銀鏢，樓守起身讓座。", "你晚了一步，銀鏢擦著手腕飛過。"),
                            C("報明來意", "cha", "收起兵刃，請樓守指點", "你說明探樓的緣由，樓守合上銅盒。", "你未及說完，便被飛鏢逼退。")
                        } }
                }
            },
            new()
            {
                id = "longmen_tune", mythicName = "九霄環佩琴", tier = 2, name = "《龍門水調窟》", gearSlot = "武器", line = "music", scene = "realm_dragon_cave", bossStage = 1,
                boss = new RealmBattle { lead = "石窟琴客", rank = "A", line = "music", portrait = "npc_am02", count = 1, difficulty = 1.1f, boss = true },
                intro = "伊闕石壁後有一處水窟，風過石孔便有琴聲，昔年曾有人循聲入窟習曲。",
                stages = new[]
                {
                    new RealmStage { text = "石壁有三處裂口，吹出的風聲高低各異。",
                        choices = new[]
                        {
                            C("循低聲入窟", "wit", "分清迴聲和水下風聲", "你找到乾燥的石隙，俯身入窟。", "你循迴聲走進淺水，腳踝碰上尖石。"),
                            C("貼壁入水", "con", "屏息探過水下窄口", "你閉氣浮過窄口，攀住內壁。", "你被水逼得換氣，額角撞上石壁。")
                        } },
                    new RealmStage { text = "琴客坐在石臺上，指尖一撥，便有石砂落到你的肩頭。",
                        choices = new[]
                        {
                            C("以氣和聲", "qi", "調息應和琴音的起伏", "你穩住氣息，琴客放慢了指法。", "你一口真氣轉岔，胸口悶痛。"),
                            C("辨出曲意", "wit", "記下轉調，等一段彈完再答", "你指出曲尾未竟之意，琴客停弦相問。", "你聽漏一拍，被弦音震得耳鳴。")
                        } },
                    new RealmStage { text = "石臺後的銅匣半浸在水中，水流隨石孔開合而漲落。",
                        choices = new[]
                        {
                            C("候水退取匣", "wit", "數過三次漲落才伸手", "你在水退時取出銅匣。", "你算錯時辰，手背讓水中碎石劃破。"),
                            C("穩住石蓋", "str", "抬蓋放水，再取匣中舊物", "你托起石蓋，積水盡退。", "你一時失力，石蓋擦著肩膀滑落。")
                        } }
                }
            },
            new()
            {
                id = "qinjin_ferry", mythicName = "沁津斷索槊", tier = 2, name = "《沁津斷索渡》", gearSlot = "武器", line = "polearm", scene = "realm_battlefield", bossStage = 2,
                boss = new RealmBattle { lead = "斷索渡把頭", rank = "B", line = "polearm", portrait = "npc_am03", count = 1, difficulty = 1.05f, boss = true },
                intro = "沁水古津只餘幾根渡樁，舊索已斷。舟子說，昔日護渡人的長槊沉在渡口之下。",
                stages = new[]
                {
                    new RealmStage { text = "斷索在急流中繃得筆直，你看見對岸還有一個舊索環。",
                        choices = new[]
                        {
                            C("順索渡河", "agi", "借斷索向河心石灘蕩去", "你踏上石灘，沿淺水抵岸。", "你手上一滑，膝頭撞著暗礁。"),
                            C("尋緩灘涉水", "wit", "從浮沫流向尋一條緩路", "你循回水處過河，衣裳只濕一角。", "你踩進深潭，費力才攀上渡樁。")
                        } },
                    new RealmStage { text = "渡棚的繫船石歪向一側，底下壓著下水用的鐵輪。",
                        choices = new[]
                        {
                            C("扶正繫船石", "str", "尋木樑撬起沉石", "你彈開斷索，鐵輪轉動如初。", "你撬斷木樑，石角撞上手腕。"),
                            C("循孔引索", "wit", "從棚牆的索孔重穿渡索", "你穿過索孔，避開壞掉的鐵輪。", "你將索穿反，粗麻繩在掌中驟然一緊。")
                        } },
                    new RealmStage { text = "老把頭立在浮板上，持長桿堵住你尋槊的去路。",
                        choices = new[]
                        {
                            C("以長桿過招", "str", "提桿行禮，踏穩浮板", "你架住來桿，把頭退開半步。", "你腳底未穩，被長桿擊中臂膀。"),
                            C("問舊渡規矩", "cha", "說明來意，請教祭槊的舊俗", "你守禮相詢，把頭親指沉槊處。", "你說得唐突，被把頭一桿掃下水。")
                        } }
                }
            },
            new()
            {
                id = "reed_ferry", name = "《蘆汀野渡》", tier = 0, gearSlot = "武器", line = "sword",
                scene = "realm_mountain_road", bossStage = 2,
                boss = new RealmBattle { lead = "攔渡劍客", rank = "D", line = "sword", portrait = "npc_am01", count = 1, difficulty = .80f, boss = true },
                intro = "你沿著蘆岸走到一座野渡，舟底藏著前任渡工留下的鐵劍。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "浮橋只剩半截，橋下水勢正急。",
                        choices = new[]
                        {
                            C("踏浮木", "agi", "踩著露出水面的浮木過河", "你借木頭一沉一浮，跳上岸。", "你一腳踩空，濕著衣裳爬上岸。"),
                            C("拉舟靠岸", "str", "把纜繩繞在渡樁上", "你拉來小舟，平穩渡河。", "你拉斷朽繩，只得涉水過河。")
                        }
                    },
                    new RealmStage
                    {
                        text = "你在船棚裡看見一塊刻著水位的木牌。",
                        choices = new[]
                        {
                            C("辨水痕", "wit", "對照木牌和岸邊泥線", "你找出藏在乾處的船鑰。", "你找錯了樁，掏出一手淤泥。"),
                            C("探棚底", "con", "屏息蹚過船棚底下", "你在水中摸到木箱的提環。", "你碰上水下的斷釘，縮回了手。")
                        }
                    },
                    new RealmStage
                    {
                        text = "一名劍客守在舊舟旁，提議以一招定輸贏。",
                        choices = new[]
                        {
                            C("架劍", "str", "接住對方劈來的一劍", "你架開劍鋒，劍客讓你登舟。", "你手腕一麻，劍險些脫手。"),
                            C("請教渡規", "cha", "先問前任渡工如何待客", "你聽完渡工的故事，劍客開了箱。", "你問得太急，劍客拂袖擋路。")
                        }
                    }
                }
            },
            new()
            {
                id = "clay_kiln", name = "《黃土陶窯》", tier = 0, gearSlot = "武器", line = "fist",
                scene = "realm_village_edge", bossStage = 2,
                boss = new RealmBattle { lead = "守窯拳師", rank = "D", line = "fist", portrait = "npc_am01", count = 1, difficulty = .80f, boss = true },
                intro = "你聞著柴煙找到一口舊陶窯。有人見過窯工把一對護腕藏進陶甕。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "窯門前堆著濕重的泥坯。",
                        choices = new[]
                        {
                            C("搬開泥坯", "str", "搬出一條可走的窄道", "你將泥坯挪到棚下，順利進門。", "你失手摔碎泥坯，碎片飛濺。"),
                            C("繞進側窗", "agi", "踏矮牆翻入側窗", "你踩著窗沿落進窯房。", "你踩碎瓦片，落地時扭了腳。")
                        }
                    },
                    new RealmStage
                    {
                        text = "裡頭的陶甕看來一模一樣，只是敲起來聲音不同。",
                        choices = new[]
                        {
                            C("敲甕聽音", "wit", "循著沉響尋找夾層", "你敲到了有夾層的一隻甕。", "你敲錯了甕，灰土嗆得你直咳。"),
                            C("耐熱探窯", "con", "趁窯火將息探一探窯尾", "你找到甕底暗記。", "你被熱氣逼退，手背燙紅。")
                        }
                    },
                    new RealmStage
                    {
                        text = "守窯拳師拿起長凳，叫你試試能否守住下盤。",
                        choices = new[]
                        {
                            C("穩住馬步", "con", "沉肩接下推撞", "你腳跟站穩，拳師點頭。", "你被推得後退，腰撞上窯沿。"),
                            C("借力推手", "qi", "順著來勁卸開長凳", "你化開力道，拳師把甕推給你。", "你卸勁慢了，讓長凳撞中肩頭。")
                        }
                    }
                }
            },
            new()
            {
                id = "fox_shrine", name = "《孤燈土地祠》", tier = 0, gearSlot = "飾品", line = "neigong",
                scene = "realm_ancient_stele", bossStage = 2,
                boss = new RealmBattle { lead = "看祠行腳僧", rank = "C", line = "neigong", portrait = "npc_am01", count = 1, difficulty = .80f, boss = true },
                intro = "你在山腳看見一座土地祠，雨夜裡只有祠前那盞燈還亮著。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "祠前溝水漫過石階，燈火照不到落腳處。",
                        choices = new[]
                        {
                            C("摸石過溝", "con", "踩穩溝底再換腳", "你扶著石階走到祠門。", "你踩著青苔滑了一跤。"),
                            C("抄過矮牆", "agi", "從牆頭跳到乾地", "你落在簷下，避過積水。", "你碰鬆牆磚，手肘撞得發麻。")
                        }
                    },
                    new RealmStage
                    {
                        text = "供桌後有道風吹出來，燈焰往門外倒。",
                        choices = new[]
                        {
                            C("尋風口", "wit", "順著燈焰找活動磚", "你推開暗格，望見一枚舊墜。", "你按錯磚，灰塵落進眼裡。"),
                            C("運氣護燈", "qi", "以掌風護住燈焰照牆", "你照出石縫旁的指印。", "你催勁太急，反把燈吹熄。")
                        }
                    },
                    new RealmStage
                    {
                        text = "行腳僧攔在供桌前，請你接他一掌。",
                        choices = new[]
                        {
                            C("以氣接掌", "qi", "吐氣時沉腕卸力", "你順勢接住來掌，僧人合十。", "你氣息亂了，掌心疼得握不住。"),
                            C("報明來意", "cha", "說明你為何沿雨路而來", "你說得坦白，僧人取出舊墜。", "你說得含糊，僧人閉門送客。")
                        }
                    }
                }
            },
            new()
            {
                id = "bamboo_wharf", name = "《竹港漁磯》", tier = 0, gearSlot = "履靴", line = "qinggong",
                scene = "realm_cloud_tea", bossStage = 2,
                boss = new RealmBattle { lead = "竹筏漁師", rank = "D", line = "qinggong", portrait = "npc_am01", count = 1, difficulty = .80f, boss = true },
                intro = "你沿著竹籬走到漁磯，聽說這裡曾有人穿著一雙輕靴走遍溪灘。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "幾排竹筏隨浪分開又撞在一起。",
                        choices = new[]
                        {
                            C("踏筏借力", "agi", "趁兩筏靠近時越過", "你踩準竹節，一步躍上漁棚。", "你落在兩筏中間，膝頭擦破了。"),
                            C("撐篙靠岸", "str", "頂住水勢將竹筏推向岸邊", "你穩住竹筏，走上石磯。", "你一篙插進軟泥，整個人栽了出去。")
                        }
                    },
                    new RealmStage
                    {
                        text = "曬網上掛著木籌，漁人拿它們記潮。",
                        choices = new[]
                        {
                            C("按籌算潮", "wit", "對照各籌上的水線", "你算準退水，找到晾靴的石架。", "你算早了一刻，褲腿讓浪打透。"),
                            C("沿架翻過", "agi", "攀著曬網的橫竿走", "你蕩過網架，跳上乾石。", "你踩鬆麻結，摔進網裡。")
                        }
                    },
                    new RealmStage
                    {
                        text = "漁師踩在筏尾，請你追上他的竹篙。",
                        choices = new[]
                        {
                            C("輕踏筏頭", "agi", "等筏尾浮起才發力", "你搶先碰到篙頭，漁師笑著收篙。", "你踩沉筏頭，腳跟碰上石角。"),
                            C("聽浪候步", "wit", "算準筏子回擺的一刻", "你看準回擺，順勢追上漁師。", "你誤了回擺，讓竹篙攔在身前。")
                        }
                    }
                }
            },
            new()
            {
                id = "mulberry_dike", name = "《桑園舊堤》", tier = 0, gearSlot = "冠帽", line = "blade",
                scene = "realm_village_edge", bossStage = 2,
                boss = new RealmBattle { lead = "守堤刀客", rank = "C", line = "blade", portrait = "npc_am01", count = 1, difficulty = .80f, boss = true },
                intro = "你穿過一片桑園，聽見舊堤上的石屋裡有人磨刀。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "一株倒桑橫在堤頂，堤坡還在漏水。",
                        choices = new[]
                        {
                            C("拖走倒桑", "str", "攀住粗枝，把樹拖向園裡", "你挪出路，順手把枝條塞進缺口。", "你拖斷枝條，尖木擦過手掌。"),
                            C("走乾堤脊", "wit", "用杖先探堤土鬆緊", "你沿硬土走過，堤面沒有鬆動。", "你踩進泥坑，費力拔出腳。")
                        }
                    },
                    new RealmStage
                    {
                        text = "舊石屋的門閂卡死，門底露出半條布帶。",
                        choices = new[]
                        {
                            C("從窗挑閂", "agi", "踩上窗前石墩伸手探閂", "你挑開門閂，走進石屋。", "你扒住窗框時滑了手。"),
                            C("拆下門楔", "wit", "找出卡死門閂的木楔", "你拔對木楔，門扇慢慢打開。", "你抽錯木楔，門板倒下擦過肩。")
                        }
                    },
                    new RealmStage
                    {
                        text = "刀客把護堤人留下的冠帽掛上門檻，向你比出起手式。",
                        choices = new[]
                        {
                            C("橫刀守門", "str", "架住掃向門檻的刀", "你接穩一刀，刀客取下冠帽。", "你守得太窄，刀背撞上臂彎。"),
                            C("問護堤舊事", "cha", "請刀客說說這頂冠帽的來歷", "你聽完舊事，刀客將冠帽託付給你。", "你打斷他的話，刀客又舉起了刀。")
                        }
                    }
                }
            },
            new()
            {
                id = "iron_plank", name = "《鐵棧風箱谷》", tier = 1, gearSlot = "武器", line = "blade",
                scene = "realm_old_forge", bossStage = 2,
                boss = new RealmBattle { lead = "斷爐刀匠", rank = "B", line = "blade", portrait = "npc_am02", count = 1, difficulty = .95f, boss = true },
                intro = "你順著鐵屑找到一座廢爐，谷風一吹，空風箱又呼呼作響。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "鑄爐外的鐵棧只剩兩道發燙的橫梁。",
                        choices = new[]
                        {
                            C("踏冷梁", "agi", "趁風轉時踏過背風一側", "你趕在熱風回捲前跳進爐房。", "你讓熱風逼偏，手掌擦過鐵梁。"),
                            C("扳開風道", "str", "扳動鐵桿，把熱風引出谷外", "你扳正風門，鐵棧漸漸冷下。", "你被反彈的鐵桿打中手腕。")
                        }
                    },
                    new RealmStage
                    {
                        text = "風箱留下一排刻度，爐後的鐵匣和它連在一起。",
                        choices = new[]
                        {
                            C("對準刻度", "wit", "按風箱舊痕排出開匣次序", "你讓齒輪順轉，鐵匣彈開。", "你錯了一格，齒輪夾痛了手指。"),
                            C("運勁壓風箱", "qi", "穩住風柄，等匣扣鬆動", "你慢慢卸去氣壓，釋開匣扣。", "你壓得過猛，風柄抽中手肘。")
                        }
                    },
                    new RealmStage
                    {
                        text = "刀匠拿出一把缺口刀，要你接他最後一式。",
                        choices = new[]
                        {
                            C("以刀迎招", "str", "用刀根接住沉重的劈勢", "你震開來刀，刀匠把爐中兵刃交給你。", "你硬接失勢，退到冷爐旁。"),
                            C("看灰辨步", "wit", "循地上灰印猜他下一步", "你讓開刀路，逼得刀匠先收式。", "你錯認腳印，讓刀背掃到腰間。")
                        }
                    }
                }
            },
            new()
            {
                id = "dark_well", name = "《陰山凍井》", tier = 1, gearSlot = "衣袍", line = "neigong",
                scene = "realm_ice_cave", bossStage = 2,
                boss = new RealmBattle { lead = "凍井守人", rank = "C", line = "neigong", portrait = "npc_am02", count = 1, difficulty = .95f, boss = true },
                intro = "你從凍井井沿望下去，見粗繩上掛著霜，一件舊袍擱在井下石室。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "井繩凍得僵硬，收繩的木輪還能轉。",
                        choices = new[]
                        {
                            C("暖繩下井", "qi", "以真氣暖開握手處的冰霜", "你握住軟下來的井繩，踩上石沿。", "你暖得太急，手滑蹭破了皮。"),
                            C("踏井磚下探", "agi", "借凸出的井磚逐層下降", "你踩穩最後一塊井磚，踏入石室。", "你踩碎一塊磚，落地震痛腳底。")
                        }
                    },
                    new RealmStage
                    {
                        text = "井室裡白霧貼地流動，石門上有兩道排氣槽。",
                        choices = new[]
                        {
                            C("引氣出槽", "qi", "借掌風把冷霧送進側槽", "你驅開霧氣，看清門栓。", "你讓冷霧撲了一臉，胸口發緊。"),
                            C("辨霜開門", "wit", "找出未結霜的活動石條", "你推開石條，讓出一條乾路。", "你碰錯石條，冰屑落進衣領。")
                        }
                    },
                    new RealmStage
                    {
                        text = "守井人披著薄褐衣，抬掌試你的吐納。",
                        choices = new[]
                        {
                            C("對掌換息", "qi", "吐納換氣後再卸掌力", "你一口氣接到底，守井人移開掌。", "你換氣太早，臂膀讓寒勁震麻。"),
                            C("紮步耐寒", "con", "守住下盤，等他的勁道用盡", "你撐過冷勁，守井人讓開石架。", "你腿腳一僵，半跪在冰地上。")
                        }
                    }
                }
            },
            new()
            {
                id = "lantern_reef", name = "《燈影暗礁》", tier = 1, gearSlot = "武器", line = "hidden",
                scene = "realm_cliff_carving", bossStage = 2,
                boss = new RealmBattle { lead = "照礁鏢客", rank = "B", line = "hidden", portrait = "npc_am02", count = 1, difficulty = .95f, boss = true },
                intro = "你沿海邊石磴去尋一盞舊航燈，潮退時，燈下露出一排暗礁。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "潮水把幾道石背照得一樣亮，兩側卻深淺不同。",
                        choices = new[]
                        {
                            C("辨浪口", "wit", "看哪一處泡沫回流得慢", "你挑對石背，走到航燈下。", "你誤踩薄石，浪把你推回岸邊。"),
                            C("踏礁躍過", "agi", "在下一道浪打來前跨過水縫", "你連躍兩步，攀上石磴。", "你讓浪拍偏，前臂刮過礁面。")
                        }
                    },
                    new RealmStage
                    {
                        text = "燈柱附近繫著銅線，一有人踩近就會發出響聲。",
                        choices = new[]
                        {
                            C("解線卸鈴", "wit", "循銅線找藏在背光處的扣", "你卸下鈴扣，順利探到石龕。", "你碰響銅鈴，飛石擦過肩。"),
                            C("從背光處繞", "agi", "沿石壁縫隙跨過銅線", "你貼壁過去，銅鈴紋絲不動。", "你袖角勾了線，忙翻身避開飛石。")
                        }
                    },
                    new RealmStage
                    {
                        text = "鏢客坐在燈後，彈起銅錢借燈光遮住手勢。",
                        choices = new[]
                        {
                            C("聽聲捉鏢", "agi", "等銅錢落地再循聲接鏢", "你接住鏢尾，鏢客推來一隻小盒。", "你錯抓銅錢，鏢尖擦痛掌心。"),
                            C("移燈破招", "wit", "轉動燈罩，照出對方的手", "你照亮鏢客的指尖，他笑著停手。", "你轉得太晚，燈罩被飛鏢震歪。")
                        }
                    }
                }
            },
            new()
            {
                id = "stone_mirror", name = "《石鏡試兵坪》", tier = 1, gearSlot = "冠帽", line = "polearm",
                scene = "realm_sword_mound", bossStage = 2,
                boss = new RealmBattle { lead = "試兵教頭", rank = "B", line = "polearm", portrait = "npc_am02", count = 1, difficulty = .95f, boss = true },
                intro = "你來到一處練兵石坪，磨平的石壁照得出你的身影。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "石坪入口放著一排沉重的拒馬。",
                        choices = new[]
                        {
                            C("移開拒馬", "str", "抬起橫木讓尖樁離地", "你轉開拒馬，清出一條路。", "你被橫木帶倒，肩膀撞在地上。"),
                            C("穿過樁間", "agi", "側身找最寬的空隙", "你收肩穿過，衣袖也沒碰到樁尖。", "你袖口遭尖樁扯住，半晌才掙開。")
                        }
                    },
                    new RealmStage
                    {
                        text = "石壁倒影裡似乎有兩條路，腳下的白線只通向其中一條。",
                        choices = new[]
                        {
                            C("細辨倒影", "wit", "看白線接到哪塊實石", "你據倒影找到真正的兵架。", "你直奔倒影，額角撞疼了。"),
                            C("以桿探路", "str", "握住試槍逐一敲探前路", "你敲出空響，避過鬆動的石板。", "你將桿卡入石縫，抽回時打中膝頭。")
                        }
                    },
                    new RealmStage
                    {
                        text = "教頭持槍站在圓圈中央，要你守到他收槍。",
                        choices = new[]
                        {
                            C("架桿守圈", "str", "以前手挑開下掃的槍桿", "你穩穩守在圈內，教頭放下槍。", "你架得太高，被掃出圈外。"),
                            C("看影換步", "wit", "從石鏡中看清槍尖落點", "你提前換步，讓出半尺空地。", "你看的是舊影，槍桿撞在肩頭。")
                        }
                    }
                }
            },
            new()
            {
                id = "post_house", name = "《驛路廢鋪》", tier = 1, gearSlot = "履靴", line = "qinggong",
                scene = "realm_mountain_road", bossStage = 2,
                boss = new RealmBattle { lead = "退役驛卒", rank = "C", line = "qinggong", portrait = "npc_am02", count = 1, difficulty = .95f, boss = true },
                intro = "你在一條荒驛道旁找到廢鋪，老腳夫說裡頭還有一雙耐走的靴。",
                stages = new[]
                {
                    new RealmStage
                    {
                        text = "閣樓底下塌了半面牆，只剩幾根椽子。",
                        choices = new[]
                        {
                            C("借椽過屋", "agi", "踩靠牆的椽子跳到樓梯旁", "你掠過缺口，攀上樓梯。", "你踩斷椽尾，摔回下層。"),
                            C("墊木作橋", "str", "把舊門板橫架在缺口上", "你把門板卡穩，過了斷處。", "你未卡住門板，讓它滑下砸疼腳趾。")
                        }
                    },
                    new RealmStage
                    {
                        text = "桌上攤著幾張殘驛票，牆上掛著編號木牌。",
                        choices = new[]
                        {
                            C("對票尋櫃", "wit", "比對殘票邊角的驛號", "你認出靴櫃的木牌。", "你翻錯櫃子，讓落板劃過手背。"),
                            C("攀梁察看", "agi", "從梁上看看櫃頂是否藏著暗箱", "你看見櫃頂的銅鎖，摸到暗箱。", "你一手扣空，攀下時撞痛肋邊。")
                        }
                    },
                    new RealmStage
                    {
                        text = "老驛卒攔在廊尾，請你跟他跑一趟樓梯。",
                        choices = new[]
                        {
                            C("貼欄趕步", "agi", "轉角借欄杆連躍兩級", "你先一步踏上廊尾，驛卒取出了靴。", "你搶得太急，小腿磕中階沿。"),
                            C("調息長跑", "con", "在直道趕步，轉角收勁", "你跑完全程還能說話，驛卒點頭。", "你前半程耗力過多，落在他身後。")
                        }
                    }
                }
            }
        };

        // 累計權重：先抽階級，再從該階均勻抽一座。
        private static readonly int[] LowCutoffs = { 70, 45, 25, 15 };
        private static readonly int[] MidCutoffs = { 95, 85, 70, 55 };
        private static readonly RealmData[][] ByTier = Enumerable.Range(0, 3)
            .Select(tier => All.Where(realm => realm.tier == tier).ToArray()).ToArray();

        internal static RealmData Pick(GameState state, int? tierRoll = null)
        {
            int scale = state.SectScale;
            int roll = tierRoll ?? UnityEngine.Random.Range(0, 100);
            var pool = ByTier[roll < LowCutoffs[scale] ? 0 : roll < MidCutoffs[scale] ? 1 : 2];
            return pool[UnityEngine.Random.Range(0, pool.Length)];
        }

        internal static string AttrName(string key)
        {
            int index = AttributeSystem.Index(key);
            return index < 0 ? key : AttributeSystem.Names[index];
        }

        internal static (string Id, int Value) CheckActor(GameState state, string attr, string worker, IEnumerable<string> party)
        {
            var members = state.RealmPartyMembers(party, worker);
            string actor = members.Contains(worker) ? worker : members[0];
            int highest = AssignmentSystem.Attribute(state, actor, attr);
            foreach (string member in members)
            {
                int value = AssignmentSystem.Attribute(state, member, attr);
                if (value > highest)
                {
                    actor = member;
                    highest = value;
                }
            }
            return (actor, highest);
        }

        /// <summary>Check odds: 5% per attribute point (20 points = 100%, 0% fail), plus any realm guide bonus.</summary>
        internal static float Chance(GameState state, RealmChoice choice, int stage, string worker = GameState.HeroId, int tier = 1,
            IEnumerable<string> party = null, float extraBonus = 0f)
        {
            var (_, value) = CheckActor(state, choice.attr, worker, party);
            return Mathf.Clamp(value * 0.05f + extraBonus, 0.05f, 1.0f);
        }

        /// <summary>Resolves a floor: success adds to the score, failure costs a wound.</summary>
        internal static bool Resolve(GameState state, RealmRun run, RealmChoice choice, string worker = GameState.HeroId,
            IEnumerable<string> party = null, float? checkRoll = null, float? injuryRoll = null)
        {
            bool success = (checkRoll ?? UnityEngine.Random.value) < Chance(state, choice, run.stage, worker, run.realm.tier, party, run.guideBonus);
            if (success) run.score++;
            run.log.Add($"{FloorTitle(run)}　{choice.label}（{AttrName(choice.attr)}）{(success ? "成功" : "失手")}：" +
                state.ExpeditionText(success ? choice.success : choice.failure, worker) +
                (success ? "" : "　" + state.RollExpeditionFloorInjuries(worker, party, injuryRoll)));
            run.stage++;
            return success;
        }

        /// <summary>Grants the treasure: gear graded by the score, silver, reputation and martial progress.</summary>
        internal static List<string> Claim(GameState state, RealmRun run, string worker = GameState.HeroId,
            float? gearRoll = null, float? upgradeRoll = null, IEnumerable<string> party = null)
        {
            var lines = new List<string>();
            int depth = Math.Max(1, run.realm.stages.Length);
            int score = Mathf.Clamp(3 * run.score / depth, 0, 3);
            int tier = run.realm.tier;
            int grade = tier switch
            {
                0 => Mathf.Clamp(score, 0, 1),
                1 => score == 3 ? 2 : Mathf.Clamp(score, 0, 1),
                _ => Mathf.Clamp(score, 0, 2)
            };
            if (score == 3 && tier == 2)
            {
                float roll = gearRoll ?? UnityEngine.Random.value;
                grade = roll < .25f ? 3 : roll < .75f ? 2 : 1;
            }
            var members = state.RealmPartyMembers(party, worker);
            float luck = state.RealmPartyLuck(members, worker);
            float factor = AttributeSystem.FortuneFactor(luck);
            float upgradeChance = Mathf.Clamp(factor - 1f, 0f, .50f);
            float rewardFactor = Mathf.Clamp(factor, AttributeSystem.FortuneFactor(AttributeSystem.Min),
                AttributeSystem.FortuneFactor(AttributeSystem.Max));
            int tierMax = tier + 1;
            bool upgraded = grade < tierMax && upgradeChance > 0f &&
                (upgradeRoll ?? UnityEngine.Random.value) < upgradeChance;
            if (upgraded) grade++;
            string wk = run.realm.gearSlot == "武器"
                ? (Array.IndexOf(GameState.WeaponKinds, run.realm.line) >= 0 ? run.realm.line : "random") : null;
            var gear = GameState.MakeGear(run.realm.gearSlot, grade, name: grade == 3 ? run.realm.mythicName : null, weaponKind: wk);
            lines.Add("秘寶：" + state.StoreFreshGear(gear));
            float rewardScale = (tier + 1) / 3f * depth / 3f;
            int silver = Mathf.RoundToInt((15 + 15 * score) * rewardScale * rewardFactor);
            int reputation = Mathf.RoundToInt((2 + 2 * score) * rewardScale * rewardFactor);
            state.ApplyEffects(new[]
            {
                new GameEffect { key = "silver", value = silver }, new GameEffect { key = "reputation", value = reputation }
            });
            lines.Add($"銀兩 +{silver}、聲望 +{reputation}");
            var manuals = members.Select(id => state.CurrentStudy(id, out _)).ToArray();
            int capXp = Mathf.RoundToInt((score == 3 ? 60 : score == 2 ? 30 : 0) * tier * rewardFactor);
            float studyTotal = (score >= 3 ? 68f : score == 2 ? 46f : 28f) * (1f + tier * 0.65f) * rewardFactor;
            float studyShare = studyTotal / members.Length;
            if (capXp > 0) lines.AddRange(state.OutingCapRewards(capXp, worker, members));
            for (int i = 0; i < members.Length; i++)
                lines.Add(state.GrantRealmStudy(manuals[i], studyShare, members[i], applyStudyMultiplier: members.Length > 1));
            if (upgraded)
                lines.Add($"幸運加成：裝備升階判定成功（隊伍平均幸運 {luck:0.#}，約 {upgradeChance:P0}）。");
            if (rewardFactor != 1f)
                lines.Add($"幸運加成：獎勵 ×{rewardFactor:0.00}（隊伍平均幸運 {luck:0.#}）。");
            if (score >= 2)
            {
                string[] pool = tier == 0
                    ? new[] { "shuishang_piao", "liuhe_qiang", "meihua_zhen", "hangu_ziqi", "quyuanli", "luban_chi", "chuandeng", "bailian", "huanhun_dan" }
                    : tier == 1
                        ? new[] { "tiyun_zong", "zhoutian_banyun", "dengxia_lunbing", "s_gongliang", "s_dazong", "s_yinquan", "s_huimai" }
                        : score == 3
                            ? new[] { "ss_jindan", "ss_tiangong", "ss_chuanxin", "ss_lianjin", "ss_shanhai", "ss_jiurang" }
                            : Array.Empty<string>();
                float dropChance = tier == 0 ? 0.30f : tier == 1 ? 0.35f : 0.40f;
                var avail = pool.Where(id => !state.SectObtainedManual(id)).ToArray();
                if (avail.Length > 0 && UnityEngine.Random.value < dropChance)
                {
                    string picked = avail[UnityEngine.Random.Range(0, avail.Length)];
                    lines.Add("秘笈：" + state.StoreRealmManual(picked));
                }
            }
            state.Story.realmsCleared++;
            return lines;
        }
    }
}
