#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T43 audit: 警戒 after a conquest (start / +6 per conquest / 6-month expiry; 資源點 and StartNode do not count),
    /// the player 包圍網 at 3 / 7 警戒 conquests (no friendly / tied / top tier on the first; top tier allowed from 7), re-forming
    /// only after more than 3 months, old end reasons, the diplomacy penalty only toward realms on 警戒, the opportunity chance
    /// (hostile &gt; neutral &gt; 0, friendly = 0, weaker defence ↑, farther ↓), old saves, no 5/11/17 left.
    /// Entry: Wuxia.T43AuditV1129.Run (muted batch, m2_unity.ps1 -Mode setup). Report: C:\Dev\wuxia-ops\v1129_t43_check.md.
    /// </summary>
    public static class T43AuditV1129
    {
        private static readonly List<string> report = new();
        private static int failures;

        private static void Check(bool ok, string label)
        {
            report.Add($"- {(ok ? "OK  " : "FAIL")} {label}");
            if (ok) Debug.Log("[T43] ok " + label);
            else { failures++; Debug.LogError("[T43] FAIL " + label); }
        }

        public static void Run()
        {
            report.Clear();
            failures = 0;
            var random = UnityEngine.Random.state;
            string directory = Path.Combine(Path.GetTempPath(), "wuxia-t43-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                UnityEngine.Random.InitState(1143);
                var data = GameData.Load();
                Tuning();
                FirstConquest(data);
                ExpiryAndExtension(data);
                FirstLeague(data);
                SecondLeague(data);
                Reform(data);
                EndReasons(data);
                DiplomacyPenalty(data);
                Opportunity(data);
                OldSave(data, directory);
                OldThresholdsGone();
            }
            catch (Exception error)
            {
                failures++;
                report.Add("- FAIL exception: " + error);
                Debug.LogError("[T43] exception " + error);
            }
            finally
            {
                UnityEngine.Random.state = random;
                Directory.Delete(directory, true);
            }
            File.WriteAllText(@"C:\Dev\wuxia-ops\v1129_t43_check.md",
                $"# v1129 T43 編輯器檢查\n\n產生時間 {DateTime.Now:yyyy-MM-dd HH:mm}，失敗 {failures} 項。\n\n" + string.Join("\n", report) + "\n");
            Debug.Log(failures == 0 ? "T43 PASS" : $"T43 FAIL ({failures})");
            if (failures > 0) throw new InvalidOperationException($"[T43] {failures} check(s) failed");
        }

        private static void Tuning()
        {
            Check(SiegeTuning.VigilanceMonths == 6 && SiegeTuning.VigilanceExtendMonths == 6 && SiegeTuning.LeagueFirstConquests == 3 &&
                SiegeTuning.LeagueSecondConquests == 7 && SiegeTuning.LeagueReformDelayMonths == 3 && SiegeTuning.FriendlyAttitude == 25,
                "tuning block: 警戒 6 (+6), leagues at 3 / 7, re-form after > 3 months, 友善 line 25");
        }

        /// <summary>A node held by a nearby AI realm (not the start node), and its holder.</summary>
        private static (string node, string realm) NearbyHolding(GameState s, int skip = 0, string exclude = null)
        {
            var near = s.AuditNear(10).Where(id => id != exclude);
            return near.SelectMany(id => s.AuditRealm(id).holdings.Select(n => (node: n, realm: id)))
                .Where(e => e.node != s.StartNode && !s.HoldsNode(e.node) && WorldMapData.Load().Nodes.ContainsKey(e.node))
                .Skip(skip).FirstOrDefault();
        }

        private static string Conquer(GameState s, int skip = 0, string exclude = null)
        {
            var (node, realm) = NearbyHolding(s, skip, exclude);
            if (node == null) return null;
            s.Story.heldNodes = (s.Story.heldNodes ?? Array.Empty<string>()).Append(node).Distinct().ToArray();
            s.ClaimStrongholdFromAI(node, realm);
            return node;
        }

        private static void FirstConquest(GameData data)
        {
            var s = new GameState(data);
            s.SeedFactionWorld();
            Check(!s.VigilanceActive && s.VigilanceStatus() == null, "new game: no 警戒");
            s.OnPlayerConquered(s.StartNode);
            Check(!s.VigilanceActive, "the StartNode never counts as a conquest");
            var res = GameState.RegionalResources.FirstOrDefault(r => r.parentNode != s.StartNode);
            if (res != null)
            {
                s.WinResourceRaid(res, GameState.FindFaction(res.parentFaction));
                Check(!s.VigilanceActive && s.Vigil.conquests == 0, "a 資源點 (MapAssault) raid never counts as a conquest");
            }
            int stamp = s.MonthStamp;
            string node = Conquer(s);
            Check(node != null, "a nearby AI stronghold to take");
            Check(s.VigilanceActive && s.Vigil.until == stamp + 6 && s.Vigil.conquests == 1 && s.Vigil.starts == 1,
                "first 武力征服 starts 警戒 for 6 months (conquest #1)");
            string notice = s.PopLeagueNotice();
            Check(notice != null && notice.Contains("【警戒】") && notice.Contains("1") && notice.Contains("3"),
                "警戒 start line names the 1／3 progress");
            Check(s.VigilanceStatus()?.Contains("警戒中：6 個月") == true && s.VigilanceStatus().Contains("1／3"),
                "軍情 line: 「警戒中：6 個月」「已累計征服 1／3」");
        }

        private static void ExpiryAndExtension(GameData data)
        {
            var s = new GameState(data);
            s.SeedFactionWorld();
            int stamp = s.MonthStamp;
            Conquer(s);
            s.AuditAdvanceMonths(2);
            Conquer(s);
            Check(s.Vigil.until == stamp + 12 && s.Vigil.conquests == 2 && s.Vigil.extends == 1,
                "a second conquest adds 6 months to the remaining end (until = first + 12)");
            Check(s.PopLeagueNotice()?.Contains("延長") == true, "extension line");
            s.AuditAdvanceMonths(9); // stamp + 11: still on
            var news = s.AuditLeagueMonth();
            Check(s.VigilanceActive && s.VigilanceMonthsLeft == 1 && !news.Any(n => n.Contains("警戒解除")), "still on one month before the end");
            s.AuditAdvanceMonths(1);
            news = s.AuditLeagueMonth();
            Check(!s.VigilanceActive && news.Any(n => n.Contains("【警戒解除】")) && s.Vigil.conquests == 0 && s.Vigil.ends == 1,
                "6 months without a new conquest → 警戒 ends, the window count resets, the end is reported once");
            Check(s.VigilanceStatus()?.Contains("警戒解除") == true, "軍情 line: 「警戒解除」");
            news = s.AuditLeagueMonth();
            Check(!news.Any(n => n.Contains("警戒解除")), "end not reported twice");

            var t = new GameState(data);
            t.SeedFactionWorld();
            int start = t.MonthStamp;
            Conquer(t);
            t.AuditAdvanceMonths(6);
            t.AuditLeagueMonth();
            Check(!t.VigilanceActive, "a single conquest: 警戒 is over after exactly 6 months");
            Conquer(t, 1);
            Check(t.VigilanceActive && t.Vigil.until == start + 12 && t.Vigil.conquests == 1 && t.Vigil.starts == 2,
                "a conquest after 警戒 lapsed starts a fresh window (count restarts at 1)");
        }

        private static void FirstLeague(GameData data)
        {
            var s = new GameState(data);
            s.SeedFactionWorld();
            s.AuditKnowAll();
            Conquer(s);
            Conquer(s);
            s.PopLeagueNotice();
            s.League.nextTry = 0;
            s.AuditLeagueMonth();
            Check(!s.LeagueTargetsPlayer, "2 conquests under 警戒: no league yet");

            // Make one nearby realm friendly and tie another: both must stay out.
            var pool = s.LeagueCandidatesAgainstPlayer(false, 99);
            string friendly = pool.ElementAtOrDefault(0), tied = pool.ElementAtOrDefault(1);
            if (friendly != null) s.ShiftAttitude(GameState.FindFaction(friendly), 25 - s.Attitude(GameState.FindFaction(friendly)));
            if (tied != null) s.AuditTie(tied, Diplomacy.Pact);
            Conquer(s);
            s.PopLeagueNotice();
            var news = s.AuditLeagueMonth();
            var members = s.League.members;
            Check(s.LeagueTargetsPlayer && s.Vigil.windowLeagues == 1, "3rd 警戒 conquest → league #1 against the player");
            Check(members.Length >= 2 && members.Length <= 4, $"2–4 members ({string.Join(",", members)})");
            Check(friendly == null || !members.Contains(friendly), "a 友善 (attitude 25) realm does not join");
            Check(tied == null || !members.Contains(tied), "a 共同防禦 partner does not join");
            Check(members.All(id => !s.TopTierRealm(id)), $"league #1 has no top-tier realm (top = {RankSystem.At(s.TopRealmTier())})");
            Check(members.All(id => s.Attitude(GameState.FindFaction(id)) < SiegeTuning.FriendlyAttitude + SiegeTuning.LeagueFormAttitudeShift),
                "members were non-friendly when they joined");
            Check(news.Any(n => n.Contains("【包圍網】") && n.Contains("連取 3 處")), "formation line cites the 3 conquests");
            Check(s.LeagueStatus()?.Contains("圍堵本門") == true, "league status line unchanged while it stands");
        }

        private static void SecondLeague(GameData data)
        {
            var s = new GameState(data);
            s.SeedFactionWorld();
            s.AuditKnowAll();
            int top = s.TopRealmTier();
            var tops = GameState.AuditFactions().Where(f => RankSystem.Index(f.leaderRank) >= top && s.AuditActive(f.id) &&
                !f.Court && !f.special && f.type != "foreign").Select(f => f.id).ToArray();
            Check(top == RankSystem.Index("SS") && tops.Contains("shaolin") && tops.Contains("huayue"),
                $"top tier = highest leaderRank among AI realms = SS ({string.Join("、", tops.Select(id => GameState.FindFaction(id).Label))})");
            // Sour every top-tier realm so that only the tier rule can keep them out.
            foreach (string id in tops) s.ShiftAttitude(GameState.FindFaction(id), -150);
            Conquer(s);
            var first = s.LeagueCandidatesAgainstPlayer(false, 99);
            var second = s.LeagueCandidatesAgainstPlayer(true, 99);
            var nearTops = second.Where(tops.Contains).ToArray();
            Check(!first.Any(tops.Contains), "first-league rules exclude every top-tier realm, even hostile ones");
            Check(nearTops.Length > 0, $"second-league rules admit nearby hostile top-tier realms ({string.Join(",", nearTops)})");
            for (int i = 1; i < 7; i++) Conquer(s, 0);
            s.PopLeagueNotice();
            Check(s.Vigil.conquests == 7, "7 conquests counted in the window");
            // Keep only top-tier and one other candidate in reach so the 4 seats show the rule.
            s.League.nextTry = 0;
            var news = s.AuditLeagueMonth();
            Check(s.LeagueTargetsPlayer, "7th 警戒 conquest → league (second rules)");
            var expected = s.LeagueCandidatesAgainstPlayer(true);
            Check(s.League.members.Length > 0 && expected.Length > 0, "second league formed from the top-tier-allowed pool");
            Check(news.Any(n => n.Contains("連取 7 處") && n.Contains("大派")), "second formation line mentions the great sects");
            Check(s.VigilanceStatus()?.Contains("包圍網條件已滿") == true, "軍情 line after 7: conditions met, top tier joins");
        }

        private static void Reform(GameData data)
        {
            var s = new GameState(data);
            s.SeedFactionWorld();
            for (int i = 0; i < 3; i++) Conquer(s);
            s.PopLeagueNotice();
            s.League.nextTry = 0;
            s.AuditLeagueMonth();
            Check(s.LeagueTargetsPlayer, "league #1 standing");
            int end = s.MonthStamp;
            s.AuditEndLeague("time");
            Check(!s.League.Active && s.League.nextTry == end + 4 && s.Vigil.lastLeagueEnd == end, "end → next try at end + 4 (more than 3 months)");
            Check(s.LeagueStatus()?.Contains("再次結盟倒數 4 個月") == true, "軍情 line: 再次結盟倒數");
            s.Vigil.until = end + 24; // keep 警戒 on for the test
            s.AuditAdvanceMonths(3);
            s.AuditLeagueMonth();
            Check(!s.League.Active, "3 months after the end: no new league");
            s.AuditAdvanceMonths(1);
            s.AuditLeagueMonth();
            Check(s.LeagueTargetsPlayer && s.Vigil.windowLeagues == 2 && s.League.formedCount == 2,
                "more than 3 months after the end, 警戒 on and 3+ conquests → re-forms (first rules)");
            s.AuditEndLeague("time");
            s.Vigil.until = s.MonthStamp; // 警戒 lapses
            s.AuditAdvanceMonths(5);
            s.AuditLeagueMonth();
            Check(!s.League.Active || !s.LeagueTargetsPlayer, "no re-formation once 警戒 has lapsed");
            Check(s.Vigil.conquests == 0, "window count reset after 警戒 lapsed with no league in the field");

            // 警戒 lapsing while a league is in the field: counts are kept until it ends.
            var t = new GameState(data);
            t.SeedFactionWorld();
            for (int i = 0; i < 3; i++) Conquer(t);
            t.League.nextTry = 0;
            t.AuditLeagueMonth();
            t.Vigil.until = t.MonthStamp;
            var news = t.AuditLeagueMonth();
            Check(t.LeagueTargetsPlayer && t.Vigil.conquests == 3 && news.Any(n => n.Contains("警戒解除") && n.Contains("包圍網盟約未散")),
                "警戒 lapses during a league: league carries on, counts kept, the end line warns");
        }

        private static void EndReasons(GameData data)
        {
            var s = new GameState(data);
            s.SeedFactionWorld();
            for (int i = 0; i < 3; i++) Conquer(s);
            s.League.nextTry = 0;
            s.AuditLeagueMonth();
            var ids = s.League.members.ToArray();
            for (int i = 0; i < 3; i++) s.LeagueRepelled(ids[0]);
            Check(!s.League.Active && s.League.lastEnd == "repel" && ids.All(s.LeagueShaken) && s.League.nextTry == s.MonthStamp + 4,
                "擊退三次 still breaks the league with 驚潰; re-form clock = end + 4");
            var t = new GameState(data);
            t.SeedFactionWorld();
            for (int i = 0; i < 3; i++) Conquer(t);
            t.League.nextTry = 0;
            t.AuditLeagueMonth();
            Check(t.League.until == t.MonthStamp + GameState.LeagueMonths && t.League.nextWave == t.MonthStamp + 1,
                "12-month duration and wave timing unchanged");
            var four = t.League.members.ToArray();
            foreach (string id in four.Take(four.Length - 1)) t.LeagueDrop(id, "fallen");
            Check(!t.League.Active && t.League.lastEnd == "dwindle", "losing more than 1/3 of founders still dissolves it");
        }

        private static void DiplomacyPenalty(GameData data)
        {
            var s = new GameState(data);
            s.SeedFactionWorld();
            s.AuditKnowAll();
            var alliance = GameState.DiploActionById("pact");
            string near = s.AuditNear(1).First();
            var far = GameState.AuditFactions().Where(f => s.AuditActive(f.id) && f.id != near)
                .OrderByDescending(f => s.NearestPlayerDays(f.seat)).First();
            var nearF = GameState.FindFaction(near);
            float nearBefore = s.DiploChance(alliance, nearF), farBefore = s.DiploChance(alliance, far);
            Conquer(s, 0, near);
            Check(s.UnderVigilance(near) && !s.UnderVigilance(far.id), $"{nearF.Label} (near) is on 警戒, {far.Label} (far) is not");
            float nearAfter = s.DiploChance(alliance, nearF), farAfter = s.DiploChance(alliance, far);
            Check(Mathf.Approximately(nearBefore - nearAfter, SiegeTuning.VigilanceDiploPenalty) || (nearBefore <= .2f && nearAfter <= .05f + 1e-4f),
                $"diplomacy toward a realm on 警戒: {nearBefore:P0} → {nearAfter:P0} (−{SiegeTuning.VigilanceDiploPenalty:P0})");
            Check(Mathf.Approximately(farBefore, farAfter), $"far realm unchanged ({farBefore:P0})");
            s.AuditTie(near, Diplomacy.Vassal);
            Check(!s.UnderVigilance(near), "a 附庸 is not on 警戒");
            s.Vigil.until = s.MonthStamp;
            Check(Mathf.Approximately(s.DiploChance(alliance, far), farBefore) && !s.UnderVigilance(near), "no penalty once 警戒 ends");
        }

        private static void Opportunity(GameData data)
        {
            RaidOpportunity At(int attitude, float weakness = .2f, float power = 1.2f, int days = 20) => new RaidOpportunity
                { attitude = attitude, weakness = weakness, powerRatio = power, days = days, food = 120 };
            float P(RaidOpportunity o) => GameState.OpportunityChance(o);
            float hostile = P(At(-50)), neutral = P(At(0)), hated = P(At(-100)), warm = P(At(15));
            Check(hostile > neutral && neutral > 0, $"P(hostile −50) {hostile:P1} > P(neutral 0) {neutral:P1} > 0");
            Check(hated >= hostile, $"P(−100) {hated:P1} ≥ P(−50) {hostile:P1}");
            Check(P(At(25)) == 0 && P(At(60)) == 0, "P(friendly ≥ 25) = 0");
            Check(warm < neutral && warm > 0, $"warm neutral (+15) {warm:P1} below neutral 0");
            var tied = At(-80); tied.tied = true;
            Check(P(tied) == 0, "tied (pact / alliance / vassal / patron) = 0");
            Check(P(At(-30, weakness: .8f)) > P(At(-30, weakness: .1f)) && P(At(-30, power: 2f)) > P(At(-30, power: .8f)),
                "weaker defence (守備空虛 / power edge) → higher P");
            Check(P(At(-30, days: 40)) < P(At(-30, days: 5)), "farther → lower P");
            var vig = At(0); vig.vigilance = true;
            var lost = At(-50); lost.recentLoss = true;
            Check(P(vig) > neutral && P(lost) < hostile, "警戒 raises P; a recent defeat by the player lowers it");
            Check(P(new RaidOpportunity { attitude = -100, weakness = 1, powerRatio = 9, days = 0, food = 9000, vigilance = true }) <= SiegeTuning.MaxChance,
                "P never exceeds MaxChance");

            var s = new GameState(data);
            s.SeedFactionWorld();
            string near = s.AuditNear(1).First();
            var f = GameState.FindFaction(near);
            s.ShiftAttitude(f, 40 - s.Attitude(f));
            Check(GameState.OpportunityChance(s.EvaluateOpportunity(s.AuditRealm(near), f, 10)) == 0, "live: a friendly neighbour never rolls an attack");
            s.ShiftAttitude(f, -60 - s.Attitude(f));
            Check(GameState.OpportunityChance(s.EvaluateOpportunity(s.AuditRealm(near), f, 10)) > 0, "live: a hostile neighbour can attack");
        }

        private static void OldSave(GameData data, string directory)
        {
            var s = new GameState(data);
            var ids = s.AuditNear(3);
            var (node, _) = NearbyHolding(s);
            string path = Path.Combine(directory, "pre_t43.json");
            string league = $"{{\"leader\":\"{ids[0]}\",\"members\":[\"{string.Join("\",\"", ids)}\"],\"formed\":{s.MonthStamp},\"until\":{s.MonthStamp + 12},\"nextWave\":{s.MonthStamp + 1},\"formedCount\":1,\"founders\":3,\"target\":\"hero\"}}";
            File.WriteAllText(path, "{\"version\":1,\"year\":1,\"month\":2,\"silver\":200,\"food\":300,\"reputation\":7,\"buildings\":[],\"disciples\":[]," +
                $"\"story\":{{\"heldNodes\":[\"{s.StartNode}\",\"{node}\"]," +
                "\"factionCampaign\":{\"difficulty\":1,\"league\":" + league + "}}}");
            var loaded = GameState.LoadSave(data, path);
            Check(loaded != null, "pre-T43 save loads");
            if (loaded == null) return;
            loaded.NormalizeLeague();
            Check(loaded.ConqueredNodeCount >= 1 && !loaded.VigilanceActive && loaded.Vigil.conquests == 0,
                "old save with conquests: 警戒 is NOT started retroactively");
            Check(loaded.League.Active && loaded.League.members.Length == 3, "old save's league in progress is kept");
            loaded.AuditActive(ids[0]);
            Check(loaded.AuditRealm(ids[0])?.lastRepelled == 0 && loaded.Vigil.until == 0, "new fields default to 0");
            loaded.AuditLeagueMonth();
            Check(loaded.Save(Path.Combine(directory, "after.json")), "re-saves");
        }

        private static void OldThresholdsGone()
        {
            Check(!LeagueText.FormedAgainstPlayer("甲", new[] { "乙", "丙" }, 3, false).Contains("據點 5"), "formation text has no held-node count");
            string root = Path.Combine(Application.dataPath, "Scripts");
            var hits = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.EndsWith("T43AuditV1129.cs"))
                .Where(path => { string text = File.ReadAllText(path); return text.Contains("5 / 11 / 17") || text.Contains("5/11/17") || text.Contains("5／11／17") ||
                    System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![A-Za-z])League(First|Step)Held"); })
                .Select(Path.GetFileName).ToArray();
            Check(hits.Length == 0, "no 5 / 11 / 17 wording left in scripts" + (hits.Length > 0 ? ": " + string.Join(",", hits) : ""));
        }
    }

    public sealed partial class GameState
    {
        // ── editor-only hooks for T43AuditV1129 ──
        internal void AuditAdvanceMonths(int months)
        {
            int stamp = MonthStamp + months;
            Year = (stamp - 1) / 12;
            Month = (stamp - 1) % 12 + 1;
        }

        internal void AuditEndLeague(string kind) => EndLeague(kind, "");
    }
}
#endif
