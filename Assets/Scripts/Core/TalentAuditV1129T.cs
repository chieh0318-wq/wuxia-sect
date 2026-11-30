#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T (editor only): behaviour checks behind the talent audit — what really happens after creation
    /// (進階、洗除、散功易悟), 大器晚成 on every martial gain, life-skill 修習速度, which talent keys any code reads,
    /// and the per-旬 insight cadence. Entry: Wuxia.EditorTools.TalentAuditV1129T.Run →
    /// C:\Dev\wuxia-ops\v1129_talent_checks_T.md, log 「[TalentT] failures=N」.
    /// </summary>
    public static class TalentAuditV1129TCore
    {
        public static int RunAll()
        {
            var data = GameData.Load();
            var rows = new List<(string check, string measured, bool ok)>();
            void Row(string check, string measured, bool ok) => rows.Add((check, measured, ok));

            // 1. 進階 (effects talent → effects talent): 劍心初萌 → 劍癡 must add 劍癡's study +15% and cap +1.
            {
                var s = Hero(data, "jianxin");
                var sword = Line(s, "sword");
                string capBefore = sword.cap;
                float studyBefore = Study(s, "sword");
                bool done = s.HeroUpgradeTalent("jianxin", "jianchi");
                Row("進階 劍心初萌→劍癡：劍法修習加成 +15、上限 +1（SS 以下）",
                    $"成功={done}；修習加成 {studyBefore}→{Study(s, "sword")}；劍法上限 {capBefore}→{sword.cap}",
                    done && Study(s, "sword") == studyBefore + 15 &&
                    RankSystem.Index(sword.cap) == Math.Min(RankSystem.Index(capBefore) + 1, RankSystem.Index(RankSystem.NormalMaxCap)));
            }
            // 1b. upgrade never pushes a cap past SS.
            {
                var s = Hero(data, "jianxin");
                var sword = Line(s, "sword");
                sword.cap = "SS";
                s.HeroUpgradeTalent("jianxin", "jianchi");
                Row("進階時上限不超過一般上限 SS", $"劍法上限 SS→{sword.cap}", sword.cap == "SS");
            }
            // 2. 洗除：舊傷在身 (根骨 −2) gives the 2 points back; 拙於言辭 (魅力 −4); 資質駑鈍 (主修 −20%).
            foreach (var (flaw, key, delta) in new[] { ("jiushang", "con", 2f), ("kouzhuo", "cha", 4f), ("dunwu", "martial", 20f) })
            {
                var s = Hero(data, flaw);
                float before = key == "martial" ? Study(s, "martial") : s.HeroAttributes[AttributeSystem.Index(key)];
                bool done = s.HeroCleanseTalent(flaw);
                float after = key == "martial" ? Study(s, "martial") : s.HeroAttributes[AttributeSystem.Index(key)];
                Row($"洗除【{TalentTips.Name(flaw)}】還原懲罰", $"成功={done}；{key} {before}→{after}", done && Mathf.Approximately(after - before, delta));
            }
            // 3. 散功易悟：博聞強記 (悟性 +2) → 鷹視 removes the +2, adds 鷹視.
            {
                var s = Hero(data, "bowen");
                int wit = s.HeroAttributes[AttributeSystem.Index("wit")];
                bool done = s.HeroReplaceTalent("bowen", "keen_eye");
                int after = s.HeroAttributes[AttributeSystem.Index("wit")];
                Row("散功易悟 博聞強記→鷹視：悟性 −2、取得鷹視", $"成功={done}；悟性 {wit}→{after}；天賦 {string.Join(",", s.Protagonist.talents)}",
                    done && after == wit - 2 && s.Protagonist.talents.Contains("keen_eye"));
            }
            // 3b. 散功易悟 of 聞雞起舞 takes the extra action point away again.
            {
                var s = Hero(data, "wenji");
                int ap = s.ApMax;
                s.HeroReplaceTalent("wenji", "keen_eye");
                Row("散功易悟 聞雞起舞：行動力上限 −1", $"行動力上限 {ap}→{s.ApMax}", s.ApMax == ap - 1);
            }
            // 3c. exclusive groups: 相鐵 holder cannot also learn 爐火純青 (it upgrades instead).
            {
                bool ok = !TalentRules.Compatible("pure_forge", new[] { "inspect_iron" }) && TalentRules.Compatible("pure_forge", new[] { "keen_eye" });
                Row("互斥組：相鐵與爐火純青不可並存", ok ? "相鐵持有者不能另學爐火純青" : "互斥未生效", ok);
            }
            // 4. 大器晚成 on every martial gain (StudyMultiplier is what drill / spar / battle / hall / realm use).
            {
                var s = new GameState(data);
                SetYear(s, 1);
                float y1 = s.StudyMultiplier("sword");
                SetYear(s, 4);
                float y4 = s.StudyMultiplier("sword");
                float life = s.StudyMultiplier("medicine");
                Row("大器晚成（主角固有）：前三年 ×0.9、第四年起 ×1.3（操練／切磋／實戰同樣適用）",
                    $"劍法修練倍率 第1年 {y1:0.00}、第4年 {y4:0.00}；醫術（生活）{life:0.00}",
                    Mathf.Approximately(y1, .9f) && Mathf.Approximately(y4, 1.3f) && Mathf.Approximately(life, 1f));
            }
            // 5. life-skill 修習速度: 家傳醫術 +20% medicine → 熟練 per task 4 → ≈4.8.
            {
                float plain = LifeGain(Hero(data), "medicine"), talented = LifeGain(Hero(data, "jiachuan_yi"), "medicine");
                Row("家傳醫術：醫術熟練 +20%（每次派工）", $"每次平均 無天賦 {plain:0.00}、有天賦 {talented:0.00}",
                    Mathf.Abs(talented / plain - 1.2f) < .06f);
            }
            // 6. 歷練 buckets.
            {
                string[] none = { "talk", "lodge" };
                bool ok = none.All(a => GameState.ActivityBucket(a) == null) && GameState.ActivityBucket("commerce") == "commerce" &&
                          GameState.ActivityBucket("teahouse_trade") == "commerce" && GameState.ActivityBucket("train") == "combat" &&
                          GameState.ActivityBucket("farming") == "farming" && GameState.ActivityBucket("explore") == "travel";
                Row("歷練分類：問敘／安頓不算實戰；經商・茶寮→經商；操練→實戰；耕作→農務；巡訪→探險",
                    string.Join("、", new[] { "talk", "lodge", "commerce", "teahouse_trade", "train", "farming", "explore", "forge_gear", "medicine" }
                        .Select(a => $"{a}={GameState.ActivityBucket(a) ?? "（不計）"}")), ok);
            }
            // 7. every key in talents.json has a reader.
            string sources = string.Join("\n", Directory.GetFiles(Path.Combine(Application.dataPath, "Scripts"), "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains("TalentAudit")).Select(File.ReadAllText));
            var talents = M2Data.Load<TalentCatalog>("talents").talents ?? Array.Empty<CreationOption>();
            foreach (var key in talents.SelectMany(t => (t.modifiers ?? Array.Empty<GameEffect>()).Select(m => ("modifier", m.key))
                         .Concat((t.effects ?? Array.Empty<GameEffect>()).Select(e => ("effect", e.key)))).Distinct())
            {
                bool read = key.Item1 == "modifier"
                    ? Regex.IsMatch(sources, $"TalentValue\\([^;]*\"{Regex.Escape(key.Item2)}\"") ||
                      (key.Item2 is "farming" or "commerce" or "teaching" or "construction" or "forge") // via TalentKeyFor / ProductionMultiplier
                    : sources.Contains($"case \"{key.Item2}\"");
                string users = string.Join("、", talents.Where(t => (key.Item1 == "modifier" ? t.modifiers : t.effects)?.Any(e => e.key == key.Item2) == true).Select(t => t.name));
                Row($"鍵 {key.Item2}（{key.Item1}）有程式讀取", users, read);
            }
            // 8. per-旬 insight cadence keeps the monthly odds (talent_growth: 24% base).
            {
                UnityEngine.Random.InitState(1129);
                float perXun = GameState.XunChance(.24f);
                int months = 20000, hits = 0;
                for (int m = 0; m < months; m++)
                    if (Enumerable.Range(0, 3).Any(_ => UnityEngine.Random.value < perXun)) hits++;
                Row("領悟機率：月 24% → 每旬擲骰後每月實際", $"每旬 {perXun:P1}；模擬每月 {hits / (float)months:P1}", Mathf.Abs(hits / (float)months - .24f) < .02f);
            }

            int bad = rows.Count(r => !r.ok);
            var md = new StringBuilder();
            md.AppendLine("# v1129 T 天賦行為檢查（batch）");
            md.AppendLine();
            md.AppendLine($"產生時間 {DateTime.Now:yyyy-MM-dd HH:mm}。{rows.Count} 項，失敗 {bad} 項。");
            md.AppendLine();
            md.AppendLine("| 檢查 | 實測 | 結果 |");
            md.AppendLine("|---|---|---|");
            foreach (var r in rows) md.AppendLine($"| {r.check} | {r.measured.Replace("|", "／")} | {(r.ok ? "✓" : "✗")} |");
            File.WriteAllText(@"C:\Dev\wuxia-ops\v1129_talent_checks_T.md", md.ToString(), new UTF8Encoding(false));
            Debug.Log($"[TalentT] checks={rows.Count} failures={bad}");
            foreach (var r in rows.Where(r => !r.ok)) Debug.LogWarning($"[TalentT] FAIL {r.check}: {r.measured}");
            return bad;
        }

        private static GameState Hero(GameData data, params string[] talents)
        {
            var s = new GameState(data);
            s.Protagonist.talents = talents;
            foreach (string id in talents) s.ApplyEffects(TalentRules.Option(id)?.effects);
            s.RefillAp();
            return s;
        }

        private static SkillLine Line(GameState s, string id) => Array.Find(s.Protagonist.lines, l => l.id == id);

        private static float Study(GameState s, string id) =>
            (s.Protagonist.study ?? Array.Empty<StoryValue>()).FirstOrDefault(v => v?.id == id)?.value ?? 0;

        private static void SetYear(GameState s, int year) =>
            typeof(GameState).GetProperty("Year").SetValue(s, year);

        /// <summary>Average 熟練 xp per medicine task over many tasks (rank-ups counted as LifeProgressMax each).</summary>
        private static float LifeGain(GameState s, string skill)
        {
            UnityEngine.Random.InitState(7);
            var line = Line(s, skill);
            line.cap = "SSS";
            line.rank = "E"; // room for the whole run
            float Total() => RankSystem.Index(line.rank) * GameState.LifeProgressMax + (s.WorkPractice(GameState.HeroId, skill)?.xp ?? 0);
            s.PracticeWork(GameState.HeroId, skill);
            line.cap = "SSS";
            float start = Total();
            const int tasks = 60;
            for (int i = 0; i < tasks; i++) { s.PracticeWork(GameState.HeroId, skill); line.cap = "SSS"; }
            return (Total() - start) / tasks;
        }
    }
}
#endif
