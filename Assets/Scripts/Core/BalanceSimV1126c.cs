#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1126c PA3 (editor only): balance simulation. Plays the REAL <see cref="GameState"/> month by month — month-end
    /// tick (<see cref="GameState.EndMonth"/>: building income, upkeep, trade, held nodes, faction AI, raids), the real
    /// action data from actions.json (cost, AP, reputation × assignment quality), <see cref="GameState.TrainMartial"/>,
    /// <see cref="GameState.Research"/>, diplomacy actions, campaigns, master duels — under scripted play styles.
    /// Entry point: Wuxia.EditorTools.BalanceSimV1126c.Run (Assets/Editor). Output: v1126c2_balance_sim.md/.csv.
    /// Env: WUXIA_SIM_TAG (file suffix, e.g. "old"), WUXIA_SIM_YEARS (default 15), WUXIA_SIM_SEEDS (default 20).
    /// </summary>
    public static class BalanceSimCore
    {
        internal static readonly string[] Styles = { "balanced", "martial", "merchant", "diplomat", "conqueror" };
        private static readonly string[] StyleNames = { "均衡經營", "武學速成", "經商致富", "合縱外交", "攻城略地" };
        private static readonly string[] Sources = { "train", "action", "develop", "trade", "diplomacy", "conquest", "champion", "month" };

        private sealed class Sample
        {
            public int silver, food, reputation, members, topTier, heroTier, heroCap, techs, maxTechTier, routes, settled,
                tradeYear, loyal, subjects, held, masters, grand, ap, income, discTier, discCap, bookLv2, bookLv1;
            public bool[] met;
            // v1129 S: sandbox AI / 包圍網 evidence (cumulative counters unless noted)
            public int hostile, realms, maxRealmHold, playerAttacks, defWin, defLoss, league, leagueFormed, leagueBroken,
                assaults, assaultWins, aiWars, aiResolved, aiWins, aiAccords, aiGrowth, discTop;
            public float assaultDiff;
            // v1129 T43: raids split by origin (ultimatum vs 包圍網 wave), defence results, nodes lost, 警戒 month flag
            public int ultRaids, leagueRaids, ultWin, ultLoss, leagueWin, leagueLoss, nodesLost, vigil, vigilConquests, playerLeague;
            public int stationedNodes;
        }

        private sealed class Run
        {
            public Sample[] months;
            public readonly Dictionary<string, int> repBySource = Sources.ToDictionary(s => s, _ => 0);
            public int firstTier4 = -1, firstSss = -1, firstS = -1, firstSs = -1, firstLeague = -1, firstBreak = -1;
            public readonly Dictionary<string, int> breakthroughs = new();
            public readonly List<string> news = new();
            public readonly List<string> realmSnapshots = new();
            public int assaults, assaultWins, defWin, defLoss, realmWins, realmLosses;
            public readonly List<(string faction, string node, bool seat, bool won)> assaultResults = new();
            public readonly List<string> personalGrowth = new(); public float diffSum;
            // v1129 S2C: how leagues ended (last sample) and how many were aimed at AI realms
            public int leagueTime, leagueDwindle, leagueRepel, leagueAi, leagueJoined;
            // v1129 T43: raid origin counters (cumulative), first 包圍網 vs the player, months under 警戒
            public int ultRaids, leagueRaids, ultWin, ultLoss, leagueWin, leagueLoss, nodesLost, vigilMonths, sampled;
            // v1129 T44: one read-only probe per 守城 (strengths at the moment of the raid; no RNG consumed)
            public readonly List<DefenseProbe> probes = new();
            public readonly List<(int month, string faction, string target, float attack, float defense, bool sent)> attackGates = new();
        }

        /// <summary>v1129 T44 守城探針: who stood and how strong at the moment of battle.</summary>
        private sealed class DefenseProbe
        {
            public bool home, detected, league, won;
            public int month, rounds;
            public string faction, target;
            public int guards, homeAll, everyone, defGrade, allGrade, attGrade, attCount, foeHelpers, allyHelpers, heroGrade, maxDisciple, prep, warnLeft;
        }

        private static string style;
        private static Run current;

        /// <summary>v1129 T49 price probe: called after every settled 旬 of <see cref="Play"/>; null in normal runs.</summary>
        private static Action<GameState> xunObserver;

        /// <summary>
        /// v1129 T49 (read-only research): replays the same scripted styles and seeds as <see cref="RunAll"/> and hands
        /// each settled 旬 to <paramref name="observe"/> (style, seed, 旬 index from 0, state). Writes no sim output.
        /// </summary>
        internal static void ProbeXuns(int years, int seeds, Action<string, int, int, GameState> observe)
        {
            BalanceV1126c.Reload();
            var data = GameData.Load();
            for (int si = 0; si < Styles.Length; si++)
            {
                style = Styles[si];
                for (int seed = 0; seed < seeds; seed++)
                {
                    UnityEngine.Random.InitState(1126 + 7919 * seed + 104729 * si);
                    current = new Run();
                    int xun = 0, runSeed = seed;
                    string runStyle = style;
                    xunObserver = s => observe(runStyle, runSeed, xun++, s);
                    try { Play(data, years, false); }
                    finally { xunObserver = null; }
                }
            }
        }

        public static void RunAll()
        {
            string tag = Environment.GetEnvironmentVariable("WUXIA_SIM_TAG") ?? "";
            int years = int.TryParse(Environment.GetEnvironmentVariable("WUXIA_SIM_YEARS"), out int y) ? y : 15;
            int seeds = int.TryParse(Environment.GetEnvironmentVariable("WUXIA_SIM_SEEDS"), out int n) ? n : 20;
            string dir = @"C:\Dev\wuxia-ops";
            // v1129 X: one turn = one 旬; WUXIA_SIM_STEM picks the output file stem (default v1129_balance_sim).
            string stem = Path.Combine(dir, (Environment.GetEnvironmentVariable("WUXIA_SIM_STEM") ?? "v1129_balance_sim") + (tag.Length > 0 ? "_" + tag : ""));
            BalanceV1126c.Reload();
            // v1129 X A/B: WUXIA_SIM_LEGACY=1 replays the pre-X per-旬 scaling (see GameState.LegacyXunScaling).
            GameState.LegacyXunScaling = Environment.GetEnvironmentVariable("WUXIA_SIM_LEGACY") == "1";
            string[] selectedStyles = (Environment.GetEnvironmentVariable("WUXIA_SIM_STYLES") ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries);
            int styleCount = Styles.Count(id => selectedStyles.Length == 0 || selectedStyles.Contains(id));
            bool playTalentChoices = Environment.GetEnvironmentVariable("WUXIA_SIM_TALENT_CHOICES") == "1";
            var data = GameData.Load();
            var csv = new StringBuilder("style,seed,month,silver,food,reputation,members,topTier,heroTier,heroCap,techs,maxTechTier,routes,settled,tradeYear,loyal,subjects,held,masters,grand,apMax,netSilver," +
                string.Join(",", GameState.RouteIds.Select(id => "met_" + id)) + "\n");
            var md = new StringBuilder();
            md.AppendLine($"# v1129 平衡模擬（一旬一回合；{(tag.Length > 0 ? tag : "new")}）");
            md.AppendLine();
            md.AppendLine($"產生時間 {DateTime.Now:yyyy-MM-dd HH:mm}。{years} 年 × {seeds} 個種子 × {styleCount} 種玩法；每旬（一回合）用旬補滿的行動力行動，再走真正的 GameState.EndMonth（每月三次）；表中取年末數字。");
            md.AppendLine($"種子 = 1126 + 7919×seed + 104729×玩法序號。聲望倍率 reputation.gainScalePct = {BalanceV1126c.Reputation.gainScalePct}%。");
            md.AppendLine();
            if (playTalentChoices)
                md.AppendLine("階段 P 情境：創角選天縱奇才，入局後確認符合條件的固定進階，有空格時收下新悟，師門候選優先薪火入松。");
            var routeTable = new List<string>();
            for (int si = 0; si < Styles.Length; si++)
            {
                style = Styles[si];
                // v1129 S: WUXIA_SIM_STYLES=conqueror,balanced limits the run (quick tuning passes).
                if (selectedStyles.Length > 0 && !selectedStyles.Contains(style)) continue;
                var runs = new List<Run>();
                for (int seed = 0; seed < seeds; seed++)
                {
                    UnityEngine.Random.InitState(1126 + 7919 * seed + 104729 * si);
                    current = new Run();
                    try { current.months = Play(data, years, playTalentChoices); }
                    catch (Exception error) { Debug.LogError($"[BalanceSim] {style} seed {seed}: {error}"); continue; }
                    runs.Add(current);
                    Debug.Log($"[BalanceSim] {style} seed {seed}: {current.months.Length} months");
                    for (int m = 0; m < current.months.Length; m++)
                    {
                        var s = current.months[m];
                        csv.Append($"{style},{seed},{m + 1},{s.silver},{s.food},{s.reputation},{s.members},{RankSystem.At(s.topTier)},{RankSystem.At(s.heroTier)},{RankSystem.At(s.heroCap)},{s.techs},{s.maxTechTier},{s.routes},{s.settled},{s.tradeYear},{s.loyal},{s.subjects},{s.held},{s.masters},{s.grand},{s.ap},{s.income}," +
                            string.Join(",", s.met.Select(b => b ? 1 : 0)) + "\n");
                    }
                }
                md.AppendLine($"## {StyleNames[si]}（{style}，{runs.Count} 局，各年末中位數）");
                md.AppendLine();
                md.AppendLine("| 年 | 銀兩 | 糧食 | 聲望 | 門人 | 最高階 | 主角主修/上限 | 弟子主修/上限(中位) | 秘笈級 二點/一點 | 科技數 | 最高科技重 | 商路(滿期) | 年商路收入 | 盟/附 | 據點 | 勝高手(宗師) | 行動力 | 月淨銀 |");
                md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
                for (int year = 1; year <= years; year++)
                {
                    int index = year * 12 - 1;
                    int Med(Func<Sample, int> pick)
                    {
                        var values = runs.Where(r => r.months.Length > index).Select(r => pick(r.months[index])).OrderBy(v => v).ToArray();
                        return values.Length == 0 ? -1 : values[values.Length / 2];
                    }
                    md.AppendLine($"| {year} | {Med(s => s.silver)} | {Med(s => s.food)} | {Med(s => s.reputation)} | {Med(s => s.members)} | {RankSystem.At(Med(s => s.topTier))} | " +
                        $"{RankSystem.At(Med(s => s.heroTier))}/{RankSystem.At(Med(s => s.heroCap))} | {RankSystem.At(Med(s => s.discTier))}/{RankSystem.At(Med(s => s.discCap))} | {Med(s => s.bookLv2)}/{Med(s => s.bookLv1)} | {Med(s => s.techs)} | {Med(s => s.maxTechTier)} | {Med(s => s.routes)}({Med(s => s.settled)}) | {Med(s => s.tradeYear)} | " +
                        $"{Med(s => s.loyal)}/{Med(s => s.subjects)} | {Med(s => s.held)} | {Med(s => s.masters)}({Med(s => s.grand)}) | {Med(s => s.ap)} | {Med(s => s.income)} |");
                }
                md.AppendLine();
                md.AppendLine("破關之路達成年（首次達標月 ÷ 12）：");
                md.AppendLine();
                for (int r = 0; r < GameState.RouteIds.Length; r++)
                {
                    var firsts = runs.Select(run => Array.FindIndex(run.months, s => s.met[r])).ToArray();
                    string line = Percentiles(firsts, runs.Count);
                    md.AppendLine($"- {GameState.RouteName(GameState.RouteIds[r])}：{line}");
                    routeTable.Add($"| {StyleNames[si]} | {GameState.RouteName(GameState.RouteIds[r])} | {line} |");
                }
                md.AppendLine($"- 第四重科技首次研成：{Percentiles(runs.Select(run => run.firstTier4).ToArray(), runs.Count)}");
                md.AppendLine($"- 主角主修首達 SSS：{Percentiles(runs.Select(run => run.firstSss).ToArray(), runs.Count)}");
                md.AppendLine();
                md.AppendLine("聲望來源（每局平均，全期）：" + string.Join("、", Sources.Select(src =>
                    $"{SourceName(src)} {(runs.Count == 0 ? 0 : runs.Average(run => run.repBySource[src])):0}")));
                md.AppendLine();
                SandboxSection(md, runs, years, style == "conqueror");
                T43Section(md, runs, years);
                T44Section(md, runs);
                md.AppendLine($"攻山：勝 {runs.Sum(r => r.assaultWins)}／敗 {runs.Sum(r => r.assaults - r.assaultWins)}；"
                    + $"守城／來犯：勝 {runs.Sum(r => r.defWin)}／敗 {runs.Sum(r => r.defLoss)}；"
                    + $"AI 宣戰 {runs.Sum(r => r.months.LastOrDefault()?.aiWars ?? 0)} 次、交戰 {runs.Sum(r => r.months.LastOrDefault()?.aiResolved ?? 0)} 次、易主 {runs.Sum(r => r.months.LastOrDefault()?.aiWins ?? 0)} 次；"
                    + $"秘境年度試戰：勝 {runs.Sum(r => r.realmWins)}／敗 {runs.Sum(r => r.realmLosses)}。");
                var assaults = runs.SelectMany(r => r.assaultResults).ToArray();
                if (assaults.Length > 0)
                {
                    md.AppendLine();
                    md.AppendLine("| 攻山目標 | 勝 | 敗 |");
                    md.AppendLine("|---|---:|---:|");
                    foreach (var g in assaults.GroupBy(a => (a.seat, a.faction, a.node))
                        .OrderBy(g => g.Key.seat).ThenBy(g => g.Key.faction).ThenBy(g => g.Key.node))
                        md.AppendLine($"| {(g.Key.seat ? "本部" : "外據點")} {g.Key.faction}/{g.Key.node} | {g.Count(a => a.won)} | {g.Count(a => !a.won)} |");
                }
                md.AppendLine();
                foreach (var run in runs) md.AppendLine("- " + string.Join("；", run.personalGrowth));
                md.AppendLine();
            }
            md.AppendLine("攻城步驟計數（除錯）：" + string.Join("、", WhyCount.Select(kv => kv.Key + " " + kv.Value)));
            md.AppendLine();
            md.AppendLine("## 總表：各玩法破關年");
            md.AppendLine();
            md.AppendLine("| 玩法 | 破關之路 | 達成局數／中位年（P10–P90） |");
            md.AppendLine("|---|---|---|");
            foreach (string row in routeTable) md.AppendLine(row);
            File.WriteAllText(stem + ".csv", csv.ToString(), new UTF8Encoding(false));
            File.WriteAllText(stem + ".md", md.ToString(), new UTF8Encoding(false));
            GameState.LegacyXunScaling = false;
            Debug.Log("[BalanceSim] done → " + stem + ".md");
        }

        /// <summary>v1129 S: per-year sandbox AI / conquest / 包圍網 table (medians of per-year deltas; league = % of runs).</summary>
        private static void SandboxSection(StringBuilder md, List<Run> runs, int years, bool detail)
        {
            if (runs.Count == 0) return;
            md.AppendLine(detail ? "### 武力征服逐年（中位數；「年內」= 當年新增；包圍網 = 年末處於包圍網中的局數）" : "### 沙盒勢力逐年（中位數）");
            md.AppendLine();
            md.AppendLine("| 年 | 據點 | 活躍勢力 | 敵對勢力 | 最大勢力據點 | 對玩家出兵(年內) | 守城 勝/敗(年內) | 攻山 次/勝(年內) | 平均攻山難度 | 包圍網(年末) | AI宣戰/易主/結約/成長(年內) | 主角主修/上限 | 弟子中位/最高 | 聲望 |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            for (int year = 1; year <= years; year++)
            {
                int index = year * 12 - 1, prev = index - 12;
                var live = runs.Where(r => r.months.Length > index).ToArray();
                int Med(Func<Sample, int> pick) => Median(live.Select(r => pick(r.months[index])));
                int Delta(Func<Sample, int> pick) => Median(live.Select(r => pick(r.months[index]) - (prev >= 0 ? pick(r.months[prev]) : 0)));
                float diff = live.Select(r => r.months[index].assaultDiff).DefaultIfEmpty(0).Average();
                md.AppendLine($"| {year} | {Med(s => s.held)} | {Med(s => s.realms)} | {Med(s => s.hostile)} | {Med(s => s.maxRealmHold)} | {Delta(s => s.playerAttacks)} | " +
                    $"{Delta(s => s.defWin)}/{Delta(s => s.defLoss)} | {Delta(s => s.assaults)}/{Delta(s => s.assaultWins)} | {diff:0.00} | {live.Count(r => r.months[index].league > 0)}/{live.Length} | " +
                    $"{Delta(s => s.aiWars)}/{Delta(s => s.aiWins)}/{Delta(s => s.aiAccords)}/{Delta(s => s.aiGrowth)} | {RankSystem.At(Med(s => s.heroTier))}/{RankSystem.At(Med(s => s.heroCap))} | " +
                    $"{RankSystem.At(Med(s => s.discTier))}/{RankSystem.At(Med(s => s.discTop))} | {Med(s => s.reputation)} |");
            }
            md.AppendLine();
            md.AppendLine($"- 包圍網成立：{Percentiles(runs.Select(r => r.firstLeague).ToArray(), runs.Count)}");
            md.AppendLine($"- 包圍網首次被擊潰：{Percentiles(runs.Select(r => r.firstBreak).ToArray(), runs.Count)}");
            md.AppendLine($"- 主角主修首達 S：{Percentiles(runs.Select(r => r.firstS).ToArray(), runs.Count)}；SS：{Percentiles(runs.Select(r => r.firstSs).ToArray(), runs.Count)}");
            foreach (string id in runs.SelectMany(r => r.breakthroughs.Keys).Distinct())
                md.AppendLine($"- 突破「{RankSystem.Catalog.breakthroughs?.FirstOrDefault(b => b.id == id)?.name ?? id}」：{Percentiles(runs.Select(r => r.breakthroughs.TryGetValue(id, out int m) ? m : -1).ToArray(), runs.Count)}");
            int total = runs.Sum(r => r.assaults);
            if (total > 0) md.AppendLine($"- 攻山總勝率 {runs.Sum(r => r.assaultWins) * 100f / total:0}%（{total} 戰）；守城勝率 {runs.Sum(r => r.defWin) * 100f / Math.Max(1, runs.Sum(r => r.defWin + r.defLoss)):0}%（{runs.Sum(r => r.defWin + r.defLoss)} 戰）");
                md.AppendLine($"- 包圍網收場（S2C，各局合計）：期滿 {runs.Sum(r => r.leagueTime)}、少逾三分之一 {runs.Sum(r => r.leagueDwindle)}、擊退三次 {runs.Sum(r => r.leagueRepel)}；對 AI 成網 {runs.Sum(r => r.leagueAi)}、玩家入盟 {runs.Sum(r => r.leagueJoined)}");
            md.AppendLine();
            if (!detail) return;
            md.AppendLine("#### 第 1 局：各勢力據點／實力（年末前 6 大）");
            md.AppendLine();
            foreach (string line in runs[0].realmSnapshots) md.AppendLine("- " + line);
            md.AppendLine();
            md.AppendLine("#### 第 1 局：江湖大事節錄（月結報告原文，關鍵字：包圍網／宣戰／易主／通牒／出兵／守住／失守／結約／擴建）");
            md.AppendLine();
            foreach (string line in runs[0].news.Where(l => l.Contains("包圍網") || l.Contains("出兵") || l.Contains("失守") || l.Contains("守住了")).Take(40)
                .Concat(runs[0].news.Where(l => !(l.Contains("包圍網") || l.Contains("出兵") || l.Contains("失守") || l.Contains("守住了"))).Take(30)))
                md.AppendLine("- " + line);
            md.AppendLine();
        }

        private static string SourceName(string src) => src switch
        {
            "train" => "督促操練", "action" => "其他門內指令", "develop" => "營建科技招收", "trade" => "通商",
            "diplomacy" => "外交", "conquest" => "攻討", "champion" => "挑戰高手", _ => "月結（建築・事件・防守）"
        };

        private static string Percentiles(int[] firstMonths, int total)
        {
            var reached = firstMonths.Where(m => m >= 0).OrderBy(m => m).ToArray();
            if (reached.Length == 0) return $"0/{total} 局達成";
            float Year(int i) => (reached[Mathf.Clamp(i, 0, reached.Length - 1)] + 1) / 12f;
            // Unreached runs count as "later than the horizon" for the percentiles.
            var all = firstMonths.Select(m => m < 0 ? int.MaxValue : m).OrderBy(m => m).ToArray();
            string P(float q)
            {
                int v = all[Mathf.Clamp(Mathf.FloorToInt(q * (all.Length - 1) + .5f), 0, all.Length - 1)];
                return v == int.MaxValue ? "未達" : $"{(v + 1) / 12f:0.0}";
            }
            return $"{reached.Length}/{total} 局達成，中位 {P(.5f)} 年（P10 {P(.1f)}–P90 {P(.9f)}；最快 {Year(0):0.0}）";
        }

        private static void Track(GameState s, string source, Action step)
        {
            int before = s.Reputation;
            step();
            current.repBySource[source] += s.Reputation - before;
        }

        private static bool Track(GameState s, string source, Func<bool> step)
        {
            int before = s.Reputation;
            bool done = step();
            current.repBySource[source] += s.Reputation - before;
            return done;
        }

        private static Sample[] Play(GameData data, int years, bool playTalentChoices)
        {
            var s = new GameState(data);
            s.AttackGateObserver = (faction, target, attack, defense, sent) =>
                current.attackGates.Add((s.MonthStamp, faction, target, attack, defense, sent));
            var hero = s.Protagonist;
            hero.skills = new[] { "qingping", "xiaoshan13" }; // v1129 X: a 1-point and a 2-point 劍 book (Lv 3 → 10)
            hero.skillLevels = SkillMastery.InitCreationLevels(hero.skills);
            hero.major = "sword";
            // 20 creation points tilted toward the style (order: 武力 身法 根骨 內力 悟性 魅力 幸運).
            hero.attrs = style switch
            {
                "merchant" => new[] { 10, 11, 11, 10, 14, 15, 13 },
                "diplomat" => new[] { 10, 11, 10, 10, 14, 17, 12 },
                "conqueror" => new[] { 15, 13, 13, 11, 12, 13, 11 },
                "martial" => new[] { 15, 14, 12, 12, 15, 10, 12 },
                _ => new[] { 12, 12, 12, 11, 14, 14, 13 }
            };
            if (playTalentChoices)
            {
                hero.talents = new[] { "tianzong" };
                s.ApplyCreationTalent("tianzong");
                s.RefillAp();
            }
            var map = WorldMapData.Load();
            start = s.StartNode;
            var samples = new List<Sample>();
            var initialFighters = s.SandboxRanks();
            var realmFighters = s.SandboxRealmRanks();
            int recruits = 0;
            int silverBefore = s.Silver;
            partyNode = start; skipTurns = 0; carryDays = 0;
            for (int turn = 0; turn < years * 12 * GameState.XunPerMonth; turn++)
            {
                int month = samples.Count;
                // v1129 S: a march of N days really passes N/10 旬 with no orders given (WorldMapScreen → AdvanceDays).
                if (skipTurns > 0) skipTurns--;
                else
                {
                    ManageRaidIntel(s, style == "conqueror");
                    Spend(s, map, ref recruits);
                    if (style == "conqueror") SpreadFrontline(s);
                }
                Track(s, "month", () =>
                {
                    if (s.RaidReady) DefendRaid(s);
                    if (s.PendingDiploEvent != null) s.ResolveDiploEvent(0);
                    var report = s.EndMonth();
                    if (skipTurns == 0 && s.PartyNode != partyNode) s.PartyNode = partyNode;
                    if (playTalentChoices)
                    {
                        foreach (var rule in GameState.TalentGrowth.upgrades)
                            if (s.HasOwnedTalent(GameState.HeroId, rule.fromId))
                                s.HeroUpgradeTalent(rule.fromId, rule.toId);
                        s.AcceptHeroTalent("p_teacher");
                        foreach (string id in s.PendingHeroTalents)
                            if (!s.AcceptHeroTalent(id)) s.ResolveHeroTalentOffer(id, entireMentorOffer: false);
                    }
                    if (current.news.Count < 400)
                        foreach (string line in report.Lines)
                            if (NewsKeys.Any(line.Contains)) current.news.Add($"{s.Year}年{s.Month}月　{line}");
                });
                xunObserver?.Invoke(s); // v1129 T49 price probe only
                foreach (string b in s.Protagonist.breakthroughs ?? Array.Empty<string>())
                    if (!current.breakthroughs.ContainsKey(b)) current.breakthroughs[b] = month;
                if (s.XunIndex != 0) continue; // v1129 X: sample once per month, after the 下旬 settlement
                var victory = s.Victory;
                int maxTier = GameState.TechTree.Where(node => s.HasTech(node.id)).Select(node => node.tier).DefaultIfEmpty(0).Max();
                if (maxTier >= 4 && current.firstTier4 < 0) current.firstTier4 = month;
                if (s.HeroMajorTier >= RankSystem.Index("SSS") && current.firstSss < 0) current.firstSss = month;
                if (s.HeroMajorTier >= RankSystem.Index("S") && current.firstS < 0) current.firstS = month;
                if (s.HeroMajorTier >= RankSystem.Index("SS") && current.firstSs < 0) current.firstSs = month;
                var world = s.FactionWorld;
                var league = s.League;
                if (league.formedCount > 0 && current.firstLeague < 0) current.firstLeague = month;
                if (league.broken > 0 && current.firstBreak < 0) current.firstBreak = month;
                current.leagueTime = league.timedOut; current.leagueDwindle = league.dwindled; current.leagueRepel = league.broken + league.aiBroken;
                current.leagueAi = league.aiFormed; current.leagueJoined = league.playerJoins;
                var living = (world.realms ?? Array.Empty<FactionRealm>()).Where(r => r.holdings?.Length > 0)
                    .Select(r => (realm: r, faction: GameState.FindFaction(r.id)))
                    .Where(e => e.faction != null && !e.faction.Court && !e.faction.special).ToArray();
                int yearEnd = (month + 1) % 12 == 0 ? (month + 1) / 12 : 0;
                if (yearEnd > 0) ProbeRealm(s, initialFighters, realmFighters, yearEnd);
                if (new[] { 1, 3, 5, 8, 10, 15 }.Contains(yearEnd))
                    current.realmSnapshots.Add($"第 {yearEnd} 年：" + string.Join("；", living.OrderByDescending(e => e.realm.holdings.Length)
                        .ThenByDescending(e => s.FactionRosterGrade(e.realm.id)).Take(6).Select(e =>
                        $"{e.faction.Label} 據點{e.realm.holdings.Length}・武{e.realm.martial}・防{e.realm.defenses}・態度{s.Attitude(e.faction)}{(s.InLeague(e.realm.id) ? "・盟" : "")}")));
                samples.Add(new Sample
                {
                    silver = s.Silver, food = s.Food, reputation = s.Reputation, members = s.Disciples.Count + 1,
                    topTier = Math.Max(s.HeroMajorTier, s.Disciples.Select(d => RankSystem.Index(RankSystem.Martial(d.lines ?? Array.Empty<SkillLine>()))).DefaultIfEmpty(0).Max()),
                    heroTier = s.HeroMajorTier, heroCap = RankSystem.Index(s.HeroMajorLine?.cap),
                    techs = s.TechCount, maxTechTier = maxTier,
                    routes = s.TradeRoutes, settled = s.SettledTradeRoutes, tradeYear = s.TradeYear,
                    loyal = victory.Loyal, subjects = victory.Subjects, held = victory.Held,
                    masters = s.MastersDefeated, grand = s.GrandmastersDefeated, ap = s.ApMax, income = s.Silver - silverBefore,
                    discTier = Median(s.Disciples.Select(d => RankSystem.Index(RankSystem.Martial(d.lines ?? Array.Empty<SkillLine>())))),
                    discCap = Median(s.Disciples.Select(d => RankSystem.Index(RankSystem.Martial(d.lines ?? Array.Empty<SkillLine>(), cap: true)))),
                    bookLv2 = SkillMastery.LevelOf(hero.skillLevels, "xiaoshan13"), bookLv1 = SkillMastery.LevelOf(hero.skillLevels, "qingping"),
                    met = GameState.RouteIds.Select(id => s.Route(id).Met).ToArray(),
                    hostile = living.Count(e => s.Attitude(e.faction) <= -25), realms = living.Length,
                    maxRealmHold = living.Select(e => e.realm.holdings.Length).DefaultIfEmpty(0).Max(),
                    playerAttacks = world.playerAttacks, defWin = current.defWin, defLoss = current.defLoss,
                    league = league.Active ? 1 : 0, leagueFormed = league.formedCount, leagueBroken = league.broken,
                    assaults = current.assaults, assaultWins = current.assaultWins,
                    aiWars = world.aiWarsDeclared, aiResolved = world.aiWarsResolved, aiWins = world.aiWarsWon, aiAccords = world.aiAccords, aiGrowth = world.aiGrowth,
                    discTop = s.Disciples.Select(d => RankSystem.Index(RankSystem.Martial(d.lines ?? Array.Empty<SkillLine>()))).DefaultIfEmpty(0).Max(),
                    assaultDiff = current.assaults == 0 ? 0 : current.diffSum / current.assaults,
                    ultRaids = current.ultRaids, leagueRaids = current.leagueRaids, ultWin = current.ultWin, ultLoss = current.ultLoss,
                    leagueWin = current.leagueWin, leagueLoss = current.leagueLoss, nodesLost = current.nodesLost,
                    vigil = SimVigilance(s), vigilConquests = SimVigilanceConquests(s), playerLeague = s.LeagueTargetsPlayer ? 1 : 0,
                    stationedNodes = s.OwnedStrongholds().Count(id => id != s.StartNode && s.PeopleAt(id).Length > 0)
                });
                current.sampled++;
                if (SimVigilance(s) > 0) current.vigilMonths++;
                silverBefore = s.Silver;
            }
            return samples.ToArray();
        }

        private static int Median(IEnumerable<int> values)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
        }

        private static string start = "xiaoshan";
        private static string partyNode = "xiaoshan";
        private static int skipTurns, carryDays;
        private static readonly BattleCatalog Catalog = new();
        private static readonly string[] NewsKeys = { "包圍網", "宣戰", "易主", "最後通牒", "出兵", "互通商旅", "立約互援", "守住", "失守", "遭洗劫", "擴建了", "通商結好", "生隙", "偶得" };

        private static void Spend(GameState s, WorldMapData map, ref int recruits)
        {
            int guard = 0;
            int drills = style == "martial" ? 2 : 1;
            for (int i = 0; i < drills; i++) Track(s, "train", () => Train(s));
            while (s.ActionPoints > 0 && guard++ < 20)
            {
                int r = recruits;
                bool developed = Track(s, "develop", () => Develop(s, ref r));
                recruits = r;
                if (developed) continue;
                if (style == "merchant" && Track(s, "trade", () => TradeStep(s, map, includeCourt: true))) continue;
                if (style == "diplomat" && Track(s, "diplomacy", () => DiplomacyStep(s, map))) continue;
                if (style == "conqueror" && Track(s, "conquest", () => ConquestStep(s, map)))
                {
                    if (skipTurns > 0) return; // on the road: the rest of this 旬 passes while marching
                    continue;
                }
                if (style == "martial" && Track(s, "champion", () => ChampionStep(s, map))) continue;
                if (style == "balanced" && (Track(s, "trade", () => TradeStep(s, map, false)) ||
                    Track(s, "diplomacy", () => DiplomacyStep(s, map)) || Track(s, "champion", () => ChampionStep(s, map)))) continue;
                // Martial rush drills the extra AP only once the next 劍宗 node is paid for; otherwise it earns silver for it.
                if (style == "martial" && !SavingForSword(s) && Track(s, "train", () => Train(s))) continue;
                Track(s, "action", () => Commerce(s));
            }
        }

        private static bool SavingForSword(GameState s)
        {
            var next = GameState.TechTree.FirstOrDefault(node => node.branch == "sword" && !s.HasTech(node.id));
            return next != null && s.Silver < next.silver + 30;
        }

        private static ActionData Action(GameState s, string id) => s.Data.Actions.FirstOrDefault(a => a.id == id);

        private static string AvailableWorker(GameState state, string action, int apCost) =>
            new[] { GameState.HeroId }.Concat(state.Disciples.Select(d => d.id))
                .FirstOrDefault(id => AssignmentSystem.Block(state, id, action, apCost) == null);

        private static bool SpendWork(GameState state, string worker, string action, int apCost)
        {
            return worker != null && state.ActionPoints >= apCost &&
                AssignmentSystem.Commit(state, new[] { worker }, action, apCost, recordWork: false) &&
                state.TrySpendAp(apCost, "sim:" + action);
        }

        /// <summary>督促操練 exactly as GameBootstrap runs it: pay the action cost and AP, TrainMartial, reputation × quality.</summary>
        private static bool Train(GameState s)
        {
            var action = Action(s, "train");
            if (action == null || !s.CanPay(action.cost) || !SpendWork(s, GameState.HeroId, "train", action.apCost)) return false;
            s.Pay(action.cost);
            float quality = AssignmentSystem.Predict(s, "train", GameState.HeroId).Quality;
            var line = s.CurrentStudyLine(GameState.HeroId);
            float gain = s.DrillGain(GameState.HeroId);
            s.TrainMartial(GameState.HeroId, fixedGain: gain * s.StudyMultiplier(line?.id ?? ""));
            foreach (var id in s.SparCandidates.Where(id => id != GameState.HeroId && !s.IsDispatched(id) && id != s.Story.delegateId))
                s.PracticeMartial(id, gain);
            s.Apply(new Yield { reputation = s.ActionYield(action, quality, true).reputation }); // v1129 X: per-旬 carry
            return true;
        }

        private static void Commerce(GameState s)
        {
            var action = Action(s, "commerce");
            int ap = action?.apCost ?? 1;
            string worker = AvailableWorker(s, "commerce", ap);
            if (!SpendWork(s, worker, "commerce", ap)) return;
            float quality = AssignmentSystem.Predict(s, "commerce", worker).Quality;
            if (action != null) s.Apply(s.ActionYield(action, quality, true)); // v1129 X: per-旬 carry
        }

        private static string[] TechOrder => style switch
        {
            "martial" => new[] { "sword1", "sword2", "inner1", "sword3", "sword4", "craft1", "craft2", "craft3", "craft4", "inner2" },
            "conqueror" => new[] { "craft1", "sword1", "sword2", "sword3", "outer1", "outer2", "outer3", "outer4", "craft2", "craft3", "craft4" },
            _ => new[] { "craft1", "craft2", "craft3", "craft4", "sword1", "sword2", "sword3", "sword4" }
        };

        private static bool Develop(GameState s, ref int recruits)
        {
            if (s.Food < 12 + s.Disciples.Count && Build(s, "kitchen", 0)) return true;
            if (s.Food < 8 + s.Disciples.Count && Build(s, "field", 0)) return true;
            if (s.BuildingLevel("council") is > 0 and < 3 && s.Silver >= 60)
            {
                int before = s.BuildingLevel("council");
                s.UpgradeCouncil();
                if (s.BuildingLevel("council") > before) return true;
            }
            foreach (string id in TechOrder)
            {
                var node = GameState.Tech(id);
                if (node != null && s.CanResearch(node) && s.Silver >= node.silver + 30)
                {
                    s.Research(node);
                    if (s.ActiveResearch?.techId == id) return true;
                }
            }
            if (s.ExpansionBlock() == null && s.Silver >= 80 && s.ExpandSect(GameState.HeroId)) return true;
            foreach (string id in new[] { "library", "council", "teahouse", "smithy", "steward_office", "hall", "workshop", "infirmary", "quarters", "master_pavilion" })
                if (s.Silver >= 70 && Build(s, id, 40)) return true;
            if (s.Silver >= 40 && s.Food >= 10 && SpendWork(s, AvailableWorker(s, "recruit", 1), "recruit", 1))
            {
                s.Pay(new Cost { silver = s.Data.Start.recruitCost, food = 2 });
                var template = s.Disciples.FirstOrDefault() ?? new DiscipleData();
                s.Disciples.Add(new DiscipleData
                {
                    id = "sim_" + recruits++, name = "新弟子", gender = "男", age = 18, loyalty = 60,
                    portrait = template.portrait, weapon = "sword",
                    attrs = Enumerable.Range(0, AttributeSystem.Count).Select(_ => UnityEngine.Random.Range(7, 14)).ToArray(),
                    lines = RankSystem.Seed(null, "D", "C", RankSystem.BaseCap, RankSystem.BaseRank)
                });
                return true;
            }
            return false;
        }

        private static bool Build(GameState s, string id, int reserve)
        {
            var building = s.Data.Buildings.FirstOrDefault(b => b.id == id);
            if (building == null || !s.IsAvailable(building)) return false;
            int plot = Enumerable.Range(0, s.Buildings.Length).Where(i => s.CanPlaceInCells(i, building) && s.PlotUnlocked(i)).DefaultIfEmpty(-1).First();
            if (plot < 0) return false;
            int silver = s.BuildSilver(building.cost.silver);
            var action = Action(s, "build");
            int ap = action?.apCost ?? 1;
            if (s.Silver < silver + reserve || !SpendWork(s, AvailableWorker(s, "build", ap), "build", ap)) return false;
            s.Pay(new Cost { silver = silver, food = building.cost.food });
            s.Buildings[plot] = building;
            return true;
        }

        private static bool Act(GameState s, string action, MapFaction faction)
        {
            var data = GameState.DiploActionById(action);
            if (data == null || s.DiploBlock(data, faction) != null || s.Silver < data.silver + 15) return false;
            s.DiploAct(data, faction);
            return true;
        }

        private static IEnumerable<MapFaction> Near(WorldMapData map, Func<MapFaction, bool> filter) =>
            map.Factions.Where(filter).OrderBy(f => map.Route(start, f.seat)?.Days ?? 999);

        private static bool TradeStep(GameState s, WorldMapData map, bool includeCourt)
        {
            foreach (var f in Near(map, f => !f.Outlaw && (includeCourt || Diplomacy.Jianghu(f))))
            {
                if (!s.IsFactionKnown(f.id)) { if (Act(s, "envoy", f)) return true; continue; }
                if (s.HasTie(f.id, Diplomacy.Trade)) continue;
                if (s.Attitude(f) < 10) { if (Act(s, "gift", f)) return true; continue; }
                if (Act(s, "trade", f)) return true;
            }
            return false;
        }

        private static bool DiplomacyStep(GameState s, WorldMapData map)
        {
            foreach (var f in Near(map, Diplomacy.Jianghu))
            {
                int ties = s.Ties(f.id), attitude = s.Attitude(f);
                if (!s.IsFactionKnown(f.id)) { if (Act(s, "envoy", f)) return true; continue; }
                if ((ties & (Diplomacy.Vassal | Diplomacy.Merged)) != 0) continue;
                if ((ties & Diplomacy.Alliance) != 0)
                {
                    if (s.Victory.Subjects < RouteRules.Data.diplomacy.subjects && Act(s, "vassal", f)) return true;
                    continue;
                }
                if (attitude < 0 && Act(s, "mediate", f)) return true;
                if ((ties & Diplomacy.Trade) == 0 && attitude >= 10 && Act(s, "trade", f)) return true;
                if ((ties & Diplomacy.Pact) == 0 && attitude >= 30 && Act(s, "pact", f)) return true;
                if (attitude >= 50 && Act(s, "alliance", f)) return true;
                if (attitude < 74 && Act(s, "gift", f)) return true;
            }
            return false;
        }

        /// <summary>
        /// v1129 S: conquest exactly as the player does it — march the party leg by leg along real roads (leg AP via
        /// TravelCost, days → 旬 that pass with no orders), then 舉派攻山 with GameBootstrap.StartOffensiveCampaign's
        /// turn-based boss battle (BattleSetup.Create + BattleModel auto-play, difficulty GameState.AssaultDifficulty).
        /// Before (v1126c–X): an instant SectCampaign troop battle every 旬 from home, no travel, and the conquered node
        /// stayed in the AI realm → 22–24 strongholds in year 1.
        /// </summary>
        private static bool ConquestStep(GameState s, WorldMapData map)
        {
            var realms = s.FactionWorld.realms ?? Array.Empty<FactionRealm>();
            var options = new List<(MapFaction f, MapNode node, int days)>();
            foreach (var f in map.Factions.Where(f => !f.special && !f.Court))
            {
                var realm = realms.FirstOrDefault(r => r.id == f.id);
                var holdings = realm?.holdings ?? map.Holdings(f).Select(n => n.id).ToArray();
                foreach (string id in holdings)
                {
                    if (id == start || s.HoldsNode(id) || !map.Nodes.TryGetValue(id, out var node)) continue;
                    options.Add((f, node, id == partyNode ? 0 : map.Route(partyNode, id)?.Days ?? 999));
                }
            }
            foreach (var (f, node, days) in options.OrderBy(o => o.days))
            {
                if (days > 60) { Why("far"); break; }
                if (!s.IsFactionKnown(f.id)) { Why("unknown"); if (Act(s, "envoy", f)) return true; continue; }
                if (!f.Outlaw && s.Attitude(f) > -25)
                {
                    Why("friendly");
                    // Friendly sects are absorbed the diplomatic way (附庸 → 併入 adds their strongholds to heldNodes).
                    if (s.HasTie(f.id, Diplomacy.Vassal) && Act(s, "merge", f)) return true;
                    if (s.Attitude(f) >= 40 && Act(s, "vassal", f)) return true;
                    if (s.Reputation >= 6 && Act(s, "intimidate", f)) return true;
                    continue;
                }
                if (s.HasTie(f.id, Diplomacy.Alliance | Diplomacy.Pact) || s.Patron?.id == f.id) { Why("tie"); continue; }
                if (s.Protagonist.injury >= 3) { Why("injured"); return false; }
                if (s.SiegeBlock(f) is string siege)
                {
                    if (s.Story.siegeReadyXun > s.XunStamp) { Why("consolidate"); return false; } // settle first
                    Why("rank");
                    continue; // leader too strong for now: next target
                }
                var party = s.PeopleAt(partyNode).OrderBy(id => id != GameState.HeroId)
                    .ThenByDescending(s.SimPersonGrade).ThenBy(id => id, StringComparer.Ordinal)
                    .Where(id => AssignmentSystem.Block(s, id) == null).Take(6).ToArray();
                if (partyNode != node.id)
                {
                    var route = map.Route(partyNode, node.id);
                    if (route == null || route.Nodes.Count < 2) continue;
                    var leg = map.Route(partyNode, route.Nodes[1]);
                    int ap = s.TravelCost(leg.Ap);
                    if (!s.CommitMapTravel(party, ap, route.Nodes[1])) { Why("travelAp"); return false; }
                    Why("travel");
                    partyNode = route.Nodes[1];
                    carryDays += leg.Days;
                    skipTurns = carryDays / 10;
                    carryDays %= 10;
                    if (skipTurns == 0) s.PartyNode = partyNode;
                    return true;
                }
                if (s.ActionPoints < 2) { Why("attackAp"); return false; }
                if (s.BeginAssault(node, f, party, null) != null) return false;
                float diff = s.AssaultDifficulty(f);
                bool seat = s.IsFactionSeat(f, node.id);
                var request = s.AssaultBattleRequest(f, party, targetNode: node);
                var (team, foes) = BattleSetup.Create(s, request, Catalog);
                bool won = BattleSimV1126eCore.Fight(team, foes, Catalog, UnityEngine.Random.Range(0, int.MaxValue),
                    captives => s.TakeGatePrisoners(captives)).won;
                current.assaults++;
                current.assaultResults.Add((f.id, node.id, seat, won));
                current.diffSum += diff;
                // Same outcome literals as GameBootstrap.StartOffensiveCampaign (victory / defeat).
                if (won)
                {
                    current.assaultWins++;
                    s.Story.heldNodes = (s.Story.heldNodes ?? Array.Empty<string>()).Append(node.id).Distinct().ToArray();
                    s.ClaimStrongholdFromAI(node.id, f.id);
                    s.StartConsolidation();
                    s.ApplyEffects(new[] { new GameEffect { key = "relation", @ref = f.id, value = -25 } });
                    s.Apply(new Yield { reputation = GameState.CampaignWinReputation, silver = 35, food = 25 });
                    foreach (string id in party) AssignmentSystem.Credit(s, id, 3);
                }
                else
                {
                    s.Apply(new Yield { reputation = -2 });
                    // A beaten party limps home (the march back passes time) before trying again.
                    var home = map.Route(partyNode, start);
                    if (home != null) { carryDays += home.Days; skipTurns = carryDays / 10; carryDays %= 10; }
                    partyNode = start;
                    s.ReturnMapPartyHome(party);
                }
                return true;
            }
            return false;
        }

        private static void ProbeRealm(GameState state, Dictionary<string, string> initial, Dictionary<string, string> realmInitial, int year)
        {
            var now = state.SandboxRanks();
            int Count(string prefix) => initial.Count(entry => entry.Key.StartsWith(prefix, StringComparison.Ordinal)
                && RankSystem.Index(now[entry.Key]) > RankSystem.Index(entry.Value));
            int realmPromotions = realmInitial.Count(entry => RankSystem.Index(now[entry.Key]) > RankSystem.Index(entry.Value));
            var bosses = SecretRealms.All.Where(r => r.boss != null).ToArray();
            current.personalGrowth.Add($"第 {year} 年：勢力晉階 {Count("faction:")} 人、秘境晉階 {realmPromotions} 位");
            var random = UnityEngine.Random.state;
            try
            {
                foreach (var realm in bosses)
                {
                    var request = RealmContent.Battle(realm.boss, BattleGround.MountainGate);
                    request.expeditionParty = new[] { GameState.HeroId }.Concat(state.Disciples.Where(d => d.injury < 3)
                        .OrderByDescending(d => RankSystem.Index(state.FighterRank(d))).Take(2).Select(d => d.id)).ToArray();
                    var (team, foes) = BattleSetup.Create(state, request, Catalog);
                    if (BattleSimV1126eCore.Fight(team, foes, Catalog, UnityEngine.Random.Range(0, int.MaxValue)).won)
                        current.realmWins++;
                    else current.realmLosses++;
                }
            }
            finally { UnityEngine.Random.state = random; }
        }

        internal static readonly Dictionary<string, int> WhyCount = new();
        private static void Why(string key) => WhyCount[key] = WhyCount.TryGetValue(key, out int n) ? n + 1 : 1;

        private const int FrontlineTownStaff = 3;
        private const int CampaignReserve = 5;

        private static void ManageRaidIntel(GameState state, bool expansion)
        {
            var raid = state.Story.sectRaid;
            if (raid != null && !state.RaidReady && (expansion || raid.target == state.StartNode))
            {
                if (state.RaidBlock(RaidOrder.Scout) == null)
                {
                    string scout = state.People.Where(id => AssignmentSystem.Block(state, id) == null)
                        .OrderByDescending(id => state.RaidChance(RaidOrder.Scout, id)).FirstOrDefault();
                    if (scout != null) state.RunRaidOrder(RaidOrder.Scout, new[] { scout });
                }
                if (raid.detected)
                {
                    int remaining = raid.due * GameState.DaysPerMonth - state.CalendarDay;
                    var defenders = state.DefenseRoster(raid).Where(id => state.PersonNode(id) != raid.target &&
                        state.SupportDays(id, raid.target) <= remaining && state.MovePersonBlock(id, raid.target) == null)
                        .OrderByDescending(state.SimPersonGrade).Take(FrontlineTownStaff).ToArray();
                    if (defenders.Length > 0) state.MovePeople(defenders, raid.target);
                }
            }
            if (state.WarWorks("watchtower") + state.WarWorks("spy_lodge") == 0)
            {
                if (!BuildIntel("watchtower")) BuildIntel("spy_lodge");
            }

            bool BuildIntel(string id)
            {
                var building = state.Data.Buildings.FirstOrDefault(b => b.id == id);
                if (building == null || !state.IsAvailable(building)) return false;
                var action = Action(state, "build");
                var cost = new Cost
                {
                    silver = state.BuildSilver(building.cost.silver + (action?.cost?.silver ?? 0)),
                    food = building.cost.food + (action?.cost?.food ?? 0),
                    materials = building.cost.materials + (action?.cost?.materials ?? 0)
                };
                int plot = Enumerable.Range(0, state.Buildings.Length)
                    .Where(i => state.PlotUnlocked(i) && state.CanPlaceInCells(i, building)).DefaultIfEmpty(-1).First();
                int ap = action?.apCost ?? 1;
                var worker = AvailableWorker(state, "build_plot", ap);
                if (plot < 0 || !state.CanPay(cost) || !SpendWork(state, worker, "build_plot", ap)) return false;
                state.Pay(cost);
                state.Buildings[plot] = building;
                state.RecordConstruction(plot, building, state.CalcBuildMonths(building, worker), worker);
                return true;
            }
        }

        private static void SpreadFrontline(GameState state)
        {
            var candidates = state.Disciples.Where(d => d != null && state.PersonNode(d.id) == state.StartNode && AssignmentSystem.Block(state, d.id) == null)
                .OrderByDescending(d => state.SimPersonGrade(d.id)).ThenBy(d => d.id, StringComparer.Ordinal)
                .Select(d => d.id).ToList();
            var posts = state.OwnedStrongholds().Where(node => node != state.StartNode)
                .OrderBy(node => state.PeopleBoundFor(node)).ThenBy(node => node, StringComparer.Ordinal).ToArray();
            // Fill empty posts first. Keep five available disciples for the next campaign.
            for (int count = 0; count < FrontlineTownStaff && candidates.Count > CampaignReserve; count++)
                foreach (string node in posts)
                {
                    if (candidates.Count <= CampaignReserve) return;
                    if (state.PeopleBoundFor(node) != count) continue;
                    string id = candidates.FirstOrDefault(member => state.MovePersonBlock(member, node) == null);
                    if (id == null) continue;
                    state.MovePeople(new[] { id }, node);
                    candidates.Remove(id);
                }
        }

        internal static bool Fight(SectCampaign battle) => battle.ResolveToEnd();

        private static bool ChampionStep(GameState s, WorldMapData map)
        {
            foreach (var f in GameState.Masters.OrderBy(f => f.reputation))
            {
                if (!s.IsFactionKnown(f.id)) { if (Act(s, "envoy", f)) return true; continue; }
                if (s.MasterBlock(f) != null) continue;
                float difficulty = s.MasterDifficulty(f);
                if (!s.BeginMasterChallenge(f)) continue;
                // Duel odds by difficulty (boss pacing assumption): 1.0 → 75%, 1.2 → 65%, 1.4 → 55%, 1.6 → 45%.
                bool won = UnityEngine.Random.value < Mathf.Clamp(1.25f - .5f * difficulty, .2f, .85f);
                s.ResolveMasterChallenge(f, won);
                return true;
            }
            return false;
        }

        private static void DefendRaid(GameState s)
        {
            var raid = s.Story.sectRaid;
            var foe = GameState.FindFaction(raid.faction);
            var guards = s.DefenseRoster(raid); // v1129 S2C 守方全員上場 (same as the game)
            var probe = ProbeDefense(s, raid, guards); // v1129 T44 (read-only, RNG state restored)
            var battle = guards.Length > 0 && foe != null ? new SectCampaign(s, guards, foe, raid) : null;
            bool won = battle != null && Fight(battle);
            probe.won = won;
            probe.rounds = battle?.Round ?? 0;
            current.probes.Add(probe);
            if (won) current.defWin++; else current.defLoss++;
            // v1129 T43: split by origin; a lost non-home target is a stronghold lost (FinishRaid removes it from heldNodes)
            if (raid.league) { current.leagueRaids++; if (won) current.leagueWin++; else current.leagueLoss++; }
            else { current.ultRaids++; if (won) current.ultWin++; else current.ultLoss++; }
            if (!won && raid.target != s.StartNode && s.HoldsNode(raid.target)) current.nodesLost++;
            s.FinishRaid(won);
        }

        private static DefenseProbe ProbeDefense(GameState s, SectRaid raid, string[] guards)
        {
            var random = UnityEngine.Random.state;
            try
            {
                var all = s.DefenseRoster(raid, ignoreDistance: true);
                var attackers = s.RaidRoster(raid);
                return new DefenseProbe
                {
                    home = raid.target == s.StartNode, detected = raid.detected || raid.warnXun > 0, league = raid.league,
                    faction = raid.faction, target = raid.target, month = s.MonthStamp,
                    guards = guards.Length, homeAll = all.Length, everyone = 1 + s.Disciples.Count(d => d != null),
                    defGrade = guards.Sum(s.SimPersonGrade), allGrade = all.Sum(s.SimPersonGrade),
                    attGrade = attackers.Sum(s.SimSafeGrade), attCount = attackers.Length,
                    foeHelpers = raid.foeHelpers?.Length ?? 0, allyHelpers = s.RaidAidUnits(raid).Length,
                    heroGrade = s.SimPersonGrade(GameState.HeroId),
                    maxDisciple = s.Disciples.Where(d => d != null).Select(d => s.SimPersonGrade(d.id)).DefaultIfEmpty(0).Max(),
                    prep = raid.preparation, warnLeft = s.RaidDaysLeft(raid)
                };
            }
            finally { UnityEngine.Random.state = random; }
        }

        /// <summary>v1129 T44: 守城探針 summary (Part C evidence; read-only).</summary>
        private static void T44Section(StringBuilder md, List<Run> runs)
        {
            var all = runs.SelectMany(r => r.probes).ToArray();
            if (all.Length == 0 && runs.All(r => r.attackGates.Count == 0)) return;
            md.AppendLine("### T44 守城探針（每次守城當下；唯讀）");
            md.AppendLine();
            md.AppendLine("| 類別 | 次數 | 守勝 | 上場/在家可戰/全門(平均) | 守方品級和(上場/在家) | 攻方品級和(人數) | 攻/守比 | 各派助攻(平均) | 我方助陣(平均) | 佈防 | 已探明 | 掌門品級 | 最強弟子品級 | 超過 60 回合 | 空陣 |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
            void Row(string label, DefenseProbe[] p)
            {
                if (p.Length == 0) return;
                float A(Func<DefenseProbe, float> f) => p.Average(f);
                md.AppendLine($"| {label} | {p.Length} | {p.Count(x => x.won)} | {A(x => x.guards):0.0}/{A(x => x.homeAll):0.0}/{A(x => x.everyone):0.0} | " +
                    $"{A(x => x.defGrade):0.0}/{A(x => x.allGrade):0.0} | {A(x => x.attGrade):0.0}({A(x => x.attCount):0.0}) | {A(x => x.attGrade) / Math.Max(1f, A(x => x.defGrade)):0.00} | " +
                    $"{A(x => x.foeHelpers):0.0} | {A(x => x.allyHelpers):0.0} | {A(x => x.prep):0.0} | {p.Count(x => x.detected)} | {A(x => x.heroGrade):0.0} | {A(x => x.maxDisciple):0.0} | " +
                    $"{p.Count(x => x.rounds > 60)} | {p.Count(x => x.guards == 0)} |");
            }
            Row("全部", all);
            Row("總舵", all.Where(x => x.home).ToArray());
            Row("外地據點", all.Where(x => !x.home).ToArray());
            Row("通牒", all.Where(x => !x.league).ToArray());
            Row("包圍網", all.Where(x => x.league).ToArray());
            md.AppendLine();
            md.AppendLine("| 局 | 月戳 | 類別／時點 | 勢力 | 據點 | 攻方品級和 | 守方品級和 | 攻/守（分母至少 1） | 結果 | 回合 |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
            for (int seed = 0; seed < runs.Count; seed++)
            {
                foreach (var gate in runs[seed].attackGates)
                    md.AppendLine($"| {seed} | {gate.month} | 通牒門檻 | {gate.faction} | {gate.target} | {gate.attack} | {gate.defense} | {gate.attack / Math.Max(1f, gate.defense):R} | {(gate.sent ? "發出" : "低於門檻")} | — |");
                foreach (var raid in runs[seed].probes)
                    md.AppendLine($"| {seed} | {raid.month} | {(raid.league ? "聯軍交戰" : "通牒交戰")} | {raid.faction} | {raid.target} | {raid.attGrade} | {raid.defGrade} | {raid.attGrade / Math.Max(1f, raid.defGrade):R} | {(raid.won ? "守勝" : "守敗")} | {raid.rounds} |");
            }
            var remote = all.Where(x => !x.home).ToArray();
            if (remote.Length > 0)
                md.AppendLine($"\n- 外地據點：距離規則使上場人數由在家可戰 {remote.Average(x => x.homeAll):0.0} 降為 {remote.Average(x => x.guards):0.0}；" +
                    $"已探明 {remote.Count(x => x.detected)}/{remote.Length}，示警至抵達平均 {remote.Where(x => x.warnLeft >= 0).Select(x => (float)x.warnLeft).DefaultIfEmpty(0).Average():0} 日。");
            md.AppendLine();
        }

        // v1129 T43: 警戒 probes (the baseline tree had no 警戒 state and reported 0).
        private static int SimVigilance(GameState s) => s.VigilanceActive ? 1 : 0;
        private static int SimVigilanceConquests(GameState s) => s.Vigil.conquests;

        /// <summary>v1129 T43: per-year raid origin table + league / 警戒 summary (before/after comparison).</summary>
        private static void T43Section(StringBuilder md, List<Run> runs, int years)
        {
            if (runs.Count == 0) return;
            md.AppendLine("### T43 出兵表（各局合計／每局平均；「年內」新增）");
            md.AppendLine();
            md.AppendLine("| 年 | 據點(中位) | 通牒來犯 合計(每局) | 聯軍來犯 合計(每局) | 通牒守 勝/敗 | 聯軍守 勝/敗 | 失守據點 合計 | 年末對玩家包圍網中 | 年末警戒中 | 年末已有駐守抵達的外據點（各局） |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
            for (int year = 1; year <= years; year++)
            {
                int index = year * 12 - 1, prev = index - 12;
                var live = runs.Where(r => r.months.Length > index).ToArray();
                int Sum(Func<Sample, int> pick) => live.Sum(r => pick(r.months[index]) - (prev >= 0 ? pick(r.months[prev]) : 0));
                float Avg(Func<Sample, int> pick) => live.Length == 0 ? 0 : Sum(pick) / (float)live.Length;
                md.AppendLine($"| {year} | {Median(live.Select(r => r.months[index].held))} | {Sum(x => x.ultRaids)} ({Avg(x => x.ultRaids):0.0}) | {Sum(x => x.leagueRaids)} ({Avg(x => x.leagueRaids):0.0}) | " +
                    $"{Sum(x => x.ultWin)}/{Sum(x => x.ultLoss)} | {Sum(x => x.leagueWin)}/{Sum(x => x.leagueLoss)} | {Sum(x => x.nodesLost)} | " +
                    $"{live.Count(r => r.months[index].playerLeague > 0)}/{live.Length} | {live.Count(r => r.months[index].vigil > 0)}/{live.Length} | " +
                    $"{string.Join("、", live.Select(r => r.months[index].stationedNodes))} |");
            }
            md.AppendLine();
            md.AppendLine($"- 對玩家包圍網首次成立：{Percentiles(runs.Select(r => r.firstLeague).ToArray(), runs.Count)}");
            md.AppendLine($"- 對玩家包圍網成立次數（各局）：{string.Join("、", runs.Select(r => r.months.LastOrDefault()?.leagueFormed ?? 0))}；合計 {runs.Sum(r => r.months.LastOrDefault()?.leagueFormed ?? 0)}");
            md.AppendLine($"- 警戒覆蓋率（處於警戒的月份比例）：{(runs.Sum(r => r.sampled) == 0 ? 0 : runs.Sum(r => r.vigilMonths) * 100f / runs.Sum(r => r.sampled)):0}%");
            md.AppendLine($"- 守城總計：勝 {runs.Sum(r => r.defWin)}／敗 {runs.Sum(r => r.defLoss)}（勝率 {runs.Sum(r => r.defWin) * 100f / Math.Max(1, runs.Sum(r => r.defWin + r.defLoss)):0}%）");
            md.AppendLine();
        }
    }
}
#endif
