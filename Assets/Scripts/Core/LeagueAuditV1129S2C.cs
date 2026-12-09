#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 S2C editor check (batch: -executeMethod Wuxia.LeagueAuditV1129S2C.Run). Covers: 12-month expiry without 驚潰,
    /// attrition (more than 1/3 ends it, exactly 1/3 does not), three repulses still 驚潰, AI-target league + joining,
    /// per-sect helper counts and 掌門／長老 limits, neighbours only, refusals happen, four on the field, gate works help,
    /// guests-first ordering, old saves load. Writes C:\Dev\wuxia-ops\v1129_s2c_check.md; throws when anything fails.
    /// </summary>
    public static class LeagueAuditV1129S2C
    {
        private static readonly List<string> report = new();
        private static int failures;

        private static void Check(bool ok, string label)
        {
            report.Add($"- {(ok ? "OK  " : "FAIL")} {label}");
            if (ok) Debug.Log("[S2C] ok " + label);
            else { failures++; Debug.LogError("[S2C] FAIL " + label); }
        }

        public static void Run()
        {
            report.Clear();
            failures = 0;
            var random = UnityEngine.Random.state;
            string directory = Path.Combine(Path.GetTempPath(), "wuxia-s2c-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var data = GameData.Load();
                Expiry(data);
                Attrition(data);
                Repulse(data);
                Persuasion(data);
                AiTarget(data);
                Helpers(data);
                Neighbours(data);
                Refusal(data);
                Field(data);
                GateWorks(data);
                OldSave(data, directory);
            }
            catch (Exception error)
            {
                failures++;
                report.Add("- FAIL exception: " + error);
                Debug.LogError("[S2C] exception " + error);
            }
            finally
            {
                UnityEngine.Random.state = random;
                Directory.Delete(directory, true);
            }
            File.WriteAllText(@"C:\Dev\wuxia-ops\v1129_s2c_check.md",
                $"# v1129 S2C 編輯器檢查\n\n產生時間 {DateTime.Now:yyyy-MM-dd HH:mm}，失敗 {failures} 項。\n\n" + string.Join("\n", report) + "\n");
            Debug.Log($"[S2C] done, failures={failures}");
            if (failures > 0) throw new InvalidOperationException($"[S2C] {failures} check(s) failed");
        }

        /// <summary>Two to four league-eligible realms nearest the player's gate.</summary>
        private static string[] Near(GameState s, int count) => s.AuditNear(count);

        private static void Expiry(GameData data)
        {
            var s = new GameState(data);
            var ids = Near(s, 3);
            s.AuditForm(ids, GameState.HeroId);
            var fighters = ids.SelectMany(id => s.FactionCombatRoster(GameState.FindFaction(id))).Select(p => p.id).ToArray();
            int fame = s.Reputation;
            Check(s.League.until == s.MonthStamp + 12, "league lasts at most 12 months (until = formed + 12)");
            s.League.until = s.MonthStamp; // the year is up
            var news = s.AuditLeagueMonth();
            Check(!s.League.Active && s.League.lastEnd == "time" && s.League.timedOut == 1, "12 months → league disbands");
            Check(s.League.shakenUntil <= s.MonthStamp && !ids.Any(s.LeagueShaken), "time-up is NOT 驚潰");
            Check(ids.SelectMany(id => s.FactionCombatRoster(GameState.FindFaction(id))).Select(p => p.id).SequenceEqual(fighters) && s.Reputation == fame, "time-up: rosters and fame unchanged");
            Check(news.Any(n => n.Contains("一年期滿") && n.Contains("散去")), "time-up story line reaches the monthly report");
            s.GainReputation(500, ReputationKind.Neutral);
            var t = new GameState(data);
            var ids2 = Near(t, 2);
            t.AuditForm(ids2, GameState.HeroId);
            t.GainReputation(900, ReputationKind.Good);
            t.AuditLeagueMonth();
            Check(t.League.Active, "fame does not cancel a league");
        }

        private static void Attrition(GameData data)
        {
            Check(!GameState.LeagueDwindled(3, 2) && GameState.LeagueDwindled(4, 2) && !GameState.LeagueDwindled(4, 3) &&
                GameState.LeagueDwindled(3, 1), "rule: 4→2 and 3→1 end it; 3→2 (exactly 1/3) and 4→3 do not");
            var s = new GameState(data);
            var four = Near(s, 4);
            if (four.Length < 4) { Check(false, "four eligible realms near the gate"); return; }
            s.AuditForm(four, GameState.HeroId);
            s.LeagueDrop(four[0], "fallen");
            Check(s.League.Active && s.League.members.Length == 3, "4 founders, one beaten → still standing");
            s.LeagueDrop(four[1], "fallen");
            Check(!s.League.Active && s.League.lastEnd == "dwindle" && !four.Any(s.LeagueShaken), "4 founders, two gone → disbands, no 驚潰");
            string notice = s.PopLeagueNotice();
            Check(notice != null && notice.Contains("今餘 3 家") && notice.Contains("今餘 2 家") && notice.Contains("瓦解"),
                "member lost / disband lines are produced (被打爆)");

            var t = new GameState(data);
            var three = Near(t, 3);
            t.AuditForm(three, GameState.HeroId);
            t.LeagueDrop(three[0], "persuaded");
            Check(t.League.Active && t.League.members.Length == 2, "3 founders, one leaves (exactly 1/3) → still standing");
            t.LeagueDrop(three[1], "persuaded");
            Check(!t.League.Active && t.League.lastEnd == "dwindle", "3 founders, two leave → disbands");
            Check(t.PopLeagueNotice()?.Contains("受本門說動") == true, "persuasion disband line");
        }

        private static void Repulse(GameData data)
        {
            var s = new GameState(data);
            var ids = Near(s, 3);
            s.AuditForm(ids, GameState.HeroId);
            int fame = s.Reputation;
            for (int i = 0; i < 3; i++) s.LeagueRepelled(ids[0]);
            Check(!s.League.Active && s.League.lastEnd == "repel" && ids.All(s.LeagueShaken) && s.Reputation > fame,
                "three repulses → break with 驚潰 and fame (unchanged rule)");
            Check(s.PopLeagueNotice()?.Contains("三度攻山不下") == true, "repulse break line");
        }

        private static void Persuasion(GameData data)
        {
            var s = new GameState(data);
            var ids = Near(s, 4);
            if (ids.Length < 4) return;
            s.AuditForm(ids, GameState.HeroId);
            s.AuditTie(ids[0], Diplomacy.Pact);
            var news = s.AuditLeagueMonth();
            Check(!s.League.members.Contains(ids[0]) && s.League.Active && news.Any(n => n.Contains("退出盟約")),
                "diplomacy (共同防禦) pulls a member out at the monthly check");
        }

        private static void AiTarget(GameData data)
        {
            var s = new GameState(data);
            string target = s.AuditMakeConqueror();
            if (target == null) { Check(false, "an AI realm can be made a conqueror for the test"); return; }
            var news = new List<string>();
            bool formed = s.AuditFormAgainstRealm(news);
            Check(formed && s.LeagueBesieged(target) && !s.LeagueTargetsPlayer && s.League.founders >= 2,
                "league forms against an AI realm expanding by force");
            Check(news.Any(n => n.Contains("恃強吞併")) && news.Any(n => n.Contains("邀本門")), "formation + invitation lines");
            Check(s.FactionWorld.envoy?.kind == "league" && s.LeagueJoinBlock() == null, "an envoy invites the player");
            string joined = s.AnswerFactionEnvoy("accept");
            Check(s.League.playerJoined && joined.Contains("本門必至"), "player joins the league");
            var foe = GameState.FindFaction(target);
            var helpers = s.LeagueAssaultHelpers(foe);
            Check(helpers.Length > 0 && helpers.Length <= 3 * s.League.members.Length && helpers.All(h => h.role != "leader") &&
                helpers.GroupBy(h => h.faction).All(g => g.Count() <= 3), "joined: each member lends ≤ 3, no 掌門");
            Check(s.AssaultAidMode(foe) == AidMode.League, "attacking a besieged realm uses the league rule");
            Check(s.SiegeBlock(GameState.FindFaction(s.League.members[0]))?.Contains("同室操戈") == true, "cannot attack a fellow member");
            // one wave counts once however many members failed
            s.League.waves = 5;
            s.LeagueRepelled(s.League.members[0]);
            s.LeagueRepelled(s.League.members[1]);
            Check(s.League.repelled == 1, "AI target: a wave is repelled once, not once per member");
            s.AuditFormAgainstRealmReset();
            var d = new GameState(data);
            string t2 = d.AuditMakeConqueror();
            d.AuditFormAgainstRealm(new List<string>());
            string declined = d.AnswerFactionEnvoy("reject");
            Check(!d.League.playerJoined && declined.Contains("謝絕"), "declining the invitation has its own line");
        }

        private static void Helpers(GameData data)
        {
            var shaolin = GameState.FindFaction("shaolin");
            var huayue = GameState.FindFaction("huayue");
            var league = GameState.ComposeHelpers(shaolin, AidMode.League, true, true);
            Check(league.Length == 3 && league.All(h => h.role != "leader") && league.All(h => h.name != "道堅") &&
                league.Any(h => h.name == "慧通"), "league: 3, no 掌門, strongest 名宿 (道堅) stays home");
            var hua = GameState.ComposeHelpers(huayue, AidMode.League, false);
            Check(hua.All(h => h.name != "鄔通") && hua.Any(h => h.name == "封慎"), "league: 華嶽 keeps 鄔通 (A+) home");
            foreach (var mode in new[] { AidMode.Defend, AidMode.Attack })
                foreach (bool warm in new[] { true, false })
                    foreach (bool sworn in new[] { true, false })
                        foreach (var f in GameState.AuditFactions())
                        {
                            var h = GameState.ComposeHelpers(f, mode, warm, sworn);
                            if (h.Length > 3 || h.Count(x => x.Named) > 1 || mode == AidMode.Attack && h.Any(x => x.role == "leader") ||
                                !warm && h.Any(x => x.Named))
                            { Check(false, $"normal aid limits {f.id} {mode} warm={warm}"); return; }
                        }
            Check(true, "normal aid: ≤ 3 per sect, 掌門＋長老 ≤ 1, no 掌門 when attacking, cool sects send only 門人 (all factions)");
            Check(GameState.ComposeHelpers(shaolin, AidMode.Defend, true, true).Any(h => h.role == "leader"),
                "a sworn sect's 掌門 may come in person to defend");
            Check(AidText.AcceptLeader("少林寺", "了空", "伏牛劍派") != AidText.AcceptDisciples("少林寺", 3), "leader vs disciples tone differs");
        }

        private static void Neighbours(GameData data)
        {
            var s = new GameState(data);
            s.AuditKnowAll();
            string node = s.StartNode;
            var list = s.AidCandidates(node, "funiu");
            Check(list.Length > 0 && list.All(f => s.AuditDays(f, node) <= GameState.AidNeighborDays), "only neighbours (≤ 45 days) can be asked");
            var far = GameState.AuditFactions().Where(f => !f.Court && s.AuditDays(f, node) > GameState.AidNeighborDays && s.AuditDays(f, node) < 9999 && s.AuditActive(f.id))
                .OrderByDescending(f => s.AuditDays(f, node)).FirstOrDefault();
            if (far != null)
            {
                s.AuditTie(far.id, Diplomacy.Alliance);
                Check(!s.AidCandidates(node, "funiu").Contains(far) && s.AidTooFar(node, "funiu")?.Contains("請不動") == true,
                    $"a sworn but distant sect ({far.Label}) cannot be asked; 太遠 line shown");
            }
        }

        private static void Refusal(GameData data)
        {
            var s = new GameState(data);
            s.AuditKnowAll();
            var raid = new SectRaid { faction = "funiu", target = s.StartNode, detected = true, due = s.MonthStamp + 1, troops = 400 };
            s.Story.sectRaid = raid;
            int refusals = 0, accepts = 0;
            var texts = new HashSet<string>();
            for (int seed = 0; seed < 40; seed++)
            {
                raid.asked = null;
                raid.helpers = null;
                s.AuditResetAssignments();
                UnityEngine.Random.InitState(seed);
                string text = s.RunRaidOrder(RaidOrder.Reinforce, new[] { GameState.HeroId });
                s.AuditResetAssignments();
                if (raid.helpers is { Length: > 0 }) accepts++; else refusals++;
                texts.Add(text.Split('\n').Last().Substring(0, Math.Min(8, text.Split('\n').Last().Length)));
            }
            Check(refusals > 0 && accepts > 0, $"invitations are sometimes refused ({refusals}/40) and sometimes accepted ({accepts}/40)");
            var rival = GameState.FindFaction("funiu");
            Check(s.AuditAcceptance(rival) <= .25f && s.AidRivalry(rival) != null, "a sect at war with us rarely comes (相爭)");
            Check(AidText.RefuseRival("甲", "乙", "丙") != AidText.RefuseCold("甲") && AidText.RefuseCold("甲") != AidText.RefuseBusy("甲"),
                "refusal reasons differ (相爭／關係差／關係好但沒空／太遠)");
            raid.asked = new[] { "a", "b" };
            Check(s.RaidBlock(RaidOrder.Reinforce)?.Contains("兩家") == true, "at most two sects per 軍情");
        }

        private static void Field(GameData data)
        {
            var s = new GameState(data);
            var helpers = Enumerable.Range(0, 6).Select(i => new WarHelper { faction = "shaolin", name = "援" + i, rank = "B", role = "disciple" }).ToArray();
            var raid = new SectRaid { faction = "funiu", target = s.StartNode, detected = true, troops = 600, helpers = helpers,
                foeHelpers = helpers.Take(3).Select(h => new WarHelper { faction = "huayue", name = "敵" + h.name, rank = "B", role = "disciple" }).ToArray() };
            var foe = GameState.FindFaction("funiu");
            var roster = s.DefenseRoster(raid);
            var campaign = new SectCampaign(s, roster, foe, raid);
            campaign.Deploy();
            Check(campaign.Field(true).Length <= 4 && campaign.Allies.Length == roster.Length + 6, "門派戰役: everyone + 6 guests listed, only 4 of ours on the field");
            Check(campaign.Allies[0].Id == roster[0] && campaign.Enemies.Count(u => u.Guest) == 3, "commander first; league fighters stand with the attackers");
            for (int i = 0; i < 40 && !campaign.Finished; i++) campaign.Advance(false);
            Check(true, "門派戰役 with guests runs without exceptions");

            var catalog = new BattleCatalog();
            var req = new BattleRequest
            {
                encounter = BattleEncounter.Boss, ground = BattleGround.MountainGate, expeditionParty = new[] { GameState.HeroId },
                enemyCount = 4, enemyLeadName = "測試", difficulty = 1f,
                allyGuests = helpers, defenderNotables = GameState.DefenderNotables(GameState.FindFaction("huayue")),
                foeGuests = helpers.Take(3).ToArray()
            };
            var (party, enemies) = BattleSetup.Create(s, req, catalog);
            Check(enemies.Any(e => e.name == "鄔通") && enemies.Any(e => e.name == "封慎"), "守方全員上場: the defender's 名宿 are in its roster");
            int partyTotal = party.Count, enemyTotal = enemies.Count;
            var model = new BattleModel(party, enemies, catalog, 7, () => false, () => ("", 0, 0));
            Check(model.PartyReserveCount == partyTotal - 4 && model.EnemyReserveCount == enemyTotal - 4, "攻山: still four per side, the rest in reserve");
            Check(party.Take(4).All(p => p.guest) == (partyTotal >= 2 * enemyTotal), "guests go first only when attackers ≥ 2× defenders");
            var few = new BattleRequest { encounter = BattleEncounter.Boss, expeditionParty = new[] { GameState.HeroId }, enemyCount = 4,
                difficulty = 1f, allyGuests = helpers.Take(2).ToArray() };
            var (p2, _) = BattleSetup.Create(s, few, catalog);
            Check(!p2[0].guest && p2.Count(u => u.guest) == 2, "not outnumbering: our own fighter leads, guests behind");
            var many = new BattleRequest { encounter = BattleEncounter.Boss, expeditionParty = new[] { GameState.HeroId }, enemyCount = 1,
                difficulty = 1f, allyGuests = helpers };
            var (p3, e3) = BattleSetup.Create(s, many, catalog);
            Check(p3[0].guest && p3.Count >= 2 * e3.Count, "outnumbering 2:1 → borrowed fighters go in first (守方先消耗雜牌)");
        }

        private static void GateWorks(GameData data)
        {
            var s = new GameState(data);
            var raid = new SectRaid { faction = "funiu", target = s.StartNode, detected = false, troops = 600 };
            int before = s.GateWorks(raid);
            Check(s.AuditBuild("wall", 2) && s.AuditBuild("watchtower", 1), "test gate works placed");
            int after = s.GateWorks(raid);
            var campaign = new SectCampaign(s, s.DefenseRoster(raid), GameState.FindFaction("funiu"), raid);
            Check(after == 16 && after > before && campaign.Works == after && campaign.Surprise,
                "城牆 +6 / 哨塔 +5, capped at 16, also count on a surprise attack");
        }

        private static void OldSave(GameData data, string directory)
        {
            var s = new GameState(data);
            var ids = Near(s, 3);
            string path = Path.Combine(directory, "pre_s2c.json");
            string league = $"{{\"leader\":\"{ids[0]}\",\"members\":[\"{string.Join("\",\"", ids)}\"],\"formed\":{s.MonthStamp},\"until\":{s.MonthStamp + 24},\"nextWave\":{s.MonthStamp + 1},\"formedCount\":1}}";
            File.WriteAllText(path, "{\"version\":1,\"year\":1,\"month\":2,\"silver\":200,\"food\":300,\"reputation\":7,\"buildings\":[],\"disciples\":[]," +
                "\"story\":{\"sectRaid\":{\"faction\":\"funiu\",\"target\":\"xiaoshan\",\"aidFaction\":\"shaolin\",\"aidName\":\"道堅\",\"aidRank\":\"A+\"}," +
                "\"factionCampaign\":{\"difficulty\":1,\"league\":" + league + "}}}");
            var loaded = GameState.LoadSave(data, path);
            Check(loaded != null, "pre-S2C save loads");
            if (loaded == null) return;
            loaded.NormalizeLeague();
            var l = loaded.League;
            Check(l.Active && l.founders == ids.Length && l.until == l.formed + 12 && loaded.LeagueTargetsPlayer,
                "old league: founders = members, 24-month deadline capped at 12, still aimed at the player");
            Check(loaded.RaidAidUnits(loaded.Story.sectRaid).Length == 1 && loaded.RaidAidUnit(loaded.Story.sectRaid).Name == "道堅",
                "old single S2REP helper still fights");
            Check(loaded.Save(Path.Combine(directory, "after.json")), "re-saves");
        }
    }

    public sealed partial class GameState
    {
        // ── editor-only hooks for LeagueAuditV1129S2C ──
        internal string[] AuditNear(int count)
        {
            SeedFactionWorld();
            var map = FactionMap;
            return FactionWorld.realms.Where(r => Active(r) && LeagueEligible(FindFaction(r.id)))
                .OrderBy(r => map.Route(FindFaction(r.id).seat, StartNode)?.Days ?? 999).Take(count).Select(r => r.id).ToArray();
        }

        internal void AuditForm(string[] ids, string target)
        {
            SeedFactionWorld();
            Form(ids.Select(Realm).ToArray(), target);
            if (target == HeroId) League.formedCount++;
        }

        internal FactionRealm AuditRealm(string id) => Realm(id);
        internal bool AuditActive(string id) { SeedFactionWorld(); return Active(Realm(id)); }

        internal List<string> AuditLeagueMonth()
        {
            var news = new List<string>();
            SiegeLeagueMonth(news);
            return news;
        }

        internal void AuditTie(string id, int bit) => SetTie(FindFaction(id), bit, true);

        /// <summary>Gives an AI realm enough holdings to reach its initial league threshold and a fresh conquest.</summary>
        internal string AuditMakeConqueror()
        {
            SeedFactionWorld();
            var realms = FactionWorld.realms.Where(r => Active(r) && LeagueEligible(FindFaction(r.id))).ToArray();
            var occupied = FactionWorld.realms.SelectMany(r => r.holdings ?? Array.Empty<string>()).ToHashSet();
            var target = realms.OrderByDescending(r => r.holdings.Length).ThenByDescending(r => FactionRosterGrade(r.id)).FirstOrDefault();
            if (target == null) return null;
            foreach (string node in FactionMap.Nodes.Keys.Where(n => !occupied.Contains(n) && !HoldsNode(n) && FactionMap.Route(FindFaction(target.id).seat, n) != null))
            {
                if (target.holdings.Length >= AiLeagueFirstHeld) break;
                target.holdings = target.holdings.Append(node).ToArray();
            }
            if (MonthStamp - 13 <= Policy.grace) Year += 1; // past the opening grace
            target.lastConquest = MonthStamp;
            League.nextTry = 0;
            return target.holdings.Length >= AiLeagueFirstHeld ? target.id : null;
        }

        internal bool AuditFormAgainstRealm(List<string> news) => TryFormLeagueAgainstRealm(news);
        internal void AuditFormAgainstRealmReset() => EndLeague("time", "");
        internal static IEnumerable<MapFaction> AuditFactions() => FactionMap.Factions;
        internal int AuditDays(MapFaction f, string node) => AidDays(f, node);
        internal float AuditAcceptance(MapFaction f) => AidAcceptance(f);
        internal void AuditKnowAll() { SeedFactionWorld(); foreach (var f in FactionMap.Factions) SetFactionKnown(f.id); }
        internal void AuditResetAssignments() => Story.assignments = Array.Empty<AssignmentRecord>();

        internal bool AuditBuild(string id, int count)
        {
            var building = Data.Buildings.FirstOrDefault(b => b.id == id);
            if (building == null) return false;
            for (int i = 0; i < Buildings.Length && count > 0; i++)
                if (Buildings[i] == null) { Buildings[i] = building; count--; }
            return count == 0;
        }
    }
}
#endif
