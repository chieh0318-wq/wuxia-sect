#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class T47AuditV1129
    {
        private const string Hero = GameState.HeroId;
        private const string Reader = "t47_reader";

        public static void Run()
        {
            var data = GameData.Load();
            Locations(data);
            Gate(data);
            Manuals(data);
            Training(data);
            OrdinaryTraining(data);
            Debug.Log("T47 PASS");
        }

        public static void RunRegressions()
        {
            var audits = new Action[]
            {
                Run, T46AuditV1129.Run, T45AuditV1129.Run, T44AuditV1129.Run,
                T43AuditV1129.Run, T42AuditV1129.Run, RealmGearAuditV1129.Run,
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
            Debug.Log("T47 regressions PASS");
        }

        private static void Locations(GameData data)
        {
            var state = new GameState(data);
            state.Disciples.Add(new DiscipleData { id = Reader, name = "門人", lines = Array.Empty<SkillLine>() });
            var map = WorldMapData.Load();
            string town = map.Nodes.Keys.First(id => id != state.StartNode && map.Route(state.StartNode, id)?.Days >= 10);
            state.Story.heldNodes = new[] { town };
            Check(state.PersonNode(Hero) == state.StartNode && state.PeopleAt(state.StartNode).Contains(Reader), "defaults to main seat");
            int days = state.SupportDays(Reader, town);
            var raid = new SectRaid { target = town };
            state.MovePeople(new[] { Reader }, town);
            Check(state.LocationStatus(Reader) == $"移動中：前往{state.WarNode(town)}，{days} 日" &&
                !state.DefenseRoster(raid).Contains(Reader) &&
                !state.DefenseRoster(new SectRaid { target = state.StartNode }).Contains(Reader), "transit and exact road days");
            state.AdvanceDays(days);
            Check(state.DefenseRoster(raid).Contains(Reader) && state.PeopleAt(town).Contains(Reader), "arrival defends");
            Check(AssignmentSystem.Block(state, Reader, "build_plot") == null &&
                AssignmentSystem.Block(state, Reader, "study") == null &&
                AssignmentSystem.Commit(state, new[] { Reader }, "farming"), "remote construction, study and chores");
            state.EndMonth();
            state.SendTreasureDispatch(new TreasureSite { id = "t47", node = state.StartNode }, new[] { Reader });
            var dispatch = state.Story.fieldDispatches.Single();
            Check(dispatch.distance == map.Route(town, state.StartNode).Nodes.Count - 1, "dispatch counts distance from remote town");
            state.RecallDispatch(dispatch);
            Check(state.PersonNode(Reader) == town, "dispatch returns to its town");
            state.EndMonth();
            Check(!state.CommitMapTravel(new[] { Hero, Reader }, 0, state.StartNode, town),
                "a map party cannot mix departure towns");
            Check(state.CommitMapTravel(new[] { Reader }, 0, state.StartNode, town) && state.PersonNode(Reader) == null,
                "map party departs from the selected town and has no location en route");
            state.PartyNode = state.StartNode;
            Check(state.PersonNode(Reader) == state.StartNode, "map arrival becomes the new held town");
            const string local = "t47_stationed";
            state.Disciples.Add(new DiscipleData { id = local, name = "在城門人", lines = Array.Empty<SkillLine>() });
            state.Story.personLocations = Array.Empty<PersonLocation>();
            state.Story.heroStationNode = town;
            state.Story.garrisons = new[]
            {
                new GarrisonPost { member = Reader, node = town, arriveDay = state.CalendarDay + days },
                new GarrisonPost { member = local, node = town, arriveDay = state.CalendarDay }
            };
            string path = Path.Combine(Path.GetTempPath(), $"t47-{Guid.NewGuid():N}.json");
            try
            {
                Check(state.Save(path), "save legacy locations fixture");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.PersonNode(Hero) == town && loaded.PersonNode(local) == town &&
                    loaded.IsMoving(Reader) && loaded.LocationStatus(Reader).EndsWith($"，{days} 日"),
                    "legacy hero, stationed disciple and travelling disciple migrate");
                Check(loaded.Save(path), "write migrated save");
                loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.PersonNode(Hero) == town && loaded.IsMoving(Reader) &&
                    loaded.Story.garrisons.Length == 0, "reloading migrated save is stable");
                loaded.AdvanceDays(days);
                Check(loaded.PersonNode(Reader) == town, "migrated movement arrives");
            }
            finally { File.Delete(path); }
        }

        private static void Gate(GameData data)
        {
            var state = new GameState(data);
            var map = WorldMapData.Load();
            string town = map.Nodes.Keys.First(id => map.Route(state.StartNode, id)?.Days > 30);
            state.Story.heldNodes = new[] { town };
            state.FactionWorld.difficulty = 2;
            state.Protagonist.injury = 3;
            state.Disciples.Clear();
            state.Story.personLocations = Enumerable.Range(0, 100).Select(i => new PersonLocation { member = $"gate{i}", node = town }).ToArray();
            state.Disciples.AddRange(state.Story.personLocations.Select(location =>
                new DiscipleData { id = location.member, lines = Array.Empty<SkillLine>() }));
            state.Disciples.Add(new DiscipleData { id = "outside", lines = Array.Empty<SkillLine>() });
            var below = state.AtTargetForAttackGate(new RaidOpportunity { attack = 71 }, town);
            var at = state.AtTargetForAttackGate(new RaidOpportunity { attack = 72 }, town);
            Check(below.defence == 100 && at.defence == 100 && !GameState.StrengthGatePasses(below) &&
                GameState.StrengthGatePasses(at), "target excludes distant home roster and uses inclusive 0.72");
            Check(state.AtTargetForAttackGate(new RaidOpportunity { attack = 71 }, state.StartNode).defence == 1,
                "same attacking roster against the other town uses its own defence");
        }

        private static void Manuals(GameData data)
        {
            string[] tiers = { "E", "D", "C", "B", "A", "A+", "S", "SS", "SSS" };
            string[] required = { null, "E", "D", "C", "B", "A", "A", "S", "SS" };
            var art = MartialArts.Find("pojun_zhanyue");
            string original = art.tier;
            try
            {
                for (int i = 0; i < tiers.Length; i++)
                {
                    art.tier = tiers[i];
                    Check(GameState.ManualRequiredRank(art.tier) == required[i], $"threshold {art.tier}");
                    var state = new GameState(data);
                    var line = state.MemberLines(Hero).Single(value => value.id == art.category);
                    state.StoreRealmManual(art.id);
                    int threshold = RankSystem.Index(required[i]);
                    if (threshold > 0 && GameState.ManualGated(art.tier)) // v1129 T48: E/D/C/B are ungated (T48 audit)
                    {
                        line.rank = RankSystem.At(threshold - 1);
                        string reason = $"{EffectText.LineName(art.category)}需達 {required[i]}（目前 {line.rank}），秘笈仍存庫房。";
                        Check(state.StoredManualBlock(Hero, art.id) == reason && state.AssignStoredManual(Hero, art.id) == reason &&
                            LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + art.id) == 1, $"refuses {art.tier} below threshold");
                        Check(state.RecordArt(art.id).Contains(art.name) && state.KnowsArt(art.id), "direct learn bypasses warehouse gate");
                        state = new GameState(data);
                        line = state.MemberLines(Hero).Single(value => value.id == art.category);
                        state.StoreRealmManual(art.id);
                    }
                    line.rank = line.cap = RankSystem.At(threshold);
                    Check(state.AssignStoredManual(Hero, art.id).StartsWith($"習得《{art.name}》"), $"accepts {art.tier} at threshold");
                }
            }
            finally { art.tier = original; }
            var production = new GameState(data);
            production.Protagonist.lines = new[] { new SkillLine { id = "sword", rank = "E", cap = "E" } };
            production.StoreRealmManual("taiyi_huandan");
            Check(production.AssignStoredManual(Hero, "taiyi_huandan") == "習得《太乙還丹術》" &&
                production.Protagonist.lines.Length == 1 && production.Protagonist.lines[0].rank == "E", "lineless production claim");
        }

        private static void Training(GameData data)
        {
            foreach (string gender in new[] { "女", "男" })
            {
                var state = new GameState(data);
                var hero = state.Protagonist;
                hero.gender = gender;
                var picks = new[] { SkillMastery.Find("hangu_ziqi"), SkillMastery.Find("xiaoshan13") }.ToList();
                int budget = M2Data.Load<SkillCatalog>("skills").budget - picks.Sum(option => option.cost);
                foreach (var option in SkillMastery.Skills.Values.Where(o => !RankSystem.IsCombat(o.category) && o.cost < 3)
                    .OrderBy(o => o.id))
                {
                    if (option.cost > budget) continue;
                    picks.Add(option);
                    budget -= option.cost;
                }
                hero.skills = picks.Select(option => option.id).ToArray();
                hero.skillLevels = SkillMastery.InitCreationLevels(hero.skills);
                hero.attrs = new[] { 15, 14, 14, 13, 14, 10, 10 };
                foreach (var option in picks) RankSystem.Learn(hero.lines, option, creation: true);
                RankSystem.ClampCreation(hero.lines, out _);
                state.ApplyEffects(NewGameFlow.CreationSkillEffects(picks));
                state.WelcomeAdviser(true);
                foreach (string id in new[] { Hero, state.FriendId })
                {
                    Debug.Log($"T47 START {state.SparName(id)} " +
                        string.Join(" ", state.MemberLines(id).Select(line => $"{line.id}:{line.rank}/{line.cap}")));
                }
                int heroS = 0, friendS = 0;
                int s = RankSystem.Index("S");
                for (int turn = 1; turn <= 15 * 12 * GameState.XunPerMonth && (heroS == 0 || friendS == 0); turn++)
                {
                    float gain = state.DrillGain(Hero);
                    var line = state.CurrentStudyLine(Hero);
                    state.TrainMartial(Hero, fixedGain: gain * state.StudyMultiplier(line?.id ?? ""));
                    state.PracticeMartial(state.FriendId, gain);
                    if (heroS == 0 && state.MemberLines(Hero).Any(l => RankSystem.IsCombat(l.id) && RankSystem.Index(l.rank) >= s)) heroS = turn;
                    if (friendS == 0 && state.MemberLines(state.FriendId).Any(l => RankSystem.IsCombat(l.id) && RankSystem.Index(l.rank) >= s)) friendS = turn;
                }
                string AtS(string id) => string.Join("/", state.MemberLines(id)
                    .Where(l => RankSystem.IsCombat(l.id) && RankSystem.Index(l.rank) >= s).Select(l => l.id));
                Debug.Log($"T47 SS {state.SparName(state.FriendId)} hero={heroS}({AtS(Hero)}) friend={friendS}({AtS(state.FriendId)})");
            }
        }

        private static void OrdinaryTraining(GameData data)
        {
            var state = new GameState(data);
            var member = new DiscipleData { id = Reader, attrs = AttributeSystem.Normalize(null) };
            state.Disciples.Add(member);
            foreach (var entry in RankSystem.Seed(null, "E", "D", "B").Select(line => (line.id, line.rank, line.cap)))
            {
                var line = new SkillLine { id = entry.id, rank = entry.rank, cap = entry.cap };
                member.lines = new[] { line };
                float gain = state.DrillGain(Hero);
                int c = 0, b = 0, a = 0;
                for (int turn = 1; turn <= 15 * 12 * GameState.XunPerMonth && a == 0; turn++)
                {
                    if (RankSystem.IsCombat(line.id)) state.PracticeMartial(Reader, gain);
                    else state.PracticeWork(Reader, line.id);
                    if (c == 0 && RankSystem.Index(line.rank) >= RankSystem.Index("C")) c = turn;
                    if (b == 0 && RankSystem.Index(line.rank) >= RankSystem.Index("B")) b = turn;
                    if (RankSystem.Index(line.rank) >= RankSystem.Index("A")) a = turn;
                }
                Debug.Log($"T47 RECRUIT {line.id} {entry.rank}/{entry.cap} C={c} B={b} A={a}");
            }
        }

        private static void Check(bool result, string label)
        {
            if (!result) throw new InvalidOperationException("[T47] " + label);
            Debug.Log("[T47] OK " + label);
        }
    }
}
#endif
