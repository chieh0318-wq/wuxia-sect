#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T44 audit — 守城支援距離: people at the target defend; others only if world-map road days ÷ their existing
    /// 外派腳程 factor ≤ the days between the warning and the arrival; a surprise (never detected) raid meets only those
    /// already there; 輕功 / 過澗無塵 speed respected; map party at the node counts; dispatched people never; the empty-roster
    /// path still loses the node without a crash; the AI estimate ignores distance as before; old saves load.
    /// Entry: Wuxia.T44AuditV1129.Run (muted batch, m2_unity.ps1 -Mode setup). Report: C:\Dev\wuxia-ops\v1129_t44_check.md.
    /// </summary>
    public static class T44AuditV1129
    {
        private static readonly List<string> report = new();
        private static int failures;

        private static void Check(bool ok, string label)
        {
            report.Add($"- {(ok ? "OK  " : "FAIL")} {label}");
            if (ok) Debug.Log("[T44] ok " + label);
            else { failures++; Debug.LogError("[T44] FAIL " + label); }
        }

        public static void Run()
        {
            report.Clear();
            failures = 0;
            var random = UnityEngine.Random.state;
            string directory = Path.Combine(Path.GetTempPath(), "wuxia-t44-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                UnityEngine.Random.InitState(1144);
                var data = GameData.Load();
                Tuning();
                Stationed(data);
                FarAndNear(data);
                Surprise(data);
                Speed(data);
                PartyAndDispatch(data);
                Undefended(data);
                OldSave(data, directory);
                GarrisonAndReturn(data, directory);
                GarrisonRestrictions(data);
                RatioAndCampaign();
            }
            catch (Exception error)
            {
                failures++;
                report.Add("- FAIL exception: " + error);
                Debug.LogError("[T44] exception " + error);
            }
            finally
            {
                UnityEngine.Random.state = random;
                Directory.Delete(directory, true);
            }
            File.WriteAllText(@"C:\Dev\wuxia-ops\v1129_t44_check.md",
                $"# v1129 T44 編輯器檢查\n\n產生時間 {DateTime.Now:yyyy-MM-dd HH:mm}，失敗 {failures} 項。\n\n" + string.Join("\n", report) + "\n");
            Debug.Log(failures == 0 ? "T44 PASS" : $"T44 FAIL ({failures})");
            if (failures > 0) throw new InvalidOperationException($"[T44] {failures} check(s) failed");
        }

        private static void Tuning() =>
            Check(DefenseReachTuning.BaseMarchSpeed == GameState.MarchSpeed("C") && DefenseReachTuning.MinPaceFactor == 1f,
                "tuning block: base pace = MarchSpeed(\"C\") (1 格／旬), never slower than the road days");

        /// <summary>A fresh game holding one extra node minDays–40 road days from the 總舵, with two plain disciples at home.</summary>
        private static (GameState s, string node, int road) Setup(GameData data, int minDays = 10)
        {
            var s = new GameState(data);
            s.SeedFactionWorld();
            var map = WorldMapData.Load();
            var pick = map.Nodes.Keys.Where(id => id != s.StartNode)
                .Select(id => (id, route: map.Route(s.StartNode, id)))
                .Where(e => e.route != null && e.route.Days >= minDays && e.route.Days <= 40)
                .OrderBy(e => e.route.Days).First();
            s.Story.heldNodes = (s.Story.heldNodes ?? Array.Empty<string>()).Append(pick.id).Distinct().ToArray();
            s.Disciples.RemoveAll(d => d != null && d.id.StartsWith("t44_", StringComparison.Ordinal));
            s.Disciples.Add(new DiscipleData { id = "t44_a", name = "甲", lines = Array.Empty<SkillLine>() });
            s.Disciples.Add(new DiscipleData { id = "t44_b", name = "乙", lines = Array.Empty<SkillLine>() });
            return (s, pick.id, pick.route.Days);
        }

        /// <summary>A detected raid on <paramref name="target"/> warned <paramref name="leftDays"/> days before it arrives.</summary>
        private static SectRaid Raid(GameState s, string target, int leftDays, bool detected = true)
        {
            // Arrival = day 1 of month `due`; pick the 旬 stamp that leaves exactly leftDays (rounded up to whole 旬).
            int due = s.MonthStamp + 6;
            int warnXun = due * GameState.XunPerMonth - Mathf.CeilToInt(leftDays / 10f);
            var raid = new SectRaid { faction = "funiu", target = target, due = due, detected = detected,
                warnXun = detected ? warnXun : 0, fighters = Array.Empty<string>() };
            s.Story.sectRaid = raid;
            return raid;
        }

        private static void Stationed(GameData data)
        {
            var (s, _, _) = Setup(data);
            var raid = Raid(s, s.StartNode, 0, detected: false);
            var reach = s.DefenseReachOf(raid, "t44_a");
            Check(reach.Ok && reach.Here && reach.Reason == "駐守於此", "disciple at the 總舵 defends the 總舵: 「駐守於此」");
            var roster = s.DefenseRoster(raid);
            Check(roster.Contains("t44_a") && roster.Contains("t44_b") && roster.Contains(GameState.HeroId),
                "home raid (even a surprise): everyone at home still fights (unchanged from S2C)");
        }

        private static void FarAndNear(GameData data)
        {
            var (s, node, road) = Setup(data);
            var far = Raid(s, node, road - 10);
            int left = s.RaidDaysLeft(far);
            Check(left >= 0 && left < road && left % 10 == 0, $"days left from the warning stamp ({left} < road {road})");
            if (left < road)
            {
                var reach = s.DefenseReachOf(far, "t44_a");
                Check(!reach.Ok && reach.Days == road && reach.Reason == $"路程 {road} 日，來不及（尚餘 {left} 日）",
                    $"far disciple blocked with real numbers: 「{reach.Reason}」 (road {road} 日)");
                Check(!s.DefenseRoster(far).Contains("t44_a"), "far disciple is not in the 守城 roster");
                Check(s.DefenseReachBlock(far, "t44_a") == reach.Reason, "指派守將 picker shows the same reason");
            }
            var near = Raid(s, node, road + 10);
            int nearLeft = s.RaidDaysLeft(near);
            var ok = s.DefenseReachOf(near, "t44_a");
            Check(ok.Ok && !ok.Here && ok.Reason == $"趕得及：路程 {road} 日（尚餘 {nearLeft} 日）",
                $"near disciple (road {road} ≤ {nearLeft}) allowed: 「{ok.Reason}」");
            Check(s.DefenseRoster(near).Contains("t44_a"), "near disciple joins the 守城 roster");
            var lines = s.DefenseReachLines(near);
            Check(lines.Any(l => l.StartsWith("趕得及", StringComparison.Ordinal) && l.Contains($"甲（{road} 日）")),
                "軍情 desk lists 「趕得及　甲（N 日）」");
            // Exact boundary: days == left is in time.
            near.warnXun = near.due * GameState.XunPerMonth - 3; // 30 days
            int edge = s.RaidDaysLeft(near);
            Check(edge == 30, "warn 3 旬 before arrival = 30 days left");
            Check(s.DefenseReachOf(near, "t44_a").Ok == road <= 30, "boundary: road days ≤ days left is in time");
            // RaidDaysLeft uses the calendar: due 2 months after a 上旬 warning = 60 days.
            var calendar = new SectRaid { faction = "funiu", target = node, due = s.MonthStamp + 2, detected = true };
            s.Story.day = 1;
            s.MarkRaidWarned(calendar);
            Check(calendar.warnXun == s.XunStamp && s.RaidDaysLeft(calendar) == 60, "上旬 warning, due +2 months → 60 days");
        }

        private static void Surprise(GameData data)
        {
            var (s, node, road) = Setup(data);
            var raid = Raid(s, node, 999, detected: false);
            Check(s.RaidDaysLeft(raid) == -1, "undetected raid: no warning (−1)");
            var blocked = s.DefenseReachOf(raid, "t44_a");
            Check(!blocked.Ok && blocked.Reason == $"敵情未明，未及馳援（路程 {road} 日）", $"surprise: 「{blocked.Reason}」");
            Check(s.DefenseRoster(raid).Length == 0 || s.DefenseRoster(raid).All(id => s.PersonNode(id) == node),
                "surprise on a far node: only those already there");
            s.RelocateHero(node);
            Check(s.PersonNode(GameState.HeroId) == node && s.DefenseReachOf(raid, GameState.HeroId).Here,
                "移駐掌門 there → the 掌門 is 「駐守於此」");
            Check(s.DefenseRoster(raid).SequenceEqual(new[] { GameState.HeroId }), "surprise roster = the stationed 掌門 only");
            Check(s.DefenseReachLines(raid)[0].Contains("敵情未明"), "軍情 desk says only the stationed can defend");
            // Scouting stamps the warning once.
            raid.detected = true;
            s.MarkRaidWarned(raid);
            int stamp = raid.warnXun;
            s.MarkRaidWarned(raid);
            Check(stamp == s.XunStamp && raid.warnXun == stamp, "first detection stamps warnXun, later calls keep the earliest");
        }

        private static void Speed(GameData data)
        {
            var (s, node, road) = Setup(data, 21);
            var a = s.Disciples.Find(d => d.id == "t44_a");
            var b = s.Disciples.Find(d => d.id == "t44_b");
            a.lines = new[] { new SkillLine { id = "qinggong", rank = "A", cap = "A" } }; // MarchSpeed A = 3
            b.lines = new[] { new SkillLine { id = "qinggong", rank = "C", cap = "C" } }; // 1
            b.talents = new[] { "travel_light" };                                           // 過澗無塵 +0.5 → 1.5
            Check(s.SupportDays("t44_a", node) == Mathf.Max(1, Mathf.CeilToInt(road / 3f)), $"輕功 A: {road} 日 ÷ 3 → {s.SupportDays("t44_a", node)} 日");
            Check(s.SupportDays("t44_b", node) == Mathf.Max(1, Mathf.CeilToInt(road / 1.5f)), $"輕功 C + 過澗無塵: {road} 日 ÷ 1.5 → {s.SupportDays("t44_b", node)} 日");
            var plain = new DiscipleData { id = "t44_c", name = "丙", lines = new[] { new SkillLine { id = "qinggong", rank = "E", cap = "E" } } };
            s.Disciples.Add(plain);
            Check(s.SupportDays("t44_c", node) == road, "輕功 E (0.5) never slower than the road days");
            int fast = s.SupportDays("t44_a", node);
            var raid = Raid(s, node, fast);
            int left = s.RaidDaysLeft(raid);
            Check(fast <= left && left < road && s.DefenseReachOf(raid, "t44_a").Ok && !s.DefenseReachOf(raid, "t44_c").Ok &&
                s.DefenseRoster(raid).Contains("t44_a") && !s.DefenseRoster(raid).Contains("t44_c"),
                $"same raid: 輕功 A arrives in time ({fast} ≤ {left} 日) while 輕功 E ({road} 日) cannot");
            s.Disciples.Add(new DiscipleData { id = "t44_d", name = "丁", talents = new[] { "double_duty" }, lines = Array.Empty<SkillLine>() });
            Check(s.SupportDays("t44_d", node) == road, "兼程 (double_duty = 2 assignments) is not a travel speed");
        }

        private static void PartyAndDispatch(GameData data)
        {
            var (s, node, _) = Setup(data);
            var raid = Raid(s, node, 0, detected: false);
            s.Story.partyNode = node;
            s.Story.arrivedMapParty = new[] { "t44_b" };
            Check(s.PersonNode("t44_b") == node && s.DefenseReachOf(raid, "t44_b").Here, "map party member standing at the node is 「駐守於此」");
            Check(s.PersonNode("t44_a") == s.StartNode, "people left at home stay at the 總舵");
            var homeRaid = Raid(s, s.StartNode, 5);
            Check(!s.DefenseReachOf(homeRaid, "t44_b").Here, "the away party is not at the 總舵");
            s.Story.partyNode = s.StartNode;
            s.Story.arrivedMapParty = Array.Empty<string>();
            s.Story.fieldDispatches = new[] { new FieldDispatch { site = "t44", party = new[] { "t44_a" }, distance = 2, speed = 1 } };
            var reach = s.DefenseReachOf(homeRaid, "t44_a");
            Check(!reach.Ok && reach.Reason == "外派在途，無法回援" && !s.DefenseRoster(homeRaid).Contains("t44_a"),
                "field-dispatched people never defend (as before), reason 「外派在途，無法回援」");
            s.Story.fieldDispatches = Array.Empty<FieldDispatch>();
        }

        private static void Undefended(GameData data)
        {
            var (s, node, road) = Setup(data);
            var raid = Raid(s, node, 0, detected: false);
            raid.due = s.MonthStamp;
            Check(s.DefenseRoster(raid).Length == 0, "far node, surprise, nobody stationed → empty roster");
            Check(s.DefenseRoster(null).Length > 0, "the AI's strength estimate still counts the whole able sect");
            string result = s.FinishRaid(false, "無人趕得及馳援，");
            Check(s.Story.sectRaid == null && !s.HoldsNode(node) && result.Contains("失守"),
                "empty roster keeps the old path: FinishRaid(false) → node lost, no crash");
        }

        private static void OldSave(GameData data, string directory)
        {
            var s = new GameState(data);
            string path = Path.Combine(directory, "pre_t44.json");
            File.WriteAllText(path, "{\"version\":1,\"year\":1,\"month\":2,\"silver\":200,\"food\":300,\"reputation\":7,\"buildings\":[],\"disciples\":[]," +
                $"\"story\":{{\"day\":1,\"sectRaid\":{{\"faction\":\"funiu\",\"target\":\"{s.StartNode}\",\"due\":16,\"detected\":true,\"fighters\":[]}}}}}}");
            var loaded = GameState.LoadSave(data, path);
            Check(loaded != null, "pre-T44 save with a detected raid loads");
            if (loaded == null) return;
            var raid = loaded.Story.sectRaid;
            Check(raid != null && raid.warnXun == loaded.XunStamp && loaded.RaidDaysLeft(raid) == 60,
                $"missing warnXun defaults to the load date (left {loaded.RaidDaysLeft(raid)} = 60)");
            Check(loaded.DefenseRoster(raid).Contains(GameState.HeroId), "old save: the 掌門 at home still defends the 總舵");
            Check(loaded.Save(Path.Combine(directory, "after.json")), "re-saves");
            string undetected = Path.Combine(directory, "pre_t44_b.json");
            File.WriteAllText(undetected, "{\"version\":1,\"year\":1,\"month\":2,\"silver\":200,\"food\":300,\"reputation\":7,\"buildings\":[],\"disciples\":[]," +
                $"\"story\":{{\"day\":1,\"sectRaid\":{{\"faction\":\"funiu\",\"target\":\"{s.StartNode}\",\"due\":16,\"detected\":false}}}}}}");
            var b = GameState.LoadSave(data, undetected);
            Check(b?.Story.sectRaid != null && b.Story.sectRaid.warnXun == 0, "old undetected raid stays unwarned (0)");
            var (_, node, _) = Setup(data);
            string oldStation = Path.Combine(directory, "pre_t44b.json");
            File.WriteAllText(oldStation, "{\"version\":1,\"year\":1,\"month\":2,\"buildings\":[],\"disciples\":[]," +
                $"\"story\":{{\"day\":1,\"heroStationNode\":\"{node}\",\"heldNodes\":[\"{node}\"]}}}}");
            var station = GameState.LoadSave(data, oldStation);
            Check(station != null && station.Story.garrisons.Length == 0 && station.HeroStationId == node &&
                station.PersonNode(GameState.HeroId) == node, "T44B old save without garrison fields preserves remote HeroStationId");
        }

        private static void GarrisonAndReturn(GameData data, string directory)
        {
            const string id = "t44_a";
            var (s, node, road) = Setup(data, 20);
            var member = s.Disciples.Find(d => d.id == id);
            member.lines = new[] { new SkillLine { id = "qinggong", rank = "A" } };
            int expectedDays = Mathf.CeilToInt(road / GameState.MarchSpeed("A"));
            var raid = Raid(s, node, 0, detected: false);
            s.AssignGarrison(id, node);
            Check(s.GarrisonDaysLeft(s.GarrisonOf(id)) == expectedDays && s.PersonNode(id) == null &&
                !s.DefenseRoster(raid).Contains(id), "T44B real route and march pace, nobody defends while in transit");
            Check(s.GarrisonAt(node).Contains(id) && !s.GarrisonAt(node, includeTransit: false).Contains(id) &&
                s.GarrisonStatus(id).Contains($"前往{s.WarNode(node)}，{expectedDays} 日"), "T44B transit appears in roster and stronghold list");
            string path = Path.Combine(directory, "garrison.json");
            Check(s.Save(path), "T44B saves an in-progress garrison order");
            var restored = GameState.LoadSave(data, path);
            Check(restored != null && restored.GarrisonDaysLeft(restored.GarrisonOf(id)) == expectedDays &&
                restored.GarrisonBlock(id)?.Contains("須先撤回") == true, "T44B reload preserves transit and exclusivity");
            s.AdvanceDays(expectedDays - 1);
            Check(s.PersonNode(id) == null, "T44B still in transit one day before arrival");
            s.AdvanceDays(1);
            Check(s.PersonNode(id) == node && s.DefenseReachOf(raid, id).Here && s.DefenseRoster(raid).Contains(id),
                "T44B on arrival the garrison directly defends without warning");
            member.injury = 3;
            Check(!s.DefenseRoster(raid).Contains(id) && s.GarrisonAt(node).Contains(id), "T44B serious injury prevents fighting, keeps the post");
            s.WithdrawGarrison(id);
            int back = s.GarrisonDaysLeft(s.GarrisonOf(id));
            Check(back > 0 && s.PersonNode(id) == null && !s.GarrisonAt(node).Contains(id) &&
                s.GarrisonBlock(id)?.Contains("返回總舵途中") == true, "T44B withdrawal starts a return march");
            s.AdvanceDays(back);
            Check(s.PersonNode(id) == s.StartNode && s.GarrisonBlock(id) == null, "T44B returning to the head seat frees the disciple");
        }

        private static void GarrisonRestrictions(GameData data)
        {
            const string id = "t44_a";
            var (s, node, _) = Setup(data);
            s.Story.delegateId = id;
            Check(s.GarrisonAssignBlock(id, node) == "正專責門務", "T44B deputy cannot start a garrison");
            s.Story.delegateId = null;
            Check(s.GarrisonAssignBlock(id, GameState.RegionalResources.First().id) == "非本門據點", "T44B resource locations are not garrisons");
            s.AssignGarrison(id, s.StartNode);
            string reason = $"駐守於{s.WarNode(s.StartNode)}，須先撤回";
            Check(s.GarrisonAt(s.StartNode).Contains(id) && new[] { "map_party", "study", "explore", "farming", "build_plot", "combat" }
                .All(action => AssignmentSystem.Block(s, id, action) == reason), "T44B home garrison blocks all job pickers with the retreat reason");
            var party = new[] { id };
            var site = new TreasureSite { id = "t44b_test", node = node };
            Check(s.SendTreasureDispatch(site, party) == "所選隊伍無法出勤。" && !s.IsDispatched(id) &&
                !s.CommitMapTravel(party, 0, node) && !AssignmentSystem.Commit(s, party, "explore") &&
                !AssignmentSystem.Commit(s, party, "farming"), "T44B dispatch, march, outings and chores reject the garrison at execution");
            s.WithdrawGarrison(id);
            Check(AssignmentSystem.Block(s, id) == null, "T44B withdrawal at the head seat takes zero days");
            s.AssignGarrison(id, node);
            s.AdvanceDays(1);
            s.WithdrawGarrison(id);
            Check(s.GarrisonDaysLeft(s.GarrisonOf(id)) == 1, "T44B an outbound disciple can turn around");
            string hero = GameState.HeroId;
            s.AssignGarrison(hero, node);
            Check(s.HeroStationId == node && s.PersonNode(hero) == node && AssignmentSystem.Commit(s, new[] { hero }, "farming"),
                "T44B hero still uses 移駐 and can take a 旬 job");
            s.EndMonth();
            Check(AssignmentSystem.Block(s, hero) == null && s.HeroStationId == node, "T44B normal 旬 refresh works while the hero is remote");
            s.WithdrawGarrison(hero);
            Check(s.HeroStationId == s.StartNode, "T44B hero relocates home");
        }

        private static void RatioAndCampaign()
        {
            Check(!GameState.StrengthGatePasses(new RaidOpportunity { attack = 84, defence = 100, powerRatio = 84f / 100f }) &&
                GameState.StrengthGatePasses(new RaidOpportunity { attack = 85, defence = 100, powerRatio = 85f / 100f }),
                "T44B exact gate boundary 84/100 refuses, 85/100 passes");
            SectCampaign Fixture() => new(
                new[] { new WarUnit { Name = "攻", BaseHealth = 220, Defense = 100, Speed = 1 } },
                new[] { new WarUnit { Name = "守", BaseHealth = 220, Defense = 100, Speed = 2 } }, 0);
            var game = Fixture();
            game.Deploy();
            for (int round = 0; round < 60; round++) game.Advance(false);
            Check(!game.Finished, "T44B battle fixture is unfinished at the previous 60-round cap");
            while (!game.Finished) game.Advance(false);
            var sim = Fixture();
            Check(BalanceSimCore.Fight(sim) && sim.Finished && sim.Round == game.Round && sim.Won == game.Won,
                $"T44B sim matches game resolution including the defender win at round {game.Round}");
        }
    }

    public sealed partial class GameState
    {
        // ── editor-only hooks for BalanceSimV1126c's T44 守城探針 (read-only) ──
        internal int SimPersonGrade(string id) => PersonGrade(id);
        internal int SimSafeGrade(DiscipleData person) => person == null ? 0 : SafeGrade(person);

    }
}
#endif
