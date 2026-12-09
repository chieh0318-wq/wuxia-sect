#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T50: a second C 入門冊 per line (combat second C contrasts the first using the line's B/A), placed the inverse
    /// of T49 (combat → 書攤, production → 破廟); duplicate-manual XP as player-assigned shares with the T49 split as fallback
    /// (outing) and 「給該路最高」 as the faction default.
    /// </summary>
    public static class T50AuditV1129
    {
        private const string Hero = GameState.HeroId;
        private const string A = "t50_a", B = "t50_b", C = "t50_c";
        private static readonly string[] Lines =
        {
            "fist", "blade", "sword", "hidden", "qinggong", "neigong", "polearm", "music",
            "medicine", "alchemy", "forging", "commerce", "farming", "construction", "teaching"
        };

        /// <summary>Documented contrast per combat line: the existing art whose move the second C copies (kind／status), and the axis.</summary>
        private static readonly (string line, string second, string source, string axis)[] Contrast =
        {
            ("fist", "c2_duanda", null, "無對照：拳掌各級皆單體技能槽 sunder／土，沒有絕招槽或別的狀態 → 與第一本 C 一致"),
            ("blade", "c2_guntang", "art_1fd178e5", "群打（絕招槽）；刀線 B／A 皆單體，取最近的 S 絕招槽"),
            ("sword", "c2_huishen", "xiaoshan13", "群打（絕招槽）＋狀態 sunder（第一本 C 為單體 bleed）；同線 B 絕招 崤山十三劍／A 劍器渾脫"),
            ("hidden", "c2_jili", "meihua_zhen", "群打（絕招槽）；同線 A 梅花透骨針，狀態同為 poison"),
            ("qinggong", "c2_yuejian", null, "無對照：輕功各級皆單體技能槽 slow／水 → 與第一本 C 一致"),
            ("neigong", "c2_bengqi", "chunyang_wuji", "群打（絕招槽）＋狀態 wound（第一本 C 為 seal）；B／A 皆單體 seal，取最近的 SS 純陽無極功"),
            ("polearm", "c2_paigun", "mashuo_pozhen", "群打（絕招槽）；同線 A 馬槊破陣法，狀態同為 sunder"),
            ("music", "c2_jiqing", "xiaoxiang_shuiyun", "群打（絕招槽）＋狀態 shatter（第一本 C 為 confuse）；同線 A 瀟湘水雲"),
        };

        public static void Run()
        {
            var data = GameData.Load();
            bool live = GameState.ShareUiLive;
            try
            {
                GameState.ShareUiLive = false;
                SecondC();
                Names();
                CombatValues();
                Production(data);
                Pools(data);
                Sandbox(data);
                ShareSize();
                OutingShares(data);
                FactionShares(data);
                Settlement(data);
                OldSave(data);
                Check(T48ManualSources.SelectedPriceTier == T48ManualSources.PriceTier.Mid && T48ManualSources.PriceCMid == 12 &&
                    T48ManualSources.PriceBMid == 18, "price tier still 中 (C 12／B 18), unchanged");
                Check(Mathf.Approximately(SiegeTuning.AttackStrengthRatioMin, .72f), "attack strength gate is 0.72");
            }
            finally { GameState.ShareUiLive = live; }
            Debug.Log("T50 PASS");
        }

        public static void RunRegressions()
        {
            var audits = new Action[]
            {
                Run, T49AuditV1129.Run, T48AuditV1129.Run, T47AuditV1129.Run, T46AuditV1129.Run, T45AuditV1129.Run, T44AuditV1129.Run,
                T43AuditV1129.Run, T42AuditV1129.Run, T40AuditV1129.Run, PartyRewardAuditV1129.Run, RealmGearAuditV1129.Run,
                BatfixAuditV1129.Run, LeagueAuditV1129S2C.Run, SandboxAuditV1129S5.Run,
                GateAuditV1129S3.Run, FameAuditV1129.Run, AuditV1129S7.Run, StudyAbcAuditV1129.Run
            };
            int failures = 0;
            foreach (var audit in audits)
            {
                try { audit(); }
                catch (Exception error)
                {
                    failures++;
                    Debug.LogError($"{audit.Method.DeclaringType.Name} FAIL: {error}");
                }
            }
            if (failures > 0) throw new InvalidOperationException($"{failures} audits failed.");
            Debug.Log("T50 regressions PASS");
        }

        private static GameState Walkers(GameData data, int count = 3)
        {
            var state = new GameState(data);
            foreach (var (id, name) in new[] { (A, "行者甲"), (B, "行者乙"), (C, "行者丙") }.Take(count))
                state.Disciples.Add(new DiscipleData
                {
                    id = id, name = name, lines = Lines.Select(line => new SkillLine { id = line, rank = "E", cap = "C" }).ToArray()
                });
            return state;
        }

        private static SkillLine LineOf(GameState state, string id, string category) =>
            state.MemberLines(id).SingleOrDefault(line => line.id == category);

        private static void DropLine(GameState state, string id, string category)
        {
            var member = state.Disciples.Find(d => d.id == id);
            member.lines = member.lines.Where(line => line.id != category).ToArray();
        }

        private static SkillLine XpOnly(SkillLine line, int xp, string ceiling)
        {
            var copy = new SkillLine { id = line.id, rank = line.rank, cap = line.cap, progress = line.progress, capProgress = line.capProgress };
            if (RankSystem.IsCombat(line.id)) RankSystem.AddCapProgress(copy, xp, RankSystem.Index(ceiling));
            else RankSystem.AddLifeCapProgress(copy, xp);
            return copy;
        }

        private static bool Same(SkillLine a, SkillLine b) =>
            a.rank == b.rank && a.cap == b.cap && Mathf.Approximately(a.progress, b.progress) && Mathf.Approximately(a.capProgress, b.capProgress);

        private static int Count(GameState state, string art) => LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + art);

        private static bool Near(float a, float b) => Mathf.Abs(a - b) < 1e-4f;

        // ---- Part 1 ----------------------------------------------------------------------------------------------

        private static void SecondC()
        {
            var second = T48ManualSources.IntroC2.Select(MartialArts.Find).ToArray();
            Check(second.Length == 15 && second.All(art => art != null), "15 second C exist");
            foreach (string line in Lines)
            {
                var cs = MartialArts.All.Where(art => art.category == line && art.tier == "C" && art.source != "creation").ToArray();
                Check(cs.Length == 2 && cs.Count(art => T48ManualSources.IntroC.Contains(art.id)) == 1 &&
                    cs.Count(art => T48ManualSources.IntroC2.Contains(art.id)) == 1, $"{line}: exactly 2 C (first + second)");
                var art2 = cs.Single(art => T48ManualSources.IntroC2.Contains(art.id));
                Check(art2.source == "manual" && art2.holders?.Length == 0 && !string.IsNullOrEmpty(art2.desc) &&
                    SkillMastery.Find(art2.id) == null && !GameState.ManualGated(art2.tier) && GameState.ManualClaimXp(art2.tier) == 80,
                    $"{art2.name}: tier C, manual, no holders, not a creation pick, ungated, claim XP 80");
            }
        }

        private static void Names()
        {
            var catalog = new BattleCatalog();
            var taken = new List<(string name, string what)>();
            taken.AddRange(MartialArts.All.Where(art => !T48ManualSources.IntroC2.Contains(art.id)).Select(art => (art.name, "武藝")));
            taken.AddRange(catalog.Skills.Values.Where(skill => !T48ManualSources.IntroC2.Any(id => "mv_" + id == skill.id)).Select(skill => (skill.label, "招式")));
            taken.AddRange(GameState.TechTree.Select(node => (node.name, "藏經閣節點")));
            taken.AddRange(SkillMastery.Skills.Values.Select(skill => (skill.name, "技能")));
            foreach (string line in Lines.Where(RankSystem.IsCombat))
                taken.AddRange(SkillMoveCatalog.MovesFor(line).Select(def => (def.label, "技能招式")));
            taken = taken.Where(entry => !string.IsNullOrEmpty(entry.name)).ToList();
            foreach (string id in T48ManualSources.IntroC2)
            {
                var art = MartialArts.Find(id);
                var clash = taken.Where(entry => entry.name == art.name || (entry.name.Length >= 3 && art.name.Contains(entry.name)) ||
                    (art.name.Length >= 3 && entry.name.Contains(art.name))).ToArray();
                Check(clash.Length == 0, $"{art.name} collides with nothing ({string.Join("、", clash.Select(c => c.what + " " + c.name))})");
                Check(id.StartsWith("c2_") && MartialArts.All.Count(other => other.id == id) == 1 &&
                    MartialArts.All.Count(other => other.name == art.name) == 1, $"{art.name} id {id} unique");
                var first = MartialArts.All.Single(other => other.category == art.category && T48ManualSources.IntroC.Contains(other.id));
                Check(first.name != art.name && !first.name.Contains(art.name) && !art.name.Contains(first.name), $"{art.name} ≠ first C {first.name}");
            }
            Debug.Log($"T50 NAMES checked against {taken.Count} names (arts, moves, 藏經閣 nodes, skills)");
        }

        private static (float power, int qi)? Moves(BattleCatalog catalog, string line, string tier, string slot)
        {
            var moves = MartialArts.All.Where(art => art.category == line && art.tier == tier && art.slot == slot &&
                !T48ManualSources.IsIntroC(art.id) && catalog.Skills.ContainsKey(art.move ?? "")).Select(art => catalog.Skills[art.move]).ToArray();
            return moves.Length == 0 ? null : (moves.Min(move => move.power), moves.Min(move => move.qi));
        }

        private static void CombatValues()
        {
            var catalog = new BattleCatalog();
            // Ultimate-slot B→A step: sword is the only line with both an ultimate B (崤山十三劍) and an ultimate A (劍器渾脫).
            var ultB = Lines.Where(RankSystem.IsCombat).Where(line => Moves(catalog, line, "B", "ultimate") != null).ToArray();
            Check(ultB.SequenceEqual(new[] { "sword" }), "only 劍 has an ultimate-slot B");
            var swordB = Moves(catalog, "sword", "B", "ultimate").Value;
            var swordA = Moves(catalog, "sword", "A", "ultimate").Value;
            var step = (power: swordA.power - swordB.power, qi: swordA.qi - swordB.qi);
            Check(Near(step.power, .08f) && step.qi == 0, $"ultimate B→A step {step.power:0.##}／{step.qi}");
            foreach (var (line, id, source, axis) in Contrast)
            {
                var art = MartialArts.Find(id);
                var first = MartialArts.All.Single(other => other.category == line && T48ManualSources.IntroC.Contains(other.id));
                var firstMove = catalog.Skills[first.move];
                catalog.Skills.TryGetValue(art.move ?? "", out var move);
                Check(move != null && move.label == art.name && art.Combat && art.how == "秘笈：市集舊書攤" &&
                    (art.techniques ?? Array.Empty<string>()).Length == 0 && catalog.Statuses.ContainsKey(move.status),
                    $"{art.name} move resolves, bookstall, no variant");
                Check(art.category != "neigong" || catalog.InternalMoves.Contains(art.move), $"{art.name} inner force follows the line");
                if (source == null)
                {
                    // No contrast on the line at any tier: no ultimate slot, one status／element, all single-target.
                    var lineMoves = MartialArts.All.Where(other => other.category == line && other.Combat && catalog.Skills.ContainsKey(other.move ?? ""))
                        .Select(other => (other, move: catalog.Skills[other.move])).ToArray();
                    Check(lineMoves.Where(entry => entry.other.tier is "B" or "A")
                        .All(entry => entry.other.slot == "skill" && !entry.move.all && entry.move.status == firstMove.status),
                        $"{line}: B/A remains single-target with {firstMove.status}");
                    Check(art.slot == "skill" && Near(move.power, firstMove.power) && move.qi == firstMove.qi && move.status == firstMove.status &&
                        move.element == (line == "fist" ? "土" : "水") && move.all == firstMove.all && move.inner == firstMove.inner,
                        $"{art.name} = first C {first.name} {firstMove.power:0.##}／{firstMove.qi} (B − (A − B), T49 rule)");
                    Debug.Log($"T50 C2 {line}|{art.name}|{id}|{move.power:0.##}|{move.qi}|{move.status}|{move.element}|single|source —|{axis}");
                    continue;
                }
                var src = MartialArts.Find(source);
                var srcMove = catalog.Skills[src.move];
                Check(src.category == line && src.slot == "ultimate" && srcMove.all, $"{line}: contrast source {src.name} ({src.tier}) is an ultimate group move on the line");
                var lineB = Moves(catalog, line, "B", "ultimate");
                var lineA = Moves(catalog, line, "A", "ultimate");
                var bench = lineB ?? (lineA.HasValue ? (lineA.Value.power - step.power, lineA.Value.qi - step.qi) : swordB);
                string benchText = lineB.HasValue ? "同線 B 絕招" : lineA.HasValue ? "同線 A 絕招 − 級距" : "全遊戲 B 絕招（崤山十三劍）";
                float power = bench.power - step.power;
                int qi = bench.qi - step.qi;
                Check(art.slot == "ultimate" && Near(move.power, power) && move.qi == qi && move.status == srcMove.status &&
                    move.element == (line switch
                    {
                        "blade" => "火", "sword" or "hidden" or "music" => "金",
                        "neigong" => "火", "polearm" => "土", _ => srcMove.element
                    }) && move.all == srcMove.all && move.inner == srcMove.inner,
                    $"{art.name} {move.power:0.##}／{move.qi} {move.status} all = {benchText} {bench.power:0.##}／{bench.qi} − step {step.power:0.##}／{step.qi}, kind from {src.name}");
                Check(move.all != firstMove.all, $"{art.name} differs from first C {first.name}: 群打 vs 單體" +
                    (move.status != firstMove.status ? $", status {move.status} vs {firstMove.status}" : ""));
                Debug.Log($"T50 C2 {line}|{art.name}|{id}|{move.power:0.##}|{move.qi}|{move.status}|{move.element}|all|source {src.name}（{src.tier}）|" +
                    $"bench {benchText} {bench.power:0.##}/{bench.qi}|step {step.power:0.##}/{step.qi}|{axis}");
            }
        }

        private static void Production(GameData data)
        {
            foreach (var art in T48ManualSources.IntroC2.Select(MartialArts.Find).Where(art => !art.Combat))
            {
                Check(string.IsNullOrEmpty(art.move) && string.IsNullOrEmpty(art.slot) && art.how == "秘笈：破廟舊經", $"{art.name} production C: no move, 破廟");
                foreach (string member in new[] { Hero, A })
                {
                    var state = Walkers(data);
                    var line = LineOf(state, member, art.category);
                    if (line == null) continue;
                    line.rank = line.cap = "E";
                    line.capProgress = 0;
                    var expected = XpOnly(line, 80, RankSystem.NormalMaxCap);
                    state.StoreRealmManual(art.id);
                    Check(state.StoredManualBlock(member, art.id) == null, $"{art.name} needs no rank ({member})");
                    string result = state.AssignStoredManual(member, art.id);
                    Check(result.StartsWith($"習得《{art.name}》") && result.Contains("上限經驗 +80") &&
                        Same(line, expected) && Count(state, art.id) == 0, $"{art.name} claim = XP 80 only, no cap／rank +1 ({member})");
                    Check(SkillMastery.Find(art.id) == null && state.WorkerProductionBonus(member, art.category) == 0f,
                        $"{art.name} no-cost claim grants no ProductionBonus ({member})");
                }
                Debug.Log($"T50 C2 {art.category}|{art.name}|{art.id}|production|claim XP 80, no move|破廟");
            }
            foreach (var art in T48ManualSources.IntroC2.Select(MartialArts.Find).Where(art => art.Combat))
            {
                var state = Walkers(data);
                state.StoreRealmManual(art.id);
                Check(state.AssignStoredManual(A, art.id).Contains("上限經驗 +80"), $"{art.name} claim XP only");
            }
        }

        // ---- Part 2 ----------------------------------------------------------------------------------------------

        private static void Pools(GameData data)
        {
            var bookstall = RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.MartialStallId);
            var crafts = RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.CraftsStallId);
            var temple = RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.TempleId);
            var martialPool = T48ManualSources.Pool(bookstall.id);
            var craftsPool = T48ManualSources.Pool(crafts.id);
            var shop = martialPool.Concat(craftsPool).ToArray();
            var shrine = T48ManualSources.Pool(temple.id);
            foreach (string id in T48ManualSources.IntroC2)
            {
                var art = MartialArts.Find(id);
                var pool = art.Combat ? shop : shrine;
                var other = art.Combat ? shrine : shop;
                Check(pool.Count(row => row.art == id) == 1 && other.All(row => row.art != id), $"{art.name} in the {(art.Combat ? "書攤" : "破廟")} pool only");
                Check(art.how == (art.Combat ? "秘笈：市集舊書攤" : "秘笈：破廟舊經"), $"{art.name} how text matches its pool");
            }
            foreach (var (name, pool) in new[] { ("書攤", shop), ("破廟", shrine) })
            {
                var arts = pool.Select(row => MartialArts.Find(row.art)).ToArray();
                Check(arts.Any(art => art.tier == "C" && art.Combat) && arts.Any(art => art.tier == "C" && !art.Combat), $"{name} holds combat and production C");
            }
            // V1168: 破廟 21 → 20 (河南府《不良人緝捕術》 is a 諸勢力 art and left the pool).
            Check(shop.Length == 37 && shrine.Length == 20, $"pool sizes 書攤 {shop.Length}（T49 29）／破廟 {shrine.Length}（T49 14）");
            var state = Walkers(data);
            Check(state.RoadChoicesFor(bookstall).Length == 3 && state.RoadChoicesFor(crafts).Length == 3 && state.RoadChoicesFor(temple).Length == 3, "rotation still two titles + exit (3 cards)");
            // Rotation unchanged (T48): first slot = XunStamp % length; a title shows at two consecutive stamps per cycle.
            foreach (var (name, pool) in new[] { ("武學書攤", martialPool), ("雜學書攤", craftsPool), ("破廟", shrine) })
            {
                int longest = 0;
                foreach (var row in pool)
                {
                    int index = Array.IndexOf(pool, row);
                    var shown = Enumerable.Range(0, pool.Length * 2).Where(stamp =>
                        stamp % pool.Length == index || (stamp + 1) % pool.Length == index).ToArray();
                    int gap = shown.Zip(shown.Skip(1), (x, y) => y - x - 1).Max();
                    longest = Math.Max(longest, gap);
                }
                Check(longest == pool.Length - 2, $"{name} worst-case absence {longest} 旬");
                Debug.Log($"T50 ROTATION {name}|pool {pool.Length}|each title shown 2 consecutive 旬 every {pool.Length} 旬|longest gap {longest} 旬");
            }
            foreach (var row in shop.Where(row => T48ManualSources.IntroC2.Contains(row.art)))
            {
                var buyer = Walkers(data);
                var choice = GameState.PoolChoice(row, 0);
                var art = MartialArts.Find(row.art);
                Check(choice.cost.silver == T48ManualSources.PriceCMid && choice.text.Contains($"攤主開價銀兩 {T48ManualSources.PriceCMid}"),
                    $"{art.name} sells at C 中 {T48ManualSources.PriceCMid}");
                int silver = buyer.Silver;
                buyer.Pay(choice.cost);
                buyer.ResolveRoad(choice, true, A, new[] { A });
                Check(Count(buyer, row.art) == 1 && buyer.Silver == silver - choice.cost.silver, $"buy {art.name}");
            }
            foreach (var row in shrine.Where(row => T48ManualSources.IntroC2.Contains(row.art)))
            {
                var reader = Walkers(data);
                var check = GameState.PoolChoice(row, 0);
                Check(check.type == "check" && (check.cost == null || check.cost.silver == 0), $"{row.art} 破廟 is free (check)");
                reader.ResolveRoad(check, false, A);
                Check(Count(reader, row.art) == 0, $"{row.art} 破廟 failure: no manual");
                reader.ResolveRoad(check, true, A);
                Check(Count(reader, row.art) == 1, $"{row.art} 破廟 success stores the manual");
            }
            var b = shop.First(row => MartialArts.Find(row.art).tier == "B");
            Check(GameState.PoolChoice(b, 0).cost.silver == T48ManualSources.PriceBMid, "B still 中 18");
        }

        private static readonly System.Reflection.MethodInfo StableNumber = typeof(GameState).GetMethod("StableFighterNumber",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);

        private static void Sandbox(GameData data)
        {
            var state = new GameState(data);
            int checkedFighters = 0;
            foreach (string line in new[] { "sword", "blade", "fist", "polearm", "hidden", "neigong", "qinggong" })
                foreach (string rank in new[] { "D", "C", "B", "A" })
                    for (int i = 0; i < 6; i++)
                    {
                        var req = new BattleRequest { enemyLeadName = $"t50_npc_{line}_{rank}_{i}", fighterLine = line, fighterRank = rank };
                        var person = state.EncounterFighter(req, 0, req.enemyLeadName, null);
                        string major = line;
                        // Pre-T49 pick: there were no C arts at all, so the seeded pool is every non-C art of the line.
                        var choices = MartialArts.All.Where(a => a.category == major && !string.IsNullOrEmpty(a.move) && a.tier != "C" &&
                            RankSystem.Index(a.tier) <= RankSystem.Index(rank)).ToArray();
                        if (choices.Length == 0)
                            choices = MartialArts.All.Where(a => a.category == major && !string.IsNullOrEmpty(a.move) && a.tier != "C").ToArray();
                        int seed = (int)StableNumber.Invoke(null, new object[] { $"encounter:{req.enemyLeadName}:0" });
                        string expected = choices[seed % choices.Length].id;
                        Check(person.signatureSkills.SequenceEqual(new[] { expected }) && !person.signatureSkills.Any(T48ManualSources.IsIntroC),
                            $"NPC {req.enemyLeadName} keeps its pre-C seeded art {expected}");
                        checkedFighters++;
                    }
            Check(checkedFighters == 7 * 4 * 6, $"sandbox NPC kits exclude both C sets ({checkedFighters} fighters)");
        }

        // ---- Part 3 ----------------------------------------------------------------------------------------------

        private static void ShareSize()
        {
            int share = GameState.ManualShareXp;
            Check(share == RankSystem.CapProgressMaxFor(0) && share == 40, "share size = existing CapProgressMaxFor(E→D) 40");
            Check(80 / share == 2 && 80 % share == 0 && 120 / share == 3 && 120 % share == 0 && 180 / share == 4 && 180 % share == 20,
                "80 → 2, 120 → 3, 180 → 4 + remainder 20 (last share)");
            Check(GameState.ShareRulesStatus == "已確認" && GameState.ManualShareSource.Contains("CapProgressMaxFor"), "share size and faction default marked 已確認 with its source");
        }

        private static void OutingShares(GameData data)
        {
            var lan = MartialArts.Find("lanhua_fuxue"); // A, 120 = 3 shares
            var members = new[] { A, B, C };
            try
            {
                GameState.ShareUiLive = true;
                // Live UI: the duplicate becomes a pending bag; lineless C is not eligible.
                var state = Walkers(data);
                DropLine(state, C, "fist");
                var before = members.Select(id => LineOf(state, id, "fist") is { } line ? JsonUtility.ToJson(line) : null).ToArray();
                string text = state.DuplicateManualXp(lan, A, members);
                var bag = state.PendingShareBags.Single();
                Check(text == "《蘭花拂穴手》秘笈門中已有，不再入庫：改得拳掌經驗 3 份（每份 40，共 120），待你分給同行且習拳掌者（行者甲、行者乙）。",
                    $"live: shares offered, no XP yet: {text}");
                Check(bag.art == "lanhua_fuxue" && bag.source == GameState.ShareOuting && bag.total == 120 && bag.share == 40 && bag.shares == 3 &&
                    bag.eligible.SequenceEqual(new[] { A, B }) && members.Select(id => LineOf(state, id, "fist") is { } l ? JsonUtility.ToJson(l) : null)
                    .SequenceEqual(before), "bag = art, total, size, count, eligible (outing ∩ line); nothing written yet");
                Check(!state.AssignShare(bag, C) && !state.AssignShare(bag, Hero), "lineless or non-outing member cannot receive");
                var ea = XpOnly(LineOf(state, A, "fist"), 80, RankSystem.CreationMaxCap);
                var eb = XpOnly(LineOf(state, B, "fist"), 40, RankSystem.CreationMaxCap);
                Check(state.AssignShare(bag, A) && state.AssignShare(bag, A) && state.AssignShare(bag, B) && !state.AssignShare(bag, B) &&
                    GameState.RemainingShares(bag) == 0, "assign 2 + 1, no fourth share");
                string result = state.ResolveShareBag(bag);
                Check(result == "《蘭花拂穴手》秘笈門中已有，不再入庫：玩家將 3 份拳掌經驗（每份 40，共 120）分給 行者甲 2 份（80 點）、行者乙 1 份（40 點）。" &&
                    Same(LineOf(state, A, "fist"), ea) && Same(LineOf(state, B, "fist"), eb) && state.PendingShareBags.Length == 0,
                    $"assigned XP written, message lists shares and XP: {result}");
                Debug.Log($"T50 SHARE SAMPLE {result}");

                // 180 (S): 4 shares + 20 remainder rides on the last share.
                var s = MartialArts.Find("yinglong_zhang");
                var full = Walkers(data);
                full.DuplicateManualXp(s, A, members);
                var bag180 = full.PendingShareBags.Single();
                var eb180 = XpOnly(LineOf(full, B, "fist"), 60, RankSystem.CreationMaxCap);
                full.AssignShare(bag180, A); full.AssignShare(bag180, A); full.AssignShare(bag180, C); full.AssignShare(bag180, B);
                string r180 = full.ResolveShareBag(bag180);
                Check(bag180.shares == 4 && r180.Contains("行者乙 1 份（60 點，含餘數 20）") && r180.Contains("共 180") && Same(LineOf(full, B, "fist"), eb180),
                    $"remainder on the last share: {r180}");
                Debug.Log($"T50 SHARE SAMPLE {r180}");

                // Partial: the unassigned shares fall back to the T49 even split among the eligible.
                var partial = Walkers(data);
                partial.DuplicateManualXp(s, A, members);
                var bagP = partial.PendingShareBags.Single();
                partial.AssignShare(bagP, A); partial.AssignShare(bagP, A); partial.AssignShare(bagP, A);
                string rP = partial.ResolveShareBag(bagP);
                Check(rP == $"《{s.name}》秘笈門中已有，不再入庫：玩家將 3 份拳掌經驗（每份 40，共 120）分給 行者甲 3 份（120 點）；" +
                    "未分配的 1 份（共 60 點）依門規平分給同行且習拳掌者：行者甲 20、行者乙 20、行者丙 20。", $"leftover (1 share + remainder) → fallback split: {rP}");
                Debug.Log($"T50 SHARE SAMPLE {rP}");

                // Close without assigning (「不分配」 = reset + resolve) equals the sim fallback.
                var closed = Walkers(data);
                closed.DuplicateManualXp(lan, A, members);
                var bagC = closed.PendingShareBags.Single();
                closed.AssignShare(bagC, B);
                GameState.ResetShares(bagC);
                string rC = closed.ResolveShareBag(bagC);
                GameState.ShareUiLive = false;
                var sim = Walkers(data);
                string rS = sim.DuplicateManualXp(lan, A, members);
                Check(rC == rS && rS == "《蘭花拂穴手》秘笈門中已有，不再入庫：未分配的 3 份（共 120 點）依門規平分給同行且習拳掌者：行者甲 40、行者乙 40、行者丙 40。" &&
                    members.All(id => Same(LineOf(closed, id, "fist"), LineOf(sim, id, "fist"))) && sim.PendingShareBags.Length == 0,
                    "close-without-assign = sim fallback = T49 OutingCapRewards split");

                // Ceiling: disciple A+ (CreationMaxCap), 掌門 SS.
                GameState.ShareUiLive = true;
                var capped = Walkers(data);
                var top = LineOf(capped, B, "fist");
                top.rank = top.cap = RankSystem.CreationMaxCap;
                top.capProgress = 0;
                capped.DuplicateManualXp(lan, A, new[] { Hero, B });
                var bagK = capped.PendingShareBags.Single();
                capped.AssignShare(bagK, B); capped.AssignShare(bagK, Hero); capped.AssignShare(bagK, Hero);
                var heroLine = LineOf(capped, Hero, "fist");
                var heroExpected = XpOnly(heroLine, 80, RankSystem.NormalMaxCap);
                string rK = capped.ResolveShareBag(bagK);
                Check(rK.Contains("行者乙 1 份（40 點，可用 0）") && Same(heroLine, heroExpected) && top.cap == RankSystem.CreationMaxCap,
                    $"ceilings: disciple A+, 掌門 SS: {rK}");

                // Empty eligible set: nobody on the outing trains the line → no XP, no bag, logged.
                var empty = Walkers(data);
                foreach (string id in members) DropLine(empty, id, "fist");
                string rE = empty.DuplicateManualXp(lan, A, members);
                Check(rE == "《蘭花拂穴手》秘笈門中已有，不再入庫：同行者無人習拳掌，120 點經驗無人可得。" && empty.PendingShareBags.Length == 0, "empty eligible set: nothing granted");

                // Real flow: 秘境 duplicate goes to a bag; the warehouse keeps one copy.
                var realm = Walkers(data);
                var site = RealmContent.Treasure("tr_suzhou_villa");
                realm.ClaimTreasure(site, A, members, _ => 1);
                var lanhuaReward = site.rewards.Single(effect => effect.key == "art" && effect.@ref == "lanhua_fuxue");
                var lines = realm.GrantRealmRewards(new[] { lanhuaReward }, A, members, _ => 1);
                Check(Count(realm, "lanhua_fuxue") == 1 && realm.PendingShareBags.Length == 1 && lines.Any(line => line.Contains("待你分給同行且習拳掌者")),
                    "秘境 duplicate → pending bag (UI hosted by the 庫房 page after the result)");
                // Direct learn of an already known art and first copy unchanged.
                var fresh = Walkers(data);
                Check(fresh.StoreOrConvertManual("tiexian_quan", A, members) == "《鐵線拳》秘笈 ×1 收入庫房。" && fresh.PendingShareBags.Length == 0, "first copy still to the warehouse");
            }
            finally { GameState.ShareUiLive = false; }
        }

        private static GameState Conquest(GameData data)
        {
            var conquest = Walkers(data);
            conquest.Disciples.RemoveAll(d => d.id != A && d.id != B && d.id != C); // only the three test walkers + 掌門
            conquest.Story.mapNode = "xiaoshan";
            conquest.RegisterHomeTerritory();
            conquest.StoreRealmManual("luohan_quan");
            conquest.Story.heldNodes = (conquest.Story.heldNodes ?? Array.Empty<string>()).Append("songshan").ToArray();
            return conquest;
        }

        private static void FactionShares(GameData data)
        {
            try
            {
                // Sim／AI default: all 80 to the in-sect member highest on 拳掌; lineless cannot receive.
                GameState.ShareUiLive = false;
                var sim = Conquest(data);
                LineOf(sim, Hero, "fist").rank = "E";
                LineOf(sim, B, "fist").rank = "B";
                DropLine(sim, C, "fist");
                var expected = XpOnly(LineOf(sim, B, "fist"), 80, RankSystem.CreationMaxCap);
                var lines = sim.GrantFactionUltimates();
                Check(Count(sim, "luohan_quan") == 1 && sim.PendingShareBags.Length == 0 && Same(LineOf(sim, B, "fist"), expected) &&
                    lines.Contains("《伏虎羅漢拳》秘笈門中已有，不再入庫：未分配的 2 份（共 80 點）依門規給門中拳掌階位最高的 行者乙（B）。") &&
                    !lines.Any(line => line.Contains("不發經驗")), "conquest sim default: highest on the line, no second copy, old no-XP log replaced");
                // Tie: 掌門 first (庫房 order).
                var tie = Conquest(data);
                foreach (string id in new[] { Hero, A, B, C }) LineOf(tie, id, "fist").rank = "C";
                Check(tie.GrantFactionUltimates().Any(line => line.Contains($"依門規給門中拳掌階位最高的 {tie.Protagonist.name}（C）")), "tie → 掌門 first");
                // Nobody trains the line.
                var none = Conquest(data);
                none.Protagonist.lines = none.Protagonist.lines.Where(line => line.id != "fist").ToArray();
                foreach (string id in new[] { A, B, C }) DropLine(none, id, "fist");
                var noneLines = none.GrantFactionUltimates();
                Check(noneLines.Contains("《伏虎羅漢拳》秘笈門中已有，不再入庫：門中無人習拳掌，80 點經驗無人可得。"),
                    $"faction: nobody on the line → nothing ({string.Join(" | ", noneLines)}; disciples {none.Disciples.Count})");

                // Live UI: shares assignable to any in-sect member who trains the line (no outing needed).
                GameState.ShareUiLive = true;
                var live = Conquest(data);
                DropLine(live, C, "fist");
                live.GrantFactionUltimates();
                var bag = live.PendingShareBags.Single();
                Check(bag.source == GameState.ShareFaction && bag.eligible.SequenceEqual(new[] { Hero, A, B }) && bag.shares == 2 && Count(live, "luohan_quan") == 1,
                    "faction bag: eligible = every in-sect member with the line (掌門 first), lineless excluded");
                Check(!live.AssignShare(bag, C), "lineless member cannot receive");
                var ea = XpOnly(LineOf(live, A, "fist"), 80, RankSystem.CreationMaxCap);
                live.AssignShare(live.PendingShareBags.Single(), A);
                live.AssignShare(bag, A);
                string result = live.ResolveShareBag(bag);
                Check(result == "《伏虎羅漢拳》秘笈門中已有，不再入庫：玩家將 2 份拳掌經驗（每份 40，共 80）分給 行者甲 2 份（80 點）。" && Same(LineOf(live, A, "fist"), ea),
                    $"faction shares assigned: {result}");
                Debug.Log($"T50 FACTION SAMPLE {result}");
                Debug.Log($"T50 FACTION SAMPLE {lines.First(line => line.StartsWith("《伏虎羅漢拳》"))}");
            }
            finally { GameState.ShareUiLive = false; }
        }

        private static void Settlement(GameData data)
        {
            try
            {
                GameState.ShareUiLive = true;
                var state = Walkers(data);
                state.DuplicateManualXp(MartialArts.Find("tiexian_quan"), A, new[] { A, B });
                var first = new MonthlyReport();
                state.SettlePendingShares(first);
                Check(state.PendingShareBags.Length == 1 && first.Lines.Count == 0, "a new bag survives its first settlement (prompted after the 旬 report)");
                var second = new MonthlyReport();
                state.SettlePendingShares(second);
                Check(state.PendingShareBags.Length == 0 && second.Lines.Single() ==
                    "（逾旬未分配）《鐵線拳》秘笈門中已有，不再入庫：未分配的 2 份（共 80 點）依門規平分給同行且習拳掌者：行者甲 40、行者乙 40。",
                    "left unassigned over a second settlement → fallback written and logged");
            }
            finally { GameState.ShareUiLive = false; }
        }

        private static void OldSave(GameData data)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", $"t50-{Guid.NewGuid():N}.json");
            try
            {
                // Old save: first-C manuals in the warehouse and no share field at all.
                var previous = Walkers(data);
                previous.StoreRealmManual("c_changquan");
                previous.StoreRealmManual("c_bencao");
                Check(previous.Save(path), "write fixture");
                string json = File.ReadAllText(path);
                string old = Regex.Replace(json, @",\s*""manualShareBags"":\s*\[\s*\]", "");
                if (old == json) old = Regex.Replace(json, @"""manualShareBags"":\s*\[\s*\]\s*,", "");
                Check(old != json && !old.Contains("manualShareBags"), "fixture stripped to the pre-T50 shape");
                File.WriteAllText(path, old);
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.PendingShareBags.Length == 0 && Count(loaded, "c_changquan") == 1 && Count(loaded, "c_bencao") == 1,
                    "old save loads: nothing pending, first-C stock intact");
                Check(loaded.AssignStoredManual(Hero, "c_changquan").Contains("上限經驗 +80"), "loaded first C claims as XP only");

                // A pending bag round-trips with art, total, size, count, assignments and eligible ids.
                GameState.ShareUiLive = true;
                var pending = Walkers(data);
                pending.DuplicateManualXp(MartialArts.Find("lanhua_fuxue"), A, new[] { A, B });
                pending.AssignShare(pending.PendingShareBags[0], B);
                Check(pending.Save(path), "write pending fixture");
                var back = GameState.LoadSave(data, path);
                var bag = back.PendingShareBags.Single();
                Check(bag.art == "lanhua_fuxue" && bag.total == 120 && bag.share == 40 && bag.shares == 3 && GameState.RemainingShares(bag) == 2 &&
                    bag.eligible.SequenceEqual(new[] { A, B }) && bag.assigned.SequenceEqual(new[] { 0, 1 }) && bag.source == GameState.ShareOuting && bag.worker == A,
                    "pending bag persists across save／load");
                Check(back.ResolveShareBag(bag).Contains("分給 行者乙 1 份（40 點）") && back.PendingShareBags.Length == 0, "loaded bag resolves");
            }
            finally
            {
                GameState.ShareUiLive = false;
                File.Delete(path);
            }
        }

        private static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException("[T50] " + label);
            Debug.Log("[T50] OK " + label);
        }
    }
}
#endif
