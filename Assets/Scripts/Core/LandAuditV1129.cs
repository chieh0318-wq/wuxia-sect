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
    /// v1129 L (editor only): courtyard land audit. Lists every courtyard cell of a fresh 草創 start (lot, corner,
    /// unlocked, occupant, buildable with a 1-cell building), the build-menu availability of every building with the
    /// reason text the menu would show, checks 「空格數 = 容量 − 已用」, re-checks the v1127 17/17 save through
    /// save/load, fills the courtyard to the brim, and expands one scale to report the new lots/cells.
    /// Entry: Wuxia.EditorTools.LandAuditV1129.Run → C:\Dev\wuxia-ops\v1129_land_audit.md. Throws on any failed check.
    /// </summary>
    public static class LandAuditCore
    {
        public static void Run()
        {
            var data = GameData.Load();
            var sb = new StringBuilder();
            var failures = new List<string>();
            void Check(bool ok, string what) { if (!ok) failures.Add(what); sb.AppendLine($"- {(ok ? "PASS" : "FAIL")}：{what}"); }

            var s = new GameState(data);
            int lots = data.Start.slots.Length;
            var probe = new BuildingData { id = "_probe1", name = "一格探針", footprint = 1 };
            sb.AppendLine("# v1129 L 土地審核（自動產生）");
            sb.AppendLine();
            sb.AppendLine($"地塊總數 {lots}（每塊 4 格）；各規模地塊／格數：" + string.Join("、",
                Enumerable.Range(0, GameState.Scales.Length).Select(i =>
                    $"{GameState.Scales[i].name} {s.LotsAtScale(i)} 塊／{s.LandAtScale(i)} 格（舊 land 欄 {GameState.Scales[i].land}，已不使用）")));
            sb.AppendLine();
            AppendCells(s, sb, "草創開局");
            int emptyUnlocked = EmptyUnlockedCells(s).Count;
            Check(s.LandCapacity == 36, $"草創容量 = 9 塊 × 4 = 36（實得 {s.LandCapacity}）");
            Check(emptyUnlocked == s.LandCapacity - s.LandUsed, $"空的已解鎖格 {emptyUnlocked} = 容量 {s.LandCapacity} − 已用 {s.LandUsed}");
            Check(EmptyUnlockedCells(s).All(cell => s.CanPlaceInCells(cell, probe)), "每一個空的綠色格都能放下 1 格建築");
            AppendMenu(s, data, sb);
            foreach (var b in data.Buildings)
            {
                string reason = s.BuildBlockReason(b);
                Check((reason == null) == s.IsAvailable(b), $"{b.name}：選單可建={s.IsAvailable(b)} 與原因文字一致");
                if (s.IsAvailable(b))
                    Check(Enumerable.Range(0, s.Buildings.Length).Any(i => s.CanPlaceInCells(i, b)), $"{b.name}：可建時確實有錨點放得下");
            }

            // v1127 N1 regression: starting compound + 伙房 + 山門茶寮 (old footprint sum 17) through save/load.
            var old = new GameState(data);
            foreach (var (id, lot) in new[] { ("kitchen", 4), ("teahouse", 0) })
            {
                var building = data.Buildings.First(b => b.id == id);
                int anchor = Enumerable.Range(0, old.Buildings.Length).Where(i => old.CanPlaceInCells(i, building))
                    .OrderBy(i => i % lots == lot ? 0 : 1).First();
                old.Buildings[anchor] = building;
            }
            int oldSum = old.Buildings.Where(b => b != null).Sum(GameState.Footprint);
            string path = Path.Combine(Application.temporaryCachePath, "v1129_l_save.json");
            Check(old.Save(path), "舊例存檔寫入");
            var loaded = GameState.LoadSave(data, path);
            Check(loaded != null, "舊例存檔讀回");
            if (loaded != null)
            {
                var field = data.Buildings.First(b => b.id == "field");
                var veg = data.Buildings.First(b => b.id == "vegetable");
                sb.AppendLine();
                sb.AppendLine($"舊例（開局＋伙房＋茶寮）：舊算法占地加總 {oldSum}／舊容量 {GameState.Scales[0].land}；" +
                    $"新算法 用地 {loaded.LandUsed}／{loaded.LandCapacity}；田地可建={loaded.IsAvailable(field)}、菜圃可建={loaded.IsAvailable(veg)}");
                Check(loaded.IsAvailable(field) && loaded.IsAvailable(veg), "舊例讀檔後 田地、菜圃 可建");
                Check(EmptyUnlockedCells(loaded).Count == loaded.LandCapacity - loaded.LandUsed, "舊例讀檔後 空格數 = 容量 − 已用");
            }

            // Fill with the smallest repeatable building until nothing fits; land must reach capacity exactly.
            var fill = new GameState(data);
            var filler = data.Buildings.First(b => b.id == "vegetable");
            int placed = 0;
            for (int i = 0; i < fill.Buildings.Length; i++)
                if (fill.CanPlaceInCells(i, filler)) { fill.Buildings[i] = filler; placed++; }
            sb.AppendLine();
            sb.AppendLine($"填滿測試：放入 {placed} 座菜圃後 用地 {fill.LandUsed}／{fill.LandCapacity}；選單原因：{fill.BuildBlockReason(filler)?.Replace("\n", " ")}");
            Check(fill.LandUsed == fill.LandCapacity, "填滿後 用地 = 容量");
            Check(data.Buildings.All(b => !fill.IsAvailable(b)), "填滿後選單沒有任何可建建築");
            int lotsBefore = fill.UnlockedLots, capBefore = fill.LandCapacity;
            fill.Story.sectScale = 1;
            sb.AppendLine($"擴建到{GameState.Scales[1].name}：新開 {fill.UnlockedLots - lotsBefore} 塊地、{fill.LandCapacity - capBefore} 格；" +
                $"用地 {fill.LandUsed}／{fill.LandCapacity}；菜圃可建={fill.IsAvailable(filler)}");
            Check(fill.LandCapacity - capBefore == 16 && fill.IsAvailable(filler), "擴建後多 4 塊 16 格且可再建");
            sb.AppendLine();
            AppendCells(fill, sb, $"填滿後擴建至{GameState.Scales[1].name}");

            sb.AppendLine(failures.Count == 0 ? "結果：全部通過" : $"結果：{failures.Count} 項失敗");
            File.WriteAllText(@"C:\Dev\wuxia-ops\v1129_land_audit.md", sb.ToString(), new UTF8Encoding(false));
            Debug.Log($"[LandAudit] v1129 L {(failures.Count == 0 ? "PASS" : "FAIL " + string.Join(" | ", failures))}");
            if (failures.Count > 0) throw new InvalidOperationException("v1129 land audit failed: " + string.Join(" | ", failures));
        }

        private static List<int> EmptyUnlockedCells(GameState s)
        {
            var occupied = s.OccupiedCells();
            return Enumerable.Range(0, s.Buildings.Length).Where(i => s.PlotUnlocked(i) && !occupied.Contains(i)).ToList();
        }

        private static void AppendCells(GameState s, StringBuilder sb, string title)
        {
            int lots = s.Data.Start.slots.Length;
            var owner = new Dictionary<int, string>();
            for (int i = 0; i < s.Buildings.Length; i++)
                if (s.Buildings[i] != null && s.PlotUnlocked(i))
                    foreach (int c in s.FootprintCells(i, s.Buildings[i]))
                        owner[c] = c == i ? s.Buildings[i].name : $"{s.Buildings[i].name}(延伸)";
            var probe = new BuildingData { id = "_probe1", name = "一格探針", footprint = 1 };
            sb.AppendLine($"## {title}：用地 {s.LandUsed}／{s.LandCapacity}");
            sb.AppendLine();
            sb.AppendLine("| 地塊 | 規模 | 格0 | 格1 | 格2 | 格3 |");
            sb.AppendLine("|---|---|---|---|---|---|");
            for (int lot = 0; lot < lots; lot++)
            {
                var slot = s.Data.Start.slots[lot];
                var cells = Enumerable.Range(0, 4).Select(corner =>
                {
                    int i = lot + corner * lots;
                    if (!s.PlotUnlocked(i)) return "未解鎖";
                    if (owner.TryGetValue(i, out var name)) return name;
                    return s.CanPlaceInCells(i, probe) ? "空・可建" : "空・不可建!";
                });
                sb.AppendLine($"| {lot} | {GameState.Scales[Mathf.Clamp(slot.scale, 0, GameState.Scales.Length - 1)].name} | {string.Join(" | ", cells)} |");
            }
            sb.AppendLine();
        }

        private static void AppendMenu(GameState s, GameData data, StringBuilder sb)
        {
            sb.AppendLine("## 草創開局建造選單（用地／規模／棟數判斷，未含銀材）");
            sb.AppendLine();
            sb.AppendLine("| 建築 | 占地 | 可建 | 選單原因 |");
            sb.AppendLine("|---|---|---|---|");
            foreach (var b in data.Buildings)
                sb.AppendLine($"| {b.name} | {GameState.Footprint(b)} | {(s.IsAvailable(b) ? "是" : "否")} | {(s.BuildBlockReason(b) ?? "").Replace("\n", " ").Trim()} |");
            sb.AppendLine();
        }
    }
}
#endif
