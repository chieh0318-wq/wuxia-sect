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
    /// v1129 S2ECON (editor only): checks for 朝廷 set, resource points, AI resource income, economy-house treasuries,
    /// 客卿 (gate battles, unpaid wages, employer falls), old-save migration and a small no-player 旬 simulation.
    /// Entry: Wuxia.EditorTools.EconCheckV1129S2.Run. Env: WUXIA_S2ECON_YEARS (default 10), WUXIA_S2ECON_SEEDS (default 6).
    /// </summary>
    public static class EconCheckV1129S2Core
    {
        private static readonly string[] Houses = { "sute", "yanbang", "nongchao", "cuishi" };
        private static readonly string[] Orthodox = { "shaolin", "emei", "louguan", "wulong", "chicheng", "zhurong", "huayue" };
        private static StringBuilder md;
        private static int failures;

        private static void Check(bool ok, string label)
        {
            md.AppendLine($"- {(ok ? "✅" : "❌")} {label}");
            if (!ok) { failures++; Debug.LogError("[S2ECON] FAIL " + label); }
            else Debug.Log("[S2ECON] ok " + label);
        }

        public static int RunAll()
        {
            md = new StringBuilder();
            bool legacy = Environment.GetEnvironmentVariable("WUXIA_S2ECON_LEGACY") == "1";
            string outName = Environment.GetEnvironmentVariable("WUXIA_S2ECON_OUT") ?? "v1129_s2econ_check";
            failures = 0;
            int years = int.TryParse(Environment.GetEnvironmentVariable("WUXIA_S2ECON_YEARS"), out int y) ? y : 10;
            int seeds = int.TryParse(Environment.GetEnvironmentVariable("WUXIA_S2ECON_SEEDS"), out int n) ? n : 6;
            BalanceV1126c.Reload();
            var data = GameData.Load();
            var map = WorldMapData.Load();
            md.AppendLine("# v1129 S2ECON 檢查與旬模擬");
            md.AppendLine();
            md.AppendLine($"產生時間 {DateTime.Now:yyyy-MM-dd HH:mm}。模擬：{years} 年 × {seeds} 種子，玩家不行動（只走 GameState.EndMonth，每月三旬），自動處理來犯與外交事件。");
            md.AppendLine();

            // 1. 朝廷
            md.AppendLine("## 1. 朝廷集合");
            var court = map.Factions.Where(f => f.Court).Select(f => f.id).ToArray();
            md.AppendLine($"朝廷（{court.Length}）：{string.Join("、", court)}");
            Check(court.Length == 10, $"Court 集合 = 10（實際 {court.Length}）");
            var expected = new[] { "tang", "jinwuwei", "yushitai", "neishisheng", "henan_fu", "shuofang_jds", "jiannan_jds", "hexi_jds", "anxi_dhf", "fanyang_jds" };
            Check(expected.All(court.Contains), "十個朝廷 id 正確（五中樞＋五節度使）");
            Check(new[] { "heishan", "tubo", "huihe", "tuqishi", "nanzhao" }.All(id => GameState.FindFaction(id)?.Court == false),
                "黑山、吐蕃、回紇、突騎施、南詔不再算朝廷");
            Check(GameState.Patronage(GameState.FindFaction("tubo")) == null, "外邦不再提供「外邦借兵」約書");
            var tangTerms = GameState.Patronage(GameState.FindFaction("tang"));
            var jdsTerms = GameState.Patronage(GameState.FindFaction("hexi_jds"));
            Check(tangTerms != null && tangTerms.troops == 0 && tangTerms.materials > 0 && tangTerms.techPct > 0,
                $"大唐朝廷提供互市：{tangTerms?.label}　{tangTerms?.Benefit}　{tangTerms?.Cost}");
            Check(jdsTerms != null && jdsTerms.troops == 0 && jdsTerms.materials > 0,
                $"節度使提供互市：{jdsTerms?.label}　{jdsTerms?.Benefit}　{jdsTerms?.Cost}");
            md.AppendLine();

            // 2. 資源點
            md.AppendLine("## 2. 資源點");
            var res = GameState.RegionalResources;
            Check(res.Length >= 24 && res.Length <= 28, $"資源點數量 {res.Length}（目標 24–28）");
            Check(res.All(r => map.Nodes.ContainsKey(r.parentNode)), "每個資源點都落在地圖節點上（地圖標記可顯示）");
            var fresh = new GameState(data);
            var owners = new Dictionary<string, string>
            {
                ["res_yangzhou_salt"] = "yanbang",
                ["res_yangzhou_canal"] = "yanbang",
                ["res_hangzhou_silk"] = "nongchao",
                ["res_jingzhou_ferry"] = "huainan_shuifei",
                ["res_dengzhou_sea"] = "taishan_xiangma",
                ["res_yingwu_gold"] = "nanzhao",
                ["res_hetao_farm"] = "shuofang_jds",
                ["res_yanzhou_oil"] = "huayue"
            };
            foreach (var entry in owners)
                Check(fresh.ResourceHolder(res.Single(r => r.id == entry.Key)) == entry.Value, entry.Key + " has authored owner before realms seed");
            fresh.SeedFactionWorld();
            Check(res.All(r => fresh.ResourceHolder(r) is string holder && (holder == "player" || GameState.FindFaction(holder) != null)),
                "every starting point has an existing holder");
            foreach (var entry in owners)
                Check(fresh.ResourceHolder(res.Single(r => r.id == entry.Key)) == entry.Value, entry.Key + " retains owner after realms seed");
            var tea = res.Single(r => r.id == "res_hongzhou_tea");
            fresh.Story.heldNodes = new[] { "hongzhou" };
            Check(fresh.ResourceHolder(tea) == "player", "player-held city's resources belong to player");
            var hongzhouStart = new GameState(data);
            hongzhouStart.Story.mapNode = "hongzhou";
            Check(hongzhouStart.ResourceHolder(tea) == "player", "home city's resources belong to player even on old saves");
            hongzhouStart.GrantHomeResources();
            Check(hongzhouStart.Story.playerResourceNodes.Any(r => r.id == tea.id && r.value > 0), "new game grants home resources");
            md.AppendLine();
            md.AppendLine("| 資源點 | 地點 | 原屬 | 開局持有 | 銀/糧/建材 每旬 |");
            md.AppendLine("|---|---|---|---|---|");
            foreach (var r in res)
                md.AppendLine($"| {r.name} | {map.NodeLabel(r.parentNode)} | {(string.IsNullOrEmpty(r.parentFaction) ? "無主" : GameState.FindFaction(r.parentFaction)?.Label)} | {fresh.ResourceHolderLabel(r)} | {r.silverPerXun}/{r.foodPerXun}/{r.materialsPerXun} |");
            md.AppendLine();
            foreach (string id in Houses.Append("yeyu"))
                md.AppendLine($"- {GameState.FindFaction(id).Label} 資源點 {res.Count(r => r.parentFaction == id)} 處");
            md.AppendLine($"- 無主資源點 {res.Count(r => string.IsNullOrEmpty(r.parentFaction))} 處");
            md.AppendLine();

            // 3. 單元檢查（固定種子）
            md.AppendLine("## 3. 機制檢查");
            UnityEngine.Random.InitState(1129);
            var s = new GameState(data);
            Xun(s, 1); // seed realms
            while (s.FactionWorld.realms == null) Xun(s, 1);
            var sute = FindRealm(s, "sute");
            Check(sute != null && sute.silver > 9000, $"粟特商團第一個月後銀兩 {sute?.silver}（不再被夾成 9000）");
            foreach (string id in Houses)
            {
                var realm = FindRealm(s, id);
                md.AppendLine($"  - {GameState.FindFaction(id).Label}：銀 {realm.silver}（原始 {GameState.FindFaction(id).money}，上限 {GameState.SilverCap(id)}）");
            }
            var shaolin = FindRealm(s, "shaolin");
            int beforeSilver = shaolin.silver, beforeFood = shaolin.food;
            s.EconomyXun(null);
            Check(shaolin.food > beforeFood, $"AI 持有資源點有收入：少林寺一旬糧 {beforeFood}→{shaolin.food}、銀 {beforeSilver}→{shaolin.silver}");
            var salt = res.First(r => r.id == "res_yangzhou_salt");
            Check(s.ResourceHolder(salt) == "yanbang", "揚州鹽場歸揚州鹽幫");
            // AI conquest carries the point
            var yb = FindRealm(s, "yanbang");
            var yy = FindRealm(s, "yeyu");
            var ybHold = yb.holdings; var yyHold = yy.holdings;
            yb.holdings = yb.holdings.Where(h => h != "yangzhou").ToArray();
            yy.holdings = yy.holdings.Contains("yangzhou") ? yy.holdings : yy.holdings.Append("yangzhou").ToArray();
            string after = s.ResourceHolder(salt);
            yb.holdings = ybHold; yy.holdings = yyHold;
            Check(after == "yeyu", $"AI 奪城則資源點隨城易主（揚州鹽場 → {after}）");
            var saltHolder = s.ResourceHolderFaction(salt);
            int shift = s.RelationShift(saltHolder.id);
            var resourceRaid = s.ResourceRaidRequest(salt, saltHolder);
            Check(Mathf.Approximately(resourceRaid.difficulty, 0.90f) && !resourceRaid.IsBoss, "MapAssault guard 0.75 yields difficulty 0.90 and a normal encounter");
            s.WinResourceRaid(salt, saltHolder);
            Check(s.RelationShift(saltHolder.id) == shift - 10, "resource capture keeps −10 attitude");
            Check(s.ResourceHolder(salt) == "player", "玩家奇襲奪點後歸玩家");
            s.SetResourceOwnerPlayer(salt.id, false);

            // hire 客卿
            for (int i = 0; i < 12; i++) s.EconomyXun(null);
            int hired = Houses.Sum(id => s.KeqingOf(id).Length);
            md.AppendLine($"  - 12 旬後客卿：{string.Join("；", Houses.Select(id => $"{GameState.FindFaction(id).Label} {s.KeqingOf(id).Length} 人"))}");
            Check(hired > 0 && s.KeqingOf("sute").Length > 0, $"經濟勢力會雇客卿（共 {hired} 人）");
            Check(Orthodox.All(id => s.KeqingOf(id).Length == 0) && s.KeqingOf("yeyu").Length == 0, "名門與夜雨樓不雇客卿");
            var suteFaction = GameState.FindFaction("sute");
            var campaign = new SectCampaign(s, new[] { GameState.HeroId }, suteFaction);
            var kqUnits = campaign.Enemies.Where(u => u.Id?.StartsWith("keqing:") == true).ToArray();
            Check(kqUnits.Length == s.KeqingOf("sute").Length && kqUnits.All(u => !string.IsNullOrEmpty(u.Name) && u.Attack > 0 && u.BaseHealth > 0 && !string.IsNullOrEmpty(u.Rank)),
                $"客卿進入山門戰役（門派戰役）：{string.Join("、", kqUnits.Select(u => $"{u.Name} 血{u.BaseHealth} 攻{u.Attack} 防{u.Defense} 速{u.Speed}"))}；逐名列入出戰名冊");
            Check(campaign.Allies.Length == 1 && campaign.Allies[0].Id == GameState.HeroId,
                "客卿只加入受聘門派的出戰名冊");
            var req = new BattleRequest { encounter = BattleEncounter.Boss, ground = BattleGround.MountainGate, expeditionParty = new[] { GameState.HeroId },
                enemyCount = 4, gateFaction = suteFaction, enemyLeadName = suteFaction.leader, enemyLeadPortrait = suteFaction.PortraitId, keqingFoes = s.KeqingFoes(suteFaction) };
            var (_, enemies) = BattleSetup.Create(s, req, new BattleCatalog());
            Check(enemies.Count(e => e.name.StartsWith("客卿・")) == Math.Min(3, s.KeqingOf("sute").Length),
                $"攻打總舵的回合制戰鬥中客卿以具名高手出陣：{string.Join("、", enemies.Select(e => $"{e.name}(血{e.maxHp}/攻{e.attack})"))}");
            Check(s.MarchingPeople("sute").Count(p => p.id.StartsWith("keqing:")) == kqUnits.Length,
                "粟特商團的 AI 派遣名冊也包含受聘客卿");

            // unpaid wages
            int beforeKq = s.KeqingOf("sute").Length;
            int beforeLeft = s.FactionWorld.keqingLeftUnpaid;
            for (int i = 0; i < 3; i++) { FindRealm(s, "sute").silver = 0; s.EconomyXun(null); }
            Check(s.KeqingOf("sute").Length == 0 && s.FactionWorld.keqingLeftUnpaid - beforeLeft == beforeKq,
                $"欠餉離開：粟特商團銀庫歸零 2 旬後客卿 {beforeKq}→{s.KeqingOf("sute").Length}");
            FindRealm(s, "sute").silver = 60000;
            // employer falls: seat lost
            var yanbang = FindRealm(s, "yanbang");
            int ybKq = s.KeqingOf("yanbang").Length;
            var savedHold = yanbang.holdings;
            yanbang.holdings = yanbang.holdings.Where(h => h != "yangzhou").ToArray();
            s.EconomyXun(null);
            Check(ybKq == 0 || s.KeqingOf("yanbang").Length == 0, $"雇主總舵失守客卿散去：揚州鹽幫 {ybKq}→{s.KeqingOf("yanbang").Length}");
            yanbang.holdings = savedHold;
            // commander falls at our gate
            int cuiKq = s.KeqingOf("cuishi").Length;
            string fell = s.KeqingEmployerFell("cuishi", "主將敗於山門");
            Check(cuiKq == 0 || s.KeqingOf("cuishi").Length == 0, $"雇主主將敗於山門客卿散去：{fell ?? "（當時無客卿）"}");

            // old save migration
            var old = new GameState(data);
            Xun(old, 3);
            while (old.FactionWorld.realms == null) Xun(old, 1);
            FindRealm(old, "sute").silver = 9000;
            old.Story.patronFaction = "tubo";
            SetFlag(old, "s2econ_v1", 0);
            var report = new MonthlyReport();
            old.MigrateEconomyV1129(report);
            Check(FindRealm(old, "sute").silver == 60000 && old.Story.patronFaction == null,
                $"舊存檔遷移：粟特銀庫 9000→{FindRealm(old, "sute").silver}；外邦借兵約書解除（{string.Join(" ", report.Lines)}）");
            string json = JsonUtility.ToJson(old.FactionWorld);
            var round = JsonUtility.FromJson<FactionCampaign>(json.Replace("\"keqing\"", "\"keqing_old\""));
            Check(round.keqing != null && round.resourceClaims != null, "缺少新欄位的舊存檔可讀（keqing／resourceClaims 預設空陣列）");
            md.AppendLine();

            // 4. 模擬
            MapFaction.LegacyCourt = legacy;
            md.AppendLine("## 4. 旬模擬（玩家不行動）" + (legacy ? "　【A/B：舊朝廷 15 家】" : ""));
            md.AppendLine();
            md.AppendLine("年末數字為各種子中位數。銀=AI 銀庫，客=客卿人數。");
            md.AppendLine();
            var header = "| 年 | " + string.Join(" | ", Houses.Select(id => GameState.FindFaction(id).Label + " 銀/客")) + " | 名門名宿在世 | AI 資源點收入累計 | 雇/欠餉離/散 | 朝廷通牒 |";
            md.AppendLine(header);
            md.AppendLine("|" + string.Concat(Enumerable.Repeat("---|", 8)));
            var rows = new Dictionary<int, List<string[]>>();
            int courtUltimatums = 0, foreignAid = 0;
            var firstMonth = new List<int>();
            var conquerors = new Dictionary<string, int>();
            var fallen = new Dictionary<string, int>();
            for (int seed = 0; seed < seeds; seed++)
            {
                UnityEngine.Random.InitState(1129 + 7919 * seed);
                var sim = new GameState(data);
                int startYear = sim.Year;
                for (int xun = 0; xun < years * 12 * GameState.XunPerMonth; xun++)
                {
                    var r = Xun(sim, 1);
                    foreach (string line in r?.Lines ?? new List<string>())
                    {
                        if (line.Contains("最後通牒") && GameState.FindFaction(map.Factions.FirstOrDefault(f => line.Contains(f.Label))?.id)?.Court == true) courtUltimatums++;
                        if (line.Contains("輸糧借兵")) foreignAid++;
                    }
                    if (sim.FactionWorld.realms != null && firstMonth.Count == seed && sim.XunIndex == 0)
                        firstMonth.Add(FindRealm(sim, "sute").silver);
                    if (xun == years * 12 * GameState.XunPerMonth - 1)
                        foreach (var realm in sim.FactionWorld.realms ?? Array.Empty<FactionRealm>())
                        {
                            var f = GameState.FindFaction(realm.id);
                            if (f == null) continue;
                            int gained = realm.holdings.Count(h => !f.Controls(h));
                            if (gained > 0) conquerors[f.Label] = conquerors.TryGetValue(f.Label, out int c) ? c + gained : gained;
                            if (realm.holdings.Length == 0) fallen[f.Label] = fallen.TryGetValue(f.Label, out int d) ? d + 1 : 1;
                        }
                    if (sim.XunIndex != 0 || sim.Month != 1) continue;
                    int year = sim.Year - startYear;
                    if (year <= 0) continue;
                    var w = sim.FactionWorld;
                    int alive = Orthodox.Count(id => FindRealm(sim, id)?.holdings?.Length > 0 && GameState.FindFaction(id).notables?.Length > 0);
                    var cells = Houses.Select(id =>
                    {
                        var realm = FindRealm(sim, id);
                        return realm?.holdings?.Length > 0 ? $"{realm.silver}/{sim.KeqingOf(id).Length}" : "滅";
                    }).Concat(new[] { $"{alive}/{Orthodox.Length}", w.aiResourceSilver.ToString(), $"{w.keqingHired}/{w.keqingLeftUnpaid}/{w.keqingScattered}" }).ToArray();
                    if (!rows.TryGetValue(year, out var list)) rows[year] = list = new List<string[]>();
                    list.Add(cells);
                }
            }
            foreach (var pair in rows.OrderBy(p => p.Key))
            {
                var cols = Enumerable.Range(0, pair.Value[0].Length).Select(c => MedianCell(pair.Value.Select(v => v[c]))).ToArray();
                md.AppendLine($"| {pair.Key} | {string.Join(" | ", cols)} | {courtUltimatums} |");
            }
            md.AppendLine();
            md.AppendLine($"{years} 年後（{seeds} 種子合計）奪得他人據點：{string.Join("、", conquerors.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))}");
            md.AppendLine();
            md.AppendLine($"{years} 年後覆滅次數：{string.Join("、", fallen.OrderByDescending(p => p.Value).Select(p => $"{p.Key} {p.Value}"))}");
            md.AppendLine();
            MapFaction.LegacyCourt = false;
            Check(firstMonth.All(v => v > 9000), $"模擬中粟特商團首月銀庫 {string.Join("、", firstMonth)}（皆 > 9000）");
            if (rows.TryGetValue(Math.Min(3, years), out var y3))
            {
                string Med(int col) => MedianCell(y3.Select(v => v[col]));
                bool Kept(int col) => Med(col) == "滅" || int.Parse(Med(col).Split('/')[0]) > 9000;
                Check(Kept(0) && Kept(1), $"第 3 年經濟勢力銀庫仍留得住（粟特 {Med(0)}、鹽幫 {Med(1)}；銀/客）");
            }
            Check(courtUltimatums == 0, $"朝廷不送最後通牒（{courtUltimatums}）");
            Check(foreignAid == 0, $"不再出現外邦「輸糧借兵」（{foreignAid}）");
            Check(Orthodox.All(id => GameState.FindFaction(id).notables?.Length > 0), "名門（少林、華嶽、樓觀、五龍、峨眉、赤城、祝融）皆有名宿高手");

            md.AppendLine();
            md.AppendLine($"結果：{(failures == 0 ? "全部通過" : $"失敗 {failures} 項")}");
            File.WriteAllText(Path.Combine(@"C:\Dev\wuxia-ops", outName + ".md"), md.ToString(), new UTF8Encoding(false));
            Debug.Log($"[S2ECON] done, failures={failures}");
            if (failures == 0) Debug.Log("RESGANG PASS");
            return failures;
        }

        private static string MedianCell(IEnumerable<string> values)
        {
            var parts = values.Select(v => v.Split('/')).ToArray();
            if (parts.Any(p => p.Any(x => !int.TryParse(x, out _)))) return values.GroupBy(v => v).OrderByDescending(g => g.Count()).First().Key;
            return string.Join("/", Enumerable.Range(0, parts[0].Length).Select(i =>
            {
                var sorted = parts.Select(p => int.Parse(p[i])).OrderBy(v => v).ToArray();
                return sorted[sorted.Length / 2].ToString();
            }));
        }

        private static FactionRealm FindRealm(GameState s, string id) => s.FactionWorld.realms?.FirstOrDefault(r => r.id == id);

        private static void SetFlag(GameState s, string id, int value)
        {
            var flag = (s.Story.flags ?? Array.Empty<StoryValue>()).FirstOrDefault(f => f.id == id);
            if (flag != null) flag.value = value;
        }

        private static MonthlyReport Xun(GameState s, int count)
        {
            MonthlyReport last = null;
            for (int i = 0; i < count; i++)
            {
                if (s.RaidReady) s.FinishRaid(UnityEngine.Random.value < .6f);
                if (s.PendingDiploEvent != null) s.ResolveDiploEvent(0);
                if (s.FactionWorld.envoy != null) s.AnswerFactionEnvoy("reject");
                last = s.EndMonth();
            }
            return last;
        }
    }
}
#endif
