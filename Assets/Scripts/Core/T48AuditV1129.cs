#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>v1129 T48: low-tier claims give XP only, duplicates become outing XP, B manuals on the bookstall／破廟.</summary>
    public static class T48AuditV1129
    {
        private const string Hero = GameState.HeroId;
        private const string Walker = "t48_walker", Second = "t48_second";
        private static readonly string[] Lines =
        {
            "fist", "blade", "sword", "hidden", "qinggong", "neigong", "polearm", "music",
            "medicine", "alchemy", "forging", "commerce", "farming", "construction", "teaching"
        };

        public static void Run()
        {
            var data = GameData.Load();
            LowTierClaims(data);
            HighTierClaims(data);
            Duplicates(data);
            NoPartySources(data);
            ShopAndRoad(data);
            Tables();
            Gaps();
            OldSave(data);
            Check(Mathf.Approximately(SiegeTuning.AttackStrengthRatioMin, .72f), "attack strength gate is 0.72");
            Debug.Log("T48 PASS");
        }

        public static void RunRegressions()
        {
            var audits = new Action[]
            {
                Run, T47AuditV1129.Run, T46AuditV1129.Run, T45AuditV1129.Run, T44AuditV1129.Run,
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
            Debug.Log("T48 regressions PASS");
        }

        private static GameState WithWalkers(GameData data)
        {
            var state = new GameState(data);
            foreach (var (id, name) in new[] { (Walker, "行者甲"), (Second, "行者乙") })
                state.Disciples.Add(new DiscipleData
                {
                    id = id, name = name,
                    lines = Lines.Take(8).Select(line => new SkillLine { id = line, rank = "E", cap = "C" }).ToArray()
                });
            return state;
        }

        private static SkillLine LineOf(GameState state, string id, string category) =>
            state.MemberLines(id).Single(line => line.id == category);

        private static SkillLine XpOnly(SkillLine line, int xp)
        {
            var copy = new SkillLine { id = line.id, rank = line.rank, cap = line.cap, progress = line.progress, capProgress = line.capProgress };
            if (RankSystem.IsCombat(line.id)) RankSystem.AddCapProgress(copy, xp, RankSystem.Index(RankSystem.NormalMaxCap));
            else RankSystem.AddLifeCapProgress(copy, xp);
            return copy;
        }

        private static bool Same(SkillLine a, SkillLine b) =>
            a.rank == b.rank && a.cap == b.cap && Mathf.Approximately(a.progress, b.progress) && Mathf.Approximately(a.capProgress, b.capProgress);

        private static int Count(GameState state, string art) => LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + art);

        private static void LowTierClaims(GameData data)
        {
            var art = MartialArts.Find("pojun_zhanyue");
            string original = art.tier;
            try
            {
                foreach (string tier in new[] { "E", "D", "C", "B" })
                {
                    art.tier = tier;
                    Check(!GameState.ManualGated(tier) && GameState.ManualClaimXp(tier) == 80, $"{tier} ungated, 80 XP bucket");
                    foreach (string member in new[] { Hero, Walker })
                    {
                        var state = WithWalkers(data);
                        var line = LineOf(state, member, art.category);
                        line.rank = "E";
                        line.cap = "E";
                        var expected = XpOnly(line, 80);
                        state.StoreRealmManual(art.id);
                        Check(state.StoredManualBlock(member, art.id) == null, $"{tier} needs no rank ({member})");
                        string result = state.AssignStoredManual(member, art.id);
                        Check(result == $"習得《{art.name}》（刀上限經驗 +80，上限升至 D）" &&
                            Same(line, expected) && Count(state, art.id) == 0 &&
                            (member == Hero ? state.KnowsArt(art.id) : state.ArtsOf(state.Disciples.Find(d => d.id == member)).Contains(art)),
                            $"{tier} claim is XP only ({member}): {result}");
                        Check(state.StoredManualBlock(member, art.id) == "庫房沒有這份秘笈。", $"{tier} stock consumed");
                        state.StoreRealmManual(art.id);
                        Check(state.AssignStoredManual(member, art.id) == "此人已習得此藝，秘笈仍存庫房。" && Count(state, art.id) == 1,
                            $"{tier} already-known still refuses");
                    }
                }
            }
            finally { art.tier = original; }

            // Real B manual and production B: no gate, XP only; lineless production keeps T-46 (record only).
            var real = WithWalkers(data);
            var fist = LineOf(real, Walker, "fist");
            var before = XpOnly(fist, 80);
            real.StoreRealmManual("tiexian_quan");
            Check(real.AssignStoredManual(Walker, "tiexian_quan").Contains("上限經驗 +80") && Same(fist, before), "鐵線拳 claim XP only");
            real.StoreRealmManual("jinchuang");
            Check(real.AssignStoredManual(Walker, "jinchuang") == "習得《金創接骨術》" &&
                real.Disciples.Find(d => d.id == Walker).lines.All(line => line.id != "medicine"), "lineless production B records only");
            var medic = WithWalkers(data);
            var walker = medic.Disciples.Find(d => d.id == Walker);
            walker.lines = walker.lines.Append(new SkillLine { id = "medicine", rank = "E", cap = "E" }).ToArray();
            var medLine = LineOf(medic, Walker, "medicine");
            var medExpected = XpOnly(medLine, 80);
            medic.StoreRealmManual("jinchuang");
            Check(medic.AssignStoredManual(Walker, "jinchuang").Contains("上限經驗 +80") && Same(medLine, medExpected),
                "production B with line: XP only, no +1");
            var noLine = WithWalkers(data);
            noLine.Disciples.Find(d => d.id == Walker).lines = new[] { new SkillLine { id = "sword", rank = "E", cap = "E" } };
            noLine.StoreRealmManual("tiexian_quan");
            Check(noLine.AssignStoredManual(Walker, "tiexian_quan") == "此人未習拳掌，秘笈仍存庫房。" && Count(noLine, "tiexian_quan") == 1,
                "combat B still needs the combat line");
        }

        private static void HighTierClaims(GameData data)
        {
            var art = MartialArts.Find("pojun_zhanyue");
            string original = art.tier;
            var cases = new[] { ("A", "B", 120), ("A+", "A", 120), ("S", "A", 180), ("SS", "S", 180) };
            try
            {
                foreach (var (tier, required, xp) in cases)
                {
                    art.tier = tier;
                    Check(GameState.ManualGated(tier) && GameState.ManualRequiredRank(tier) == required && GameState.ManualClaimXp(tier) == xp,
                        $"{tier} keeps T-47 gate {required}");
                    var state = new GameState(data);
                    var line = LineOf(state, Hero, art.category);
                    int threshold = RankSystem.Index(required);
                    line.rank = RankSystem.At(threshold - 1);
                    line.cap = RankSystem.At(threshold);
                    state.StoreRealmManual(art.id);
                    string reason = $"刀需達 {required}（目前 {line.rank}），秘笈仍存庫房。";
                    Check(state.AssignStoredManual(Hero, art.id) == reason && Count(state, art.id) == 1 && !state.KnowsArt(art.id),
                        $"{tier} below threshold stays in the warehouse");
                    line.rank = line.cap = RankSystem.At(threshold);
                    line.capProgress = 0;
                    var expected = XpOnly(line, xp);
                    string result = state.AssignStoredManual(Hero, art.id);
                    Check(result.StartsWith($"習得《{art.name}》") && result.Contains($"上限經驗 +{xp}") &&
                        Count(state, art.id) == 0 && Same(line, expected),
                        $"{tier} at threshold: XP only ({result})");
                }
            }
            finally { art.tier = original; }
        }

        private static void Duplicates(GameData data)
        {
            var site = RealmContent.Treasure("tr_suzhou_villa");
            var art = MartialArts.Find("lanhua_fuxue");
            var state = WithWalkers(data);
            var party = new[] { Walker, Second };
            state.ClaimTreasure(site, Walker, party, _ => 1);
            Check(Count(state, art.id) == 1, "first 秘境 copy goes to the warehouse");
            var a = LineOf(state, Walker, "fist");
            var b = LineOf(state, Second, "fist");
            // v1129 T49／T50: the duplicate's claim XP becomes shares; with no picker (audit) the fallback is the
            // OutingCapRewards even split among members who train the line: two members → 60 each.
            var ea = XpOnly(a, 60);
            var eb = XpOnly(b, 60);
            var lines = state.GrantRealmRewards(site.rewards, Walker, party, _ => 1);
            string expected = "《蘭花拂穴手》秘笈門中已有，不再入庫：未分配的 3 份（共 120 點）依門規平分給同行且習拳掌者：行者甲 60、行者乙 60。";
            Check(Count(state, art.id) == 1 && lines.Contains(expected) && Same(a, ea) && Same(b, eb), "second 秘境 copy → party XP, no stack");

            // Road visit (琴叟) with a two-person patrol, after the art was already claimed (not in the warehouse any more).
            var road = RealmContent.Data.roadEvents.Single(entry => entry.id == "road_qin_elder");
            var patrol = WithWalkers(data);
            patrol.ResolveRoad(road.choices[0], true, Walker, party);
            var music = LineOf(patrol, Walker, "music");
            music.rank = "C";
            Check(patrol.AssignStoredManual(Walker, "pingsha_luoyan").StartsWith("習得《平沙落雁》") && Count(patrol, "pingsha_luoyan") == 0,
                "first 琴叟 copy claimed");
            var other = LineOf(patrol, Second, "music");
            var otherExpected = XpOnly(other, 40);
            lines = patrol.ResolveRoad(road.choices[1], true, Walker, party);
            Check(Count(patrol, "pingsha_luoyan") == 0 && Same(other, otherExpected) &&
                lines.Any(line => line.Contains("未分配的 2 份（共 80 點）依門規平分給同行且習音律者：行者甲 40、行者乙 40")), "already-claimed art → patrol XP (split)");
            Check(patrol.RoadImpact(road.choices[0], Walker, party).Contains("《平沙落雁》門中已有：音律經驗 2 份（每份 40，共 80），由你分給同行且習音律者（未分則平分）"),
                "impact line shows the split");

            // A disciple who learned it elsewhere counts as 已取得.
            var learned = WithWalkers(data);
            learned.Disciples.Find(d => d.id == Second).learnedArts = new[] { "tiexian_quan" };
            Check(learned.SectObtainedManual("tiexian_quan") && !learned.SectObtainedManual("yangxin_jue"), "learnedArts predicate");
            Check(!learned.SectObtainedManual("xiaoshan13"), "創角 picks are not 已取得");
        }

        private static void NoPartySources(GameData data)
        {
            // 琴叟: a road visit always has the patrol worker; with no listed party the worker alone gets the XP.
            var road = RealmContent.Data.roadEvents.Single(entry => entry.id == "road_qin_elder");
            var solo = WithWalkers(data);
            solo.StoreRealmManual("pingsha_luoyan");
            var hero = LineOf(solo, Hero, "music");
            var heroExpected = XpOnly(hero, 80);
            var lines = solo.ResolveRoad(road.choices[0], true);
            Check(Count(solo, "pingsha_luoyan") == 1 && Same(hero, heroExpected) &&
                lines.Any(line => line.Contains($"未分配的 2 份（共 80 點）依門規全數給 {solo.Protagonist.name}")), "琴叟 solo patrol → worker XP");

            // 征服勢力: no warehouse stack; v1129 T50: the XP becomes shares for any in-sect member who trains the line,
            // default (no picker) = the member highest on that line.
            var conquest = new GameState(data);
            conquest.Story.mapNode = "xiaoshan";
            conquest.RegisterHomeTerritory();
            conquest.StoreRealmManual("luohan_quan");
            conquest.Story.heldNodes = (conquest.Story.heldNodes ?? Array.Empty<string>()).Append("songshan").ToArray();
            lines = conquest.GrantFactionUltimates();
            Check(Count(conquest, "luohan_quan") == 1 && conquest.FactionUltimateIssued("luohan_quan") &&
                Count(conquest, "art_dc7742b0") == 1 &&
                lines.Any(line => line.StartsWith("《伏虎羅漢拳》秘笈門中已有，不再入庫：未分配的 2 份（共 80 點）依門規給門中拳掌階位最高的 ")) &&
                lines.Any(line => line.StartsWith("門派武學：") && !line.Contains("伏虎羅漢拳")), "征服勢力 duplicate: no stack, shares → highest on the line, logged");
        }

        private static void ShopAndRoad(GameData data)
        {
            var bookstall = RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.MartialStallId);
            var crafts = RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.CraftsStallId);
            var temple = RealmContent.Data.roadEvents.Single(entry => entry.id == T48ManualSources.TempleId);
            var shopPool = T48ManualSources.Pool(bookstall.id);
            var craftsPool = T48ManualSources.Pool(crafts.id);
            var templePool = T48ManualSources.Pool(temple.id);
            Check(shopPool.Any(row => row.art == "tiexian_quan") && shopPool.Any(row => row.art == "yangxin_jue"), "鐵線拳／養心訣 on the bookstall");
            Check(shopPool.Concat(craftsPool).Concat(templePool).All(row => MartialArts.Find(row.art)?.tier is "B" or "C"), "pools hold B arts and the T49 C 入門冊");

            var state = WithWalkers(data);
            var offered = state.RoadChoicesFor(bookstall);
            int start = Math.Abs(state.XunStamp) % shopPool.Length;
            Check(offered.Length == 3 && offered[0].successEffects[0].@ref == shopPool[start].art &&
                offered[1].successEffects[0].@ref == shopPool[(start + 1) % shopPool.Length].art && offered[2] == bookstall.choices[0],
                "bookstall shows two rotating manuals + exit");
            Check(state.RoadChoicesFor(temple).Length == 3 && state.RoadChoicesFor(temple)[0].attr == "wit" &&
                state.RoadChoicesFor(temple)[1].attr == "qi", "破廟 shows two checks + exit");
            Check(state.RoadChoicesFor(RealmContent.Data.roadEvents.Single(entry => entry.id == "road_tiger")).Length == 2, "other roads unchanged");

            foreach (var row in shopPool.Concat(craftsPool))
            {
                var buyer = WithWalkers(data);
                // Each 旬 the stall's first slot moves one row, so every row is offered within pool-length 旬.
                var pool = T48ManualSources.Pool(row.channel);
                Check(Enumerable.Range(state.XunStamp, pool.Length).Any(stamp => pool[stamp % pool.Length].art == row.art),
                    $"{row.art} rotates onto the bookstall");
                var choice = GameState.PoolChoice(row, 0);
                Check(choice.type == "plain" && choice.cost.silver == T48ManualSources.BookstallPrice(MartialArts.Find(row.art).tier),
                    $"{row.art} priced from the T49 table");
                bool owned = buyer.SectObtainedManual(row.art);
                int silver = buyer.Silver;
                buyer.Pay(choice.cost);
                buyer.ResolveRoad(choice, true, Walker, new[] { Walker });
                Check(Count(buyer, row.art) == (owned ? 0 : 1) && buyer.Silver == silver - choice.cost.silver, $"buy {row.art}");
                if (owned) buyer.StoreRealmManual(row.art);
                var art = MartialArts.Find(row.art);
                var line = buyer.MemberLines(Walker).FirstOrDefault(entry => entry.id == art.category);
                var lines = buyer.ResolveRoad(choice, true, Walker, new[] { Walker });
                Check(Count(buyer, row.art) == 1 && lines.Any(text => text.Contains(line == null
                    ? $"同行者無人習{EffectText.LineName(art.category)}，80 點經驗無人可得" : "未分配的 2 份（共 80 點）依門規全數給 行者甲")),
                    $"duplicate buy {row.art} → buyer XP");
            }
            var reader = WithWalkers(data);
            var check = reader.RoadChoicesFor(temple)[0];
            reader.ResolveRoad(check, false, Walker);
            Check(Count(reader, check.successEffects[0].@ref) == 0, "破廟 failure gives no manual");
            reader.ResolveRoad(check, true, Walker);
            Check(Count(reader, check.successEffects[0].@ref) == 1, "破廟 success stores the manual");
        }

        private static void Tables()
        {
            var roads = RealmContent.Data.roadEvents;
            var qin = roads.Single(entry => entry.id == "road_qin_elder");
            var swordsman = roads.Single(entry => entry.id == "road_wounded_swordsman");
            int copiedPrice = swordsman.choices.Single(choice => choice.label == "贈藥療傷").cost.silver;
            Check(T48ManualSources.LegacyBookstallPrice == copiedPrice, "T48 reference price copied from 贈藥療傷 (T49 tiers replace it)");
            foreach (var (id, weight, copiedFrom, status) in T48ManualSources.Weights)
                Check(roads.Single(entry => entry.id == id).weight == weight && (id == T48ManualSources.TempleId ? weight == qin.weight : weight * 2 == qin.weight) &&
                    status == T48ManualSources.Pending && !string.IsNullOrEmpty(copiedFrom), $"{id} weight derived from the original weight 6");
            Check(T48ManualSources.Rows.All(row => row.status == T48ManualSources.Pending && !string.IsNullOrEmpty(row.copiedFrom) &&
                (T48ManualSources.IsBookstall(row.channel) ? row.value == T48ManualSources.BookstallPrice(MartialArts.Find(row.art).tier) && row.value > copiedPrice
                    : row.value == 0)), "every row sourced, bookstall rows on the T49 tier above the old 6");
            Check(Mathf.Approximately(T48ManualSources.TempleFailureProgress,
                qin.choices[0].failureEffects.Single(effect => effect.key == "progress").value), "破廟 failure copied from 琴叟");
            foreach (var row in T48ManualSources.Rows)
            {
                var art = MartialArts.Find(row.art);
                Debug.Log($"T48 TABLE {art.name}|{row.art}|{row.channel}|{row.value}|{row.copiedFrom}|{row.status}");
            }
        }

        /// <summary>Live warehouse／learn sources reachable by ordinary disciples that this audit can see in data.</summary>
        private static HashSet<string> ManualSources()
        {
            var ids = new HashSet<string>();
            foreach (var road in RealmContent.Data.roadEvents)
                foreach (var choice in road.choices)
                    foreach (var effect in choice.successEffects ?? Array.Empty<GameEffect>())
                        if (effect?.key == "art") ids.Add(effect.@ref);
            foreach (var row in T48ManualSources.Rows) ids.Add(row.art);
            foreach (var site in RealmContent.Data.treasures)
                foreach (var effect in site.rewards)
                    if (effect?.key == "art") ids.Add(effect.@ref);
            foreach (var (_, _, all) in GameState.FactionArtSets())
                foreach (var art in all) ids.Add(art.id);
            return ids;
        }

        private static void Gaps()
        {
            var sources = ManualSources();
            Check(!MartialArts.All.Any(art => art.tier is "D" or "E"), "data still has no E／D arts (T49 added C)");
            foreach (string line in Lines)
            {
                var b = MartialArts.All.Where(art => art.category == line && art.tier == "B").ToArray();
                var sourced = b.Where(art => sources.Contains(art.id)).Select(art => art.name).ToArray();
                var c = MartialArts.All.Where(art => art.category == line && art.tier == "C" && art.source != "creation").ToArray();
                Debug.Log($"T48 GAP {line}|B有來源={string.Join("、", sourced)}|B無來源={string.Join("、", b.Where(art => !sources.Contains(art.id)).Select(art => art.name))}" +
                    $"|C={string.Join("、", c.Select(art => art.name + (sources.Contains(art.id) ? "" : "（無來源）")))}");
                Check(sourced.Length > 0, $"{line} has an ordinary B source after T48");
                Check(c.Length > 0 && c.All(art => sources.Contains(art.id)), $"{line} has a sourced C after T49");
            }
        }

        private static void OldSave(GameData data)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", $"t48-{Guid.NewGuid():N}.json");
            try
            {
                var previous = new GameState(data);
                previous.StoreRealmManual("tiexian_quan");
                previous.StoreRealmManual("lanhua_fuxue");
                previous.LearnArt("pingsha_luoyan");
                foreach (var line in previous.Protagonist.lines) line.rank = line.cap = "E";
                Check(previous.Save(path), "write old-stock fixture");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.KnowsArt("pingsha_luoyan") && Count(loaded, "tiexian_quan") == 1, "old save loads");
                Check(loaded.AssignStoredManual(Hero, "tiexian_quan").Contains("上限經驗 +80") &&
                    loaded.AssignStoredManual(Hero, "lanhua_fuxue") == "拳掌需達 B（目前 E），秘笈仍存庫房。", "old stock uses the new rules");
            }
            finally { File.Delete(path); }
        }

        private static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException("[T48] " + label);
            Debug.Log("[T48] OK " + label);
        }
    }
}
#endif
