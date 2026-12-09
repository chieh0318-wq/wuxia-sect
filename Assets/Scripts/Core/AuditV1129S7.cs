#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Wuxia
{
    public static class AuditV1129S7
    {
        public static void Run()
        {
            var data = GameData.Load();
            var state = new GameState(data);
            string hero = GameState.HeroId;
            var one = new[] { hero };
            Check(AssignmentSystem.Ladder.Append(AssignmentSystem.Head).All(r => r.Monthly == 1), "all ranks carry one personal action");
            Check(AssignmentSystem.Remaining(state, hero) == 1 &&
                AssignmentSystem.Remaining(state, hero, "build_plot") == 1, "ordinary member starts with one charge in both pools");
            Check(AssignmentSystem.Commit(state, one, "build_plot") && AssignmentSystem.Remaining(state, hero) == 1 &&
                AssignmentSystem.Block(state, hero, "build_plot") == "本旬建設已用完", "construction uses only its own pool");
            int ap = state.ActionPoints;
            Check(AssignmentSystem.Commit(state, one, "gather_materials", 1) && state.TrySpendAp(1, "s7-audit") &&
                state.ActionPoints == ap - 1 && AssignmentSystem.Block(state, hero) == "本旬行動已用完", "paid work uses action pool and global AP");

            var novice = new DiscipleData { id = "s7_audit_novice", name = "試招記名弟子", talents = new[] { "double_duty" } };
            int beds = state.Beds;
            for (int i = 0; i <= beds; i++)
                state.Disciples.Add(new DiscipleData { id = "s7_audit_" + i, name = "試招門人" });
            state.Disciples.Add(novice);
            AssignmentSystem.StartAsNovice(state, novice.id);
            Check(state.Disciples.Count > beds && AssignmentSystem.Grade(state, novice.id) == 0, "new novices beyond beds");
            Check(AssignmentSystem.Remaining(state, novice.id) == 2 &&
                AssignmentSystem.Remaining(state, novice.id, "build") == 2 &&
                AssignmentSystem.Remaining(state, hero) == 0, "兼程 belongs to its owning disciple");
            var worker = new[] { novice.id };
            Check(AssignmentSystem.Commit(state, worker, "farming", 1) &&
                AssignmentSystem.Remaining(state, novice.id, "build") == 2 &&
                AssignmentSystem.Commit(state, worker, "farming", 1) &&
                !AssignmentSystem.Commit(state, worker, "farming", 1) &&
                AssignmentSystem.Commit(state, worker, "build") &&
                AssignmentSystem.Commit(state, worker, "build") &&
                !AssignmentSystem.Commit(state, worker, "build"), "two actions plus two construction uses, third use rejected");
            state.Protagonist.talents = new[] { "double_duty" };
            Check(AssignmentSystem.Limit(state, hero) == 2, "兼程 applies to the hero");

            int fill = Math.Max(0, beds - AssignmentSystem.RankedCount(state));
            for (int i = 0; i < fill; i++)
            {
                string id = "s7_audit_" + i;
                AssignmentSystem.StartAsNovice(state, id);
                state.Story.assignments.Single(r => r.id == id).rank = 2;
            }
            AssignmentSystem.Credit(state, novice.id, 12);
            Check(AssignmentSystem.PromotionBlock(state, novice.id) == "外門以上床位已滿",
                "first ranked promotion requires an outer-or-higher bed");
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(1136);
                var recruitMethod = M2Data.Load<RecruitCatalog>("recruit").methods.First();
                var initialRanks = Enumerable.Range(0, 64)
                    .Select(_ => RankSystem.Index(GameBootstrap.RollTier(recruitMethod.rankWeights, "C"))).ToArray();
                Check(initialRanks.Average() < RankSystem.Index("A"), "ordinary recruits keep the original low-rank pool");
            }
            finally { UnityEngine.Random.state = random; }

            int outer = AssignmentSystem.SeatLimit(state, 1);
            for (int i = 0; i < outer; i++)
            {
                string id = "s7_seat_" + i;
                var member = new DiscipleData { id = id, name = id };
                state.Disciples.Add(member);
                AssignmentSystem.StartAsNovice(state, id);
                state.Story.assignments.Single(r => r.id == id).rank = 1;
            }
            Check(AssignmentSystem.PromotionBlock(state, novice.id) == "外門名額已滿", "outer rank enforces real vacancies");
            AssignmentSystem.Promote(state, novice.id);
            Check(AssignmentSystem.Grade(state, novice.id) == 0, "promotion cannot exceed its quota");

            foreach (string id in new[] { "huayue", "shaolin" })
            {
                var req = state.AssaultBattleRequest(GameState.FindFaction(id));
                var roster = BattleSetup.EnemyRoster(state, req, new BattleCatalog());
                int aroundA = roster.Count(u => u.rank is "A" or "A+" or "S");
                Check(roster.Count == req.enemyCount && aroundA > roster.Count / 2,
                    $"{id} {aroundA}/{roster.Count} at A/A+/S");
                var generated = state.SandboxEncounterRoster(req).Where(GameState.IsRosterGuard).ToArray();
                Check(new[] { "長老", "護法", "親傳", "內門" }.All(role => generated.Any(p => GameState.GuardRole(p) == role)),
                    $"{id} fields all four roster roles beside authored notables");
                Check(generated.All(p => RankSystem.Index(GameState.FighterCap(p)) <= RankSystem.Index("S")),
                    $"{id} generated guards have bounded personal caps");
            }
            Check(Roster("heisong").Any(p => p.name.Contains("門人") && state.FighterRank(p) == "A") &&
                !Roster("taishan_xiangma").Any(p => RankSystem.Index(state.FighterRank(p)) >= RankSystem.Index("A")),
                "黑松寨有特出高手，泰山響馬維持較低平均");

            string save = Path.Combine(Path.GetTempPath(), "wuxia-s7-" + Guid.NewGuid() + ".json");
            try
            {
                File.WriteAllText(save, "{\"version\":1,\"year\":1,\"month\":1,\"buildings\":[],\"disciples\":[{\"id\":\"legacy_novice\",\"name\":\"舊檔門人\",\"title\":\"雜役\"}],\"story\":{\"sectRaid\":{\"faction\":\"funiu\",\"troops\":99999}}}");
                var loaded = GameState.LoadSave(data, save);
                Check(loaded?.Story.sectRaid != null, "legacy save with old raid field loads");
                var legacyNovice = loaded.Disciples.Single(d => d.id == "legacy_novice");
                Check(legacyNovice.title == GameState.AutoTitle(legacyNovice) && legacyNovice.title != "雜役" &&
                    AssignmentSystem.Grade(loaded, "legacy_novice") == 0, "S7B legacy novice title renamed on load");
                var raid = loaded.Story.sectRaid;
                var people = loaded.RaidRoster(raid).Select(p => p.id).ToArray();
                raid.troops = 1;
                Check(people.Length > 0 && people.SequenceEqual(loaded.RaidRoster(raid).Select(p => p.id)), "legacy raid number cannot change opponents");
            }
            finally { if (File.Exists(save)) File.Delete(save); }

            string assets = Application.dataPath;
            var active = Directory.EnumerateFiles(Path.Combine(assets, "Scripts"), "*.cs", SearchOption.AllDirectories)
                .Where(path => !Path.GetFileName(path).Contains("AuditV1129S7"));
            var legacyUse = new Regex(@"\b(?:realm|raid|war|unit)\s*\.\s*[Tt]roops\b");
            Check(!active.Any(path => legacyUse.IsMatch(File.ReadAllText(path))), "no gameplay reads of obsolete troop fields");
            AuditElevation(data);
            Debug.Log("[S7] PASS personal quotas, roster composition, legacy save, and registered-disciple elevation.");

            DiscipleData[] Roster(string id) => state.FactionCombatRoster(GameState.FindFaction(id));
        }

        private static void AuditElevation(GameData data)
        {
            var method = M2Data.Load<RecruitCatalog>("recruit").methods;
            Check(method.Length == 5 && method.Last().id == GameBootstrap.ElevationMethodId &&
                method.Last().name == "拔擢記名", "S7B recruitment exposes elevation as its fifth method");
            var state = new GameState(data);
            var ordinary = new DiscipleData { id = "s7b_ordinary", name = "普通記名", rank = "D", cap = "C" };
            state.Disciples.Add(ordinary);
            Check(AssignmentSystem.ElevationCandidates(state).Length == 0, "S7B no forced candidate");
            var standout = new DiscipleData { id = "s7b_standout", name = "優秀記名", rank = "B", cap = "A", title = "記名弟子" };
            state.Disciples.Add(standout);
            Check(AssignmentSystem.ElevationCandidates(state).Select(d => d.Member.id).SequenceEqual(new[] { standout.id }),
                "S7B only the standout registered disciple qualifies");
            Check(SectUI.AssignmentMembers(state, false).Contains(standout.id) &&
                !SectUI.AssignmentMembers(state, true).Contains(standout.id), "S7B available for work but hidden from town travel");
            Check(AssignmentSystem.PromotionBlock(state, standout.id) == "貢獻不足", "S7B regular contribution requirement retained");
            Check(AssignmentSystem.TryElevate(state, ordinary.id) == "此人目前不符合拔擢條件", "S7B ordinary disciple rejected");
            Check(AssignmentSystem.TryElevate(state, standout.id) == null && AssignmentSystem.Grade(state, standout.id) == 1 &&
                standout.title == "外門弟子" && SectUI.AssignmentMembers(state, true).Contains(standout.id) &&
                AssignmentSystem.Contribution(state, standout.id) == 0, "S7B elevates only to outer rank and opens town travel");
            Check(AssignmentSystem.TryElevate(state, standout.id) != null && AssignmentSystem.Grade(state, standout.id) == 1,
                "S7B repeated elevation cannot jump ranks");

            ordinary.rank = "B";
            ordinary.cap = "A";
            int neededBeds = state.Beds - AssignmentSystem.RankedCount(state);
            for (int i = 0; i < neededBeds; i++) AddRanked(i, 2);
            Check(AssignmentSystem.TryElevate(state, ordinary.id) == "外門以上床位已滿", "S7B elevation enforces beds");
            int neededSeats = AssignmentSystem.SeatLimit(state, 1) - state.Disciples.Count(d => AssignmentSystem.Grade(state, d.id) == 1);
            for (int i = 0; i < neededSeats; i++) AddRanked(neededBeds + i, 1);
            Check(AssignmentSystem.TryElevate(state, ordinary.id) == "外門名額已滿" && AssignmentSystem.Grade(state, ordinary.id) == 0,
                "S7B elevation enforces outer seats without changing applicant rank");

            void AddRanked(int index, int rank)
            {
                var member = new DiscipleData { id = "s7b_ranked_" + index };
                state.Disciples.Add(member);
                AssignmentSystem.StartAsNovice(state, member.id);
                state.Story.assignments.Single(r => r.id == member.id).rank = rank;
            }
        }

        public static void Regressions()
        {
            var failed = new List<string>();
            RunCheck("S7", Run);
            RunCheck("S2C", LeagueAuditV1129S2C.Run);
            RunCheck("S2REP", FameAuditV1129.Run);
            RunCheck("S2ECON", () =>
            {
                int count = EconCheckV1129S2Core.RunAll();
                if (count != 0) throw new InvalidOperationException($"S2ECON reported {count} failures.");
            });
            RunCheck("S3", GateAuditV1129S3.Run);
            RunCheck("S5", SandboxAuditV1129S5.Run);
            if (failed.Count != 0) throw new InvalidOperationException("Failed audits: " + string.Join(", ", failed));

            void RunCheck(string name, Action check)
            {
                try { check(); Debug.Log("[S7 Regression] PASS " + name); }
                catch (Exception exception)
                {
                    failed.Add(name);
                    Debug.LogError("[S7 Regression] FAIL " + name + " " + exception);
                }
            }
        }

        private static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("[S7] " + label);
            Debug.Log("[S7] OK " + label);
        }
    }
}
#endif
