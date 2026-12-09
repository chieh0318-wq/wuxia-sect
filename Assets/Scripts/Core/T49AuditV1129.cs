#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T49: one C-tier 入門冊 per line (values derived B − (A − B)), remaining generic B books on the bookstall,
    /// duplicate-manual XP split like OutingCapRewards, bookstall price tiers (default 中, 待裕傑選).
    /// </summary>
    public static class T49AuditV1129
    {
        private const string Hero = GameState.HeroId;
        private const string A = "t49_a", B = "t49_b", C = "t49_c";
        private static readonly string[] Lines =
        {
            "fist", "blade", "sword", "hidden", "qinggong", "neigong", "polearm", "music",
            "medicine", "alchemy", "forging", "commerce", "farming", "construction", "teaching"
        };

        public static void Run()
        {
            var data = GameData.Load();
            NewArts();
            Claims(data);
            Pools(data);
            WiredB(data);
            Excluded();
            Split(data);
            Prices(data);
            OldSave(data);
            Check(Mathf.Approximately(SiegeTuning.AttackStrengthRatioMin, .72f), "attack strength gate is 0.72");
            Debug.Log("T49 PASS");
        }

        public static void RunRegressions()
        {
            var audits = new Action[]
            {
                Run, T48AuditV1129.Run, T47AuditV1129.Run, T46AuditV1129.Run, T45AuditV1129.Run, T44AuditV1129.Run,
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
            Debug.Log("T49 regressions PASS");
        }

        private static GameState Walkers(GameData data, int count = 3, bool allLines = true)
        {
            var state = new GameState(data);
            foreach (var (id, name) in new[] { (A, "行者甲"), (B, "行者乙"), (C, "行者丙") }.Take(count))
                state.Disciples.Add(new DiscipleData
                {
                    id = id, name = name,
                    lines = (allLines ? Lines : Lines.Take(8)).Select(line => new SkillLine { id = line, rank = "E", cap = "C" }).ToArray()
                });
            return state;
        }

        private static SkillLine LineOf(GameState state, string id, string category) =>
            state.MemberLines(id).SingleOrDefault(line => line.id == category);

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

        /// <summary>Skill-slot B／A move power and qi of a line (the benchmark the C arts are derived from).</summary>
        private static (float power, int qi)? SlotMove(BattleCatalog catalog, string line, string tier)
        {
            var moves = MartialArts.All.Where(art => art.category == line && art.tier == tier && art.slot == "skill" &&
                !T48ManualSources.IntroC.Contains(art.id) && catalog.Skills.ContainsKey(art.move ?? "")).Select(art => catalog.Skills[art.move]).ToArray();
            return moves.Length == 0 ? null : (moves.Min(move => move.power), moves.Min(move => move.qi));
        }

        private static void NewArts()
        {
            var elements = new Dictionary<string, string>
            {
                ["fist"] = "木", ["blade"] = "木", ["sword"] = "土", ["hidden"] = "土",
                ["qinggong"] = "土", ["neigong"] = "土", ["polearm"] = "木", ["music"] = "木"
            };
            var catalog = new BattleCatalog();
            var intro = T48ManualSources.IntroC.Select(MartialArts.Find).ToArray();
            Check(intro.All(art => art != null) && intro.Length == 15, "15 C 入門冊 exist");
            // Game-wide skill-slot B→A step, used only where a line has no skill-slot A (音律).
            var steps = Lines.Where(RankSystem.IsCombat).Select(line => (b: SlotMove(catalog, line, "B"), a: SlotMove(catalog, line, "A")))
                .Where(pair => pair.b != null && pair.a != null).Select(pair => (power: pair.a.Value.power - pair.b.Value.power, qi: pair.a.Value.qi - pair.b.Value.qi)).ToArray();
            Check(steps.Length == 7 && steps.All(step => Mathf.Approximately(step.power, steps[0].power) && step.qi == steps[0].qi),
                $"skill-slot B→A step is the same on the 7 lines that have both ({steps[0].power:0.##} power, {steps[0].qi} qi)");
            foreach (string line in Lines)
            {
                var mine = intro.Where(art => art.category == line).ToArray();
                Check(mine.Length >= 1 && mine.All(art => art.tier == "C" && art.source == "manual" && art.holders?.Length == 0 &&
                    !string.IsNullOrEmpty(art.desc) && (art.how.Contains("書攤") || art.how.Contains("破廟")) &&
                    MartialArts.All.Count(other => other.name == art.name) == 1 && MartialArts.All.Count(other => other.id == art.id) == 1),
                    $"{line}: {mine.Length} new C, unique, how names 書攤／破廟");
                foreach (var art in mine)
                {
                    Check(RankSystem.Index(art.tier) == RankSystem.Index("C") && !GameState.ManualGated(art.tier) && GameState.ManualClaimXp(art.tier) == 80,
                        $"{art.name}: tier C accepted, ungated, claim XP 80");
                    Check(SkillMastery.Find(art.id) == null, $"{art.name} is not a creation pick (skills.json untouched)");
                    if (!art.Combat)
                    {
                        Check(string.IsNullOrEmpty(art.move) && string.IsNullOrEmpty(art.slot), $"{art.name} production C has no move");
                        Debug.Log($"T49 C {line}|{art.name}|{art.id}|production|claim XP 80, no move (production bonus only from creation picks)");
                        continue;
                    }
                    var b = SlotMove(catalog, line, "B").Value;
                    var a = SlotMove(catalog, line, "A");
                    var step = a.HasValue ? (power: a.Value.power - b.power, qi: a.Value.qi - b.qi) : steps[0];
                    float power = b.power - step.power;
                    int qi = b.qi - step.qi;
                    var bench = MartialArts.All.First(other => other.category == line && other.tier == "B" && other.slot == "skill");
                    var benchMove = catalog.Skills[bench.move];
                    catalog.Skills.TryGetValue(art.move ?? "", out var move);
                    Check(art.slot == "skill" && move != null && move.label == art.name &&
                        Mathf.Approximately(move.power, power) && move.qi == qi && move.status == benchMove.status && move.element == elements[line] &&
                        move.inner == benchMove.inner && move.all == benchMove.all && catalog.Statuses.ContainsKey(move.status) &&
                        (art.techniques ?? Array.Empty<string>()).Length == 0,
                        $"{art.name} move {power:0.##}/{qi} {move?.status} = B {b.power:0.##}/{b.qi} − step {step.power:0.##}/{step.qi}{(a.HasValue ? "" : "（無技能槽 A，用全遊戲 B→A 級距）")}");
                    Check(catalog.Skills.Values.Count(skill => skill.label == art.name) == 1 &&
                        SkillMoveCatalog.MovesFor(art.category).All(def => def.label != art.name), $"{art.name} move name unique");
                    Check(art.category != "neigong" || catalog.InternalMoves.Contains(art.move), $"{art.name} inner force follows the line");
                    Debug.Log($"T49 C {line}|{art.name}|{art.id}|{move.power:0.##}|{move.qi}|{move.status}|{move.element}|B {bench.name} {b.power:0.##}/{b.qi}|" +
                        $"A {(a.HasValue ? $"{a.Value.power:0.##}/{a.Value.qi}" : "—（全遊戲級距）")}|step {step.power:0.##}/{step.qi}");
                }
            }
        }

        private static void Claims(GameData data)
        {
            foreach (string id in T48ManualSources.IntroC)
            {
                var art = MartialArts.Find(id);
                foreach (string member in new[] { Hero, A })
                {
                    var state = Walkers(data);
                    var line = LineOf(state, member, art.category);
                    if (line == null) continue;
                    line.rank = line.cap = "E";
                    line.capProgress = 0;
                    var expected = XpOnly(line, 80, RankSystem.NormalMaxCap);
                    state.StoreRealmManual(id);
                    Check(state.StoredManualBlock(member, id) == null, $"{art.name} needs no rank ({member})");
                    string result = state.AssignStoredManual(member, id);
                    Check(result.StartsWith($"習得《{art.name}》") && result.Contains("上限經驗 +80") &&
                        Same(line, expected) && Count(state, id) == 0, $"{art.name} claim = XP 80 only ({member}): {result}");
                }
            }
            var lineless = Walkers(data, 1, allLines: false);
            lineless.StoreRealmManual("c_bencao");
            Check(lineless.AssignStoredManual(A, "c_bencao") == "習得《本草辨識》" && Count(lineless, "c_bencao") == 0,
                "lineless production C records only (T-46 rule)");
            lineless.StoreRealmManual("c_changquan");
            lineless.Disciples.Find(d => d.id == A).lines = new[] { new SkillLine { id = "sword", rank = "E", cap = "E" } };
            Check(lineless.AssignStoredManual(A, "c_changquan") == "此人未習拳掌，秘笈仍存庫房。", "combat C still needs its combat line");
        }

        private static void Pools(GameData data)
        {
            var bookstall = RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.CraftsStallId);
            var temple = RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.TempleId);
            var shop = T48ManualSources.Pool(bookstall.id);
            var shrine = T48ManualSources.Pool(temple.id);
            foreach (string id in T48ManualSources.IntroC)
            {
                var art = MartialArts.Find(id);
                var pool = art.Combat ? shrine : shop;
                int index = Array.FindIndex(pool, row => row.art == id);
                Check(index >= 0 && (art.Combat ? !shop.Any(row => row.art == id) : !shrine.Any(row => row.art == id)),
                    $"{art.name} in the {(art.Combat ? "破廟" : "書攤")} pool");
                Check(art.how == (art.Combat ? "秘笈：破廟舊經" : "秘笈：市集舊書攤"), $"{art.name} how text matches its pool");
                // Rotation stays T-48: first slot = XunStamp % length, two titles, so the row shows at stamps ≡ index or index − 1.
                Check(Enumerable.Range(0, pool.Length).Any(stamp => stamp % pool.Length == index), $"{art.name} rotates in within {pool.Length} 旬");
            }
            var state = Walkers(data);
            Check(state.RoadChoicesFor(bookstall).Length == 3 && state.RoadChoicesFor(temple).Length == 3, "still two titles + exit (max 3 cards)");
            foreach (var (name, pool) in new[] { ("書攤", shop), ("破廟", shrine) })
                Debug.Log($"T49 ROTATION {name}|pool {pool.Length}|each title shown 2 consecutive 旬 every {pool.Length} 旬|longest gap {pool.Length - 2} 旬");

            // Buy every production C (default 中 price), duplicate buy → solo XP; read a combat C at the 破廟.
            foreach (var row in shop.Where(row => T48ManualSources.IntroC.Contains(row.art)))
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
                var lines = buyer.ResolveRoad(choice, true, A, new[] { A });
                Check(Count(buyer, row.art) == 1 && lines.Any(text => text.Contains("未分配的 2 份（共 80 點）依門規全數給 行者甲")), $"duplicate {art.name} → solo XP 80 (T50 fallback)");
            }
            foreach (var row in shrine.Where(row => T48ManualSources.IntroC.Contains(row.art)))
            {
                var reader = Walkers(data);
                var check = GameState.PoolChoice(row, 1);
                Check(check.type == "check" && (check.cost == null || check.cost.silver == 0), $"{row.art} 破廟 is free (check)");
                reader.ResolveRoad(check, false, A);
                Check(Count(reader, row.art) == 0, $"{row.art} 破廟 failure: no manual");
                reader.ResolveRoad(check, true, A);
                Check(Count(reader, row.art) == 1, $"{row.art} 破廟 success stores the manual");
            }
        }

        private static readonly string[] NewB = { "kaibei_shou", "jiaodi", "qingping", "jinqian_biao", "zousuo_bu", "guixi", "qimei_gun", "jiedu_san", "sangma" };

        private static void WiredB(GameData data)
        {
            var shop = T48ManualSources.Pool(T48ManualSources.MartialStallId).Concat(T48ManualSources.Pool(T48ManualSources.CraftsStallId)).ToArray();
            foreach (string id in NewB)
            {
                var art = MartialArts.Find(id);
                var row = shop.SingleOrDefault(entry => entry.art == id);
                Check(art?.tier == "B" && art.source == "creation" && row != null, $"{art?.name} on the bookstall");
                var state = Walkers(data);
                bool owned = state.SectObtainedManual(id);
                var choice = GameState.PoolChoice(row, 0);
                Check(choice.cost.silver == T48ManualSources.PriceBMid, $"{art.name} sells at B 中 {T48ManualSources.PriceBMid}");
                state.Pay(choice.cost);
                state.ResolveRoad(choice, true, A, new[] { A });
                if (owned) state.StoreRealmManual(id);
                Check(Count(state, id) == 1, $"{art.name} bought into the warehouse");
                string result = state.AssignStoredManual(A, id);
                Check(result.Contains("上限經驗 +80") && Count(state, id) == 0, $"{art.name} claimable: {result}");
            }
        }

        private static void Excluded()
        {
            var wired = new HashSet<string>(T48ManualSources.Rows.Select(row => row.art));
            foreach (var road in RealmContent.Data.roadEvents)
                foreach (var choice in road.choices)
                    foreach (var effect in choice.successEffects ?? Array.Empty<GameEffect>())
                        if (effect?.key == "art") wired.Add(effect.@ref);
            foreach (var site in RealmContent.Data.treasures)
                foreach (var effect in site.rewards)
                    if (effect?.key == "art") wired.Add(effect.@ref);
            foreach (var (id, reason) in T48ManualSources.Excluded)
            {
                var art = MartialArts.Find(id);
                Check(art?.tier == "B" && !wired.Contains(id) && !string.IsNullOrEmpty(reason), $"{art?.name} stays unwired: {reason}");
                Debug.Log($"T49 EXCLUDED {art.name}|{id}|{reason}");
            }
            var unsourced = MartialArts.All.Where(art => art.tier == "B" && art.source != "creation" &&
                !GameState.IsMinorPowerArt(art.id) && !wired.Contains(art.id) &&
                !GameState.FactionArtSets().Any(set => set.all.Any(entry => entry.id == art.id))).ToArray();
            var unexpected = unsourced.Where(art => !T48ManualSources.Excluded.Any(entry => entry.art == art.id)).ToArray();
            Check(unexpected.Length == 0, "every B left without a source is on the excluded list: " + string.Join("、", unexpected.Select(a => a.id)));
            Debug.Log($"T49 B NO SOURCE|{string.Join("、", unsourced.Select(art => art.name))}");
        }

        /// <summary>
        /// v1129 T50: the T49 even split is now the fallback of the share bag (no live picker in audits). Eligible = members
        /// who train the line, so a lineless member no longer holds a share.
        /// </summary>
        private static void Split(GameData data)
        {
            const string Head = "《鐵線拳》秘笈門中已有，不再入庫：";
            var art = MartialArts.Find("tiexian_quan"); // B, 80 = 2 shares of 40
            // N = 3, uneven: 80 / 3 = 26 each, remainder 2 to the worker (OutingCapRewards rule).
            var state = Walkers(data);
            var members = new[] { A, B, C };
            var before = members.Select(id => XpOnly(LineOf(state, id, "fist"), id == A ? 28 : 26, RankSystem.CreationMaxCap)).ToArray();
            string text = state.DuplicateManualXp(art, A, members);
            Check(text == Head + "未分配的 2 份（共 80 點）依門規平分給同行且習拳掌者：行者甲 28、行者乙 26、行者丙 26。" &&
                members.Select((id, i) => Same(LineOf(state, id, "fist"), before[i])).All(ok => ok), $"N=3 remainder to the worker: {text}");
            var preview = state.OutingCapRewards(80, A, members, preview: true).ToArray();
            Check(preview[0].EndsWith("+28") && preview[1].EndsWith("+26") && preview[2].EndsWith("+26"), "same shares as OutingCapRewards");
            var outside = Walkers(data);
            Check(outside.DuplicateManualXp(art, Hero, new[] { B, C, A }).EndsWith("：行者乙 28、行者丙 26、行者甲 26。"), "remainder to the first member when the worker is not in the party");
            var even = Walkers(data);
            var lan = MartialArts.Find("lanhua_fuxue");
            Check(even.DuplicateManualXp(lan, A, new[] { A, B }) ==
                "《蘭花拂穴手》秘笈門中已有，不再入庫：未分配的 3 份（共 120 點）依門規平分給同行且習拳掌者：行者甲 60、行者乙 60。", "N=2 even split");
            var solo = Walkers(data);
            var soloLine = LineOf(solo, A, "fist");
            var soloExpected = XpOnly(soloLine, 80, RankSystem.CreationMaxCap);
            Check(solo.DuplicateManualXp(art, A, new[] { A }) == Head + "未分配的 2 份（共 80 點）依門規全數給 行者甲。" &&
                Same(soloLine, soloExpected), "N=1 gets the whole 80");
            // T50: a lineless member is not a recipient — the two who train 拳掌 split the 80.
            var lineless = Walkers(data);
            lineless.Disciples.Find(d => d.id == C).lines = new[] { new SkillLine { id = "sword", rank = "E", cap = "E" } };
            Check(lineless.DuplicateManualXp(art, A, members).EndsWith("同行且習拳掌者：行者甲 40、行者乙 40。"), "lineless member excluded from the split");
            var capped = Walkers(data);
            var top = LineOf(capped, B, "fist");
            top.rank = top.cap = RankSystem.CreationMaxCap;
            top.capProgress = 0;
            Check(capped.DuplicateManualXp(lan, A, new[] { A, B }).Contains("行者乙 60（可用 0）"), "per-member ceiling from OutingCapRewards");
            var site = RealmContent.Treasure("tr_suzhou_villa");
            var realm = Walkers(data);
            realm.ClaimTreasure(site, A, members, _ => 1);
            var lines = realm.GrantRealmRewards(site.rewards, A, members, _ => 1);
            Check(lines.Contains("《蘭花拂穴手》秘笈門中已有，不再入庫：未分配的 3 份（共 120 點）依門規平分給同行且習拳掌者：行者甲 40、行者乙 40、行者丙 40。"),
                "秘境 duplicate split three ways");
            var road = RealmContent.Data.roadEvents.Single(entry => entry.id == "road_qin_elder");
            var patrol = Walkers(data);
            patrol.StoreRealmManual("pingsha_luoyan");
            Check(patrol.RoadImpact(road.choices[0], A, members).Contains("《平沙落雁》門中已有：音律經驗 2 份（每份 40，共 80），由你分給同行且習音律者（未分則平分）"),
                "impact preview shows the shares");
            Check(state.DuplicateManualXp(art, null, null) == "《鐵線拳》秘笈門中已有，不再入庫（此來源沒有出行的人，不發經驗）。", "outing call with nobody listed");
            foreach (string sample in new[] { text, even.DuplicateManualXp(lan, A, new[] { A, B }), lineless.DuplicateManualXp(art, A, members) })
                Debug.Log($"T49 SPLIT SAMPLE {sample}");
        }

        private static void Prices(GameData data)
        {
            int income = T48ManualSources.IncomePerXun;
            Check(T48ManualSources.SelectedPriceTier == T48ManualSources.PriceTier.Mid, "default tier = 中 (待裕傑選)");
            Check(T48ManualSources.PriceBLow == 2 * income && T48ManualSources.PriceBMid == 3 * income && T48ManualSources.PriceBHigh == 4 * income &&
                T48ManualSources.PriceCLow == 3 * income / 2 && T48ManualSources.PriceCMid == 2 * income && T48ManualSources.PriceCHigh == 3 * income,
                "tiers are multiples of the per-旬 income");
            Check(T48ManualSources.PriceBLow == data.Start.recruitCost, "B 低 = recruitCost");
            Check(new[] { T48ManualSources.PriceCLow, T48ManualSources.PriceBLow }.All(price => price > T48ManualSources.LegacyBookstallPrice),
                "every tier is dearer than the T48 6 兩");
            var shop = T48ManualSources.Pool(T48ManualSources.CraftsStallId);
            foreach (var row in new[] { shop.First(entry => MartialArts.Find(entry.art).tier == "B"), shop.First(entry => MartialArts.Find(entry.art).tier == "C") })
            {
                var prices = new[] { T48ManualSources.PriceTier.Low, T48ManualSources.PriceTier.Mid, T48ManualSources.PriceTier.High }
                    .Select(tier => GameState.PoolChoice(row, 0, tier)).ToArray();
                Check(prices[0].cost.silver < prices[1].cost.silver && prices[1].cost.silver < prices[2].cost.silver &&
                    prices.All(choice => choice.text.Contains($"攤主開價銀兩 {choice.cost.silver}")) &&
                    GameState.PoolChoice(row, 0).cost.silver == prices[1].cost.silver && row.value == prices[1].cost.silver,
                    $"{row.art}: switching the tier changes cost and text ({string.Join("/", prices.Select(p => p.cost.silver))})");
            }
            var state = new GameState(data);
            var offered = state.RoadChoicesFor(RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.CraftsStallId));
            Check(offered.Take(2).All(choice => choice.cost.silver == T48ManualSources.BookstallPrice(MartialArts.Find(choice.successEffects[0].@ref).tier)),
                "the live road event reads the constants");
            Debug.Log($"T49 PRICE C {T48ManualSources.PriceCLow}/{T48ManualSources.PriceCMid}/{T48ManualSources.PriceCHigh} B {T48ManualSources.PriceBLow}/{T48ManualSources.PriceBMid}/{T48ManualSources.PriceBHigh} default {T48ManualSources.SelectedPriceTier}");
        }

        private static void OldSave(GameData data)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", $"t49-{Guid.NewGuid():N}.json");
            try
            {
                var previous = new GameState(data);
                previous.StoreRealmManual("tiexian_quan");
                previous.StoreRealmManual("c_changquan");
                previous.LearnArt("pingsha_luoyan");
                Check(previous.Save(path), "write fixture");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.KnowsArt("pingsha_luoyan") && Count(loaded, "tiexian_quan") == 1 && Count(loaded, "c_changquan") == 1, "save loads with C stock");
                Check(loaded.AssignStoredManual(Hero, "c_changquan").Contains("上限經驗 +80"), "loaded C stock claims as XP only");
            }
            finally { File.Delete(path); }
        }

        private static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException("[T49] " + label);
            Debug.Log("[T49] OK " + label);
        }
    }
}
#endif
