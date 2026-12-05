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
    /// v1129 T49 (read-only research for 書攤 prices): replays the balance-sim styles (<see cref="BalanceSimCore.ProbeXuns"/>)
    /// and reads the game's own silver ledger (<see cref="GameState.MonthlyResourceBreakdown"/>, the 「銀兩」 breakdown the
    /// player sees) after every settled 旬. Income per 旬 = monthly ledger ÷ 3 (one 旬 = 1/3 month). "gross" = sum of the
    /// positive rows (建築產出、藏經閣工藝、據點上繳、通商、朝貢、堂口、地利、去留約定); "net" = gross − 維護／整修／俸祿.
    /// One-off action earnings (茶寮營生、經營作坊、戰利) are not recurring income and are not counted.
    /// Output: C:\Dev\wuxia-ops\v1129_t49_price_probe.md. Env WUXIA_T49_SEEDS (default 5), WUXIA_T49_YEARS (default 3).
    /// </summary>
    public static class T49PriceProbeV1129
    {
        public static void Run()
        {
            int seeds = int.TryParse(Environment.GetEnvironmentVariable("WUXIA_T49_SEEDS"), out int n) ? n : 5;
            int years = int.TryParse(Environment.GetEnvironmentVariable("WUXIA_T49_YEARS"), out int y) ? y : 3;
            var rows = new List<(string style, int seed, int year, float gross, float net, int silver, int inflow)>();
            int pending = 0, startSilver = GameData.Load().Start.silver;
            GameState.SilverGainObserver = gain => pending += gain;
            try
            {
                BalanceSimCore.ProbeXuns(years, seeds, (style, seed, xun, state) =>
                {
                    var ledger = state.MonthlyResourceBreakdown(0);
                    float gross = ledger.Where(row => row.value > 0).Sum(row => row.value) / 3f;
                    float net = ledger.Sum(row => row.value) / 3f;
                    // The first 旬 of a run also saw the new game's opening purse being set; that is not income.
                    int inflow = xun == 0 ? Math.Max(0, pending - startSilver) : pending;
                    pending = 0;
                    rows.Add((style, seed, xun / (12 * GameState.XunPerMonth) + 1, gross, net, state.Silver, inflow));
                });
            }
            finally { GameState.SilverGainObserver = null; }
            var start = new GameState(GameData.Load()).MonthlyResourceBreakdown(0);
            float startGross = start.Where(row => row.value > 0).Sum(row => row.value) / 3f;
            float startNet = start.Sum(row => row.value) / 3f;

            var md = new StringBuilder();
            md.AppendLine("# v1129 T49 書攤定價探針：每旬銀兩收入");
            md.AppendLine();
            md.AppendLine($"產生時間 {DateTime.Now:yyyy-MM-dd HH:mm}。重播 BalanceSimCore 五種玩法 × {seeds} 種子 × {years} 年（同 v1129 平衡模擬的種子與腳本），" +
                "每結算一旬讀一次遊戲內「銀兩」月帳（MonthlyResourceBreakdown），÷3 得每旬。帳面毛收入＝正項合計；帳面淨收入＝毛收入−維護−整修−俸祿（帳面不含一次性行動所得）。" +
                "「實收」＝該旬內銀兩每一次增加的合計（GameState.Silver 增加時記錄：茶寮營生、經營作坊、事件、戰利、月結收入全部計入，支出不扣）。");
            md.AppendLine();
            md.AppendLine($"開局（新檔，未行動）：每旬毛收入 {startGross:0.#}、淨收入 {startNet:0.#}；帳目：{string.Join("、", start.Select(row => $"{row.source} {row.value}"))}（月額）。");
            md.AppendLine();
            md.AppendLine("| 玩法 | 年 | 實收/旬 平均 | 實收/旬 中位 | 最小 | 最大 | 帳面毛收入/旬 中位 | 帳面淨收入/旬 中位 | 最小 | 最大 | 年末存銀 中位 |");
            md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
            foreach (string style in BalanceSimCore.Styles.Concat(new[] { "全部" }))
                for (int year = 1; year <= years; year++)
                {
                    var set = rows.Where(r => (style == "全部" || r.style == style) && r.year == year).ToArray();
                    if (set.Length == 0) continue;
                    var ends = set.GroupBy(r => (r.style, r.seed)).Select(g => g.Last().silver).ToArray();
                    md.AppendLine($"| {style} | {year} | {set.Average(r => r.inflow):0.#} | {Median(set.Select(r => (float)r.inflow)):0.#} | {set.Min(r => r.inflow)} | {set.Max(r => r.inflow)} | " +
                        $"{Median(set.Select(r => r.gross)):0.#} | {Median(set.Select(r => r.net)):0.#} | {set.Min(r => r.net):0.#} | {set.Max(r => r.net):0.#} | {Median(ends.Select(v => (float)v)):0} |");
                    if (style == "全部")
                        Debug.Log($"T49 PRICE PROBE year {year} inflow mean {set.Average(r => r.inflow):0.##} median {Median(set.Select(r => (float)r.inflow)):0.##} " +
                            $"ledger gross median {Median(set.Select(r => r.gross)):0.##} net median {Median(set.Select(r => r.net)):0.##}");
                }
            File.WriteAllText(@"C:\Dev\wuxia-ops\v1129_t49_price_probe.md", md.ToString(), new UTF8Encoding(false));
            Debug.Log($"T49 PRICE PROBE start gross {startGross:0.##} net {startNet:0.##}; rows {rows.Count}");
            Debug.Log("T49 PRICE PROBE DONE");
        }

        private static float Median(IEnumerable<float> values)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            if (sorted.Length == 0) return 0;
            return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2f;
        }
    }
}
#endif
