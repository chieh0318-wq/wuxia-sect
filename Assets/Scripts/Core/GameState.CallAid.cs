using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class StoryProgress
    {
        public StoryValue[] aidRefusalPenalties;
    }

    /// <summary>
    /// v1129 S2C: one named fighter another sect lends to a 山門戰 (role: leader = 掌門, elder = 長老／名宿, disciple = 門人).
    /// Saved on the <see cref="SectRaid"/> (helpers on our side, foeHelpers on the attackers' side).
    /// </summary>
    [Serializable] public sealed class WarHelper
    {
        public string faction, name, rank, role;
        internal bool Named => role is "leader" or "elder";
    }

    /// <summary>
    /// v1129 S2C: which helper rule applies.
    /// League — a 包圍網 is involved: each sect sends at most 3, never its 掌門, and keeps its strongest 長老 at home.
    /// Defend / Attack — ordinary times: only neighbours; at most 3 per sect with 掌門＋長老 together at most 1
    /// (Attack: never the 掌門 — 攻方助陣不可帶掌門).
    /// </summary>
    internal enum AidMode { League, Defend, Attack }

    public sealed partial class GameState
    {
        private const int AidFameLead = 25;
        /// <summary>v1129 S2C: 「鄰近」 = a sect whose seat is at most this many road days from the battle (same 45 as S2REP / 包圍網).</summary>
        internal const int AidNeighborDays = 45;
        internal const int AidPerFaction = 3, AidMaxFactions = 2;
        /// <summary>v1129 S2C: 「不如本派齊心」 — every borrowed fighter hits at 95%; one switched in from the reserve also starts with half 內力.</summary>
        internal const float GuestCohesion = .95f;

        internal int FactionFameTotal(MapFaction faction) =>
            Mathf.Max(0, FactionFame.Of(faction).Total - ValueOf(Story.aidRefusalPenalties ?? Array.Empty<StoryValue>(), faction.id));

        // ── who may be asked ──

        private bool BoundToEnemy(string id, string enemyId) => !string.IsNullOrEmpty(enemyId) &&
            (Realm(id)?.patron == enemyId || FactionWorld.accords.Any(a => (a.kind == "aid" || a.kind == "league") &&
                Involves(a, id) && Involves(a, enemyId)));

        private IEnumerable<MapFaction> AidPool(string enemyId, IEnumerable<string> asked)
        {
            SeedFactionWorld();
            var skip = new HashSet<string>(asked ?? Array.Empty<string>());
            return FactionMap.Factions.Where(f => f.id != enemyId && !f.Court && IsFactionKnown(f.id) && !skip.Contains(f.id) &&
                !HasTie(f.id, Diplomacy.Merged) && Active(Realm(f.id)) && !(LeagueTargetsPlayer && InLeague(f.id)) &&
                !LeagueBesieged(f.id) && !BoundToEnemy(f.id, enemyId));
        }

        private int AidDays(MapFaction faction, string node) => FactionMap.Route(faction.seat, node)?.Days ?? int.MaxValue;

        /// <summary>v1129 S2C: neighbours (≤ <see cref="AidNeighborDays"/> days from <paramref name="node"/>) that can be asked, best first.</summary>
        internal MapFaction[] AidCandidates(string node, string enemyId, IEnumerable<string> asked = null) =>
            AidPool(enemyId, asked).Select(f => (f, days: AidDays(f, node))).Where(e => e.days <= AidNeighborDays)
                .OrderByDescending(e => HasTie(e.f.id, Diplomacy.Pact | Diplomacy.Alliance))
                .ThenByDescending(e => AidAcceptance(e.f)).ThenBy(e => e.days).Select(e => e.f).ToArray();

        /// <summary>v1129 S2C: sworn friends that are too far to come (shown with the 「太遠」 line, never asked).</summary>
        internal string AidTooFar(string node, string enemyId, IEnumerable<string> asked = null)
        {
            var far = AidPool(enemyId, asked).Where(f => HasTie(f.id, Diplomacy.Pact | Diplomacy.Alliance))
                .Select(f => (f, days: AidDays(f, node))).Where(e => e.days > AidNeighborDays && e.days < int.MaxValue)
                .OrderBy(e => e.days).FirstOrDefault();
            return far.f == null ? null : AidText.TooFar(far.f.Label, far.days);
        }

        private MapFaction AidFaction(SectRaid raid) => raid == null ? null : AidCandidates(raid.target, raid.faction, raid.asked).FirstOrDefault();

        // ── will they come ──

        private float AidGoodwill => Mathf.Min(.2f, Mathf.Max(0, GoodFame - EvilFame) * .004f);

        private bool AidPressured(MapFaction faction) => Reputation - FactionFameTotal(faction) >= AidFameLead &&
            (!HasTie(faction.id, Diplomacy.Pact | Diplomacy.Alliance) || FameSpectrum == "不正不邪");

        /// <summary>v1129 S2C: 「正在相爭」 — at war with us right now, or a bitter enemy (態度 ≤ −60). Null when not.</summary>
        internal string AidRivalry(MapFaction faction)
        {
            if (Story.sectRaid?.faction == faction.id || FactionWorld.invasions.Any(r => r.faction == faction.id))
                return "正與本門交兵";
            if (Attitude(faction) <= -60) return "與本門積怨甚深";
            return null;
        }

        /// <summary>
        /// S2REP base (盟友 72% / others 50%, 態度 ×0.3%, 善名 edge, 懾於聲望 ≥ 88%) plus v1129 S2C relations:
        /// 正在相爭 ×0.25, 關係差 (態度 ≤ −25) ×0.5. Range 5%–98%.
        /// </summary>
        private float AidAcceptance(MapFaction faction)
        {
            float trust = Attitude(faction) * .003f + AidGoodwill;
            float willingness = (HasTie(faction.id, Diplomacy.Pact | Diplomacy.Alliance) ? .72f : .50f) + trust;
            if (AidPressured(faction)) willingness = Mathf.Max(.88f, willingness + Mathf.Min(.10f, EvilFame * .002f));
            if (AidRivalry(faction) != null) willingness *= .25f;
            else if (Attitude(faction) <= -25) willingness *= .5f;
            return Mathf.Clamp(willingness, .05f, .98f);
        }

        /// <summary>A sworn ally or a warm friend (態度 ≥ 30) sends a 掌門／長老 in person; others send only 門人.</summary>
        private bool AidWarm(MapFaction faction) =>
            HasTie(faction.id, Diplomacy.Pact | Diplomacy.Alliance) || Attitude(faction) >= 30 && !AidPressured(faction);

        internal AidMode RaidAidMode(SectRaid raid) => raid != null && (raid.league || LeagueTargetsPlayer) ? AidMode.League : AidMode.Defend;

        /// <summary>v1129 S2C: the helper rule for a 攻山 on <paramref name="foe"/>.</summary>
        internal AidMode AssaultAidMode(MapFaction foe) =>
            foe != null && (LeagueBesieged(foe.id) || LeagueTargetsPlayer && InLeague(foe.id)) ? AidMode.League : AidMode.Attack;

        // ── who comes ──

        private static readonly string[] HelperMarks = { "甲", "乙", "丙", "丁" };

        private static string HelperNoun(MapFaction faction) => faction.type switch
        {
            "sect" => "門人", "clan" => "家將", "merchant" => "護衛", "bandit" => "嘍囉", "military" => "親兵",
            "foreign" => "勇士", _ => "差役"
        };

        /// <summary>
        /// v1129 S2C: the fighters <paramref name="faction"/> lends (at most 3).
        /// League: no 掌門; its strongest 名宿 stays home (名門不可把最強的長老全派來), the next ones come, 門人 fill up.
        /// Defend: a warm sect sends one 長老 (a sworn 結義 sect: its 掌門 if it has no 名宿 ... or the 掌門 himself) + 門人.
        /// Attack: like Defend but never the 掌門.
        /// </summary>
        internal static WarHelper[] ComposeHelpers(MapFaction faction, AidMode mode, bool warm, bool sworn = false)
        {
            if (faction == null) return Array.Empty<WarHelper>();
            var notables = (faction.notables ?? Array.Empty<FactionNotable>())
                .Where(n => !string.IsNullOrWhiteSpace(n?.name) && !string.IsNullOrWhiteSpace(n.rank))
                .OrderByDescending(n => RankSystem.Index(n.rank)).ToList();
            bool hasLeader = !string.IsNullOrWhiteSpace(faction.leader) && !string.IsNullOrWhiteSpace(faction.leaderRank);
            var list = new List<WarHelper>();
            WarHelper Elder(FactionNotable n) => new() { faction = faction.id, name = n.name, rank = n.rank, role = "elder" };
            if (mode == AidMode.League)
                list.AddRange(notables.Skip(1).Take(AidPerFaction).Select(Elder));
            else if (warm)
            {
                if (mode == AidMode.Defend && hasLeader && (sworn || notables.Count == 0))
                    list.Add(new WarHelper { faction = faction.id, name = faction.leader, rank = faction.leaderRank, role = "leader" });
                else if (notables.Count > 0) list.Add(Elder(notables[0]));
            }
            string rank = RankSystem.At(Mathf.Clamp(RankSystem.Index(faction.leaderRank) - 4, RankSystem.Index("C"), RankSystem.Index("B")));
            for (int i = 0; list.Count < AidPerFaction; i++)
                list.Add(new WarHelper { faction = faction.id, name = $"{faction.Label}{HelperNoun(faction)}・{HelperMarks[i % 4]}", rank = rank, role = "disciple" });
            return list.ToArray();
        }

        /// <summary>Roll one invitation. Returns the story line; on success <paramref name="helpers"/> holds who comes.</summary>
        private string AskForAid(MapFaction faction, AidMode mode, string enemyLabel, float chance, out WarHelper[] helpers)
        {
            helpers = Array.Empty<WarHelper>();
            if (UnityEngine.Random.value >= chance)
            {
                string rivalry = AidRivalry(faction);
                string why = rivalry != null ? AidText.RefuseRival(faction.Label, SectName, rivalry)
                    : Attitude(faction) < 0 ? AidText.RefuseCold(faction.Label)
                    : AidText.RefuseBusy(faction.Label);
                if (GoodFame >= 30 && GoodFame > EvilFame * 2)
                {
                    int loss = Mathf.Min(3, FactionFameTotal(faction));
                    SetValue(ref Story.aidRefusalPenalties, faction.id, loss, true, clamp: false);
                    ShiftAttitude(faction, -6);
                    return why + $"\n{faction.Label}拒絕名門相召，江湖聲望 −{loss}、態度 −6。";
                }
                ShiftAttitude(faction, -2);
                return why + "（態度 −2）";
            }
            bool sworn = HasTie(faction.id, Diplomacy.Alliance);
            helpers = ComposeHelpers(faction, mode, AidWarm(faction), sworn);
            string line = mode == AidMode.League ? AidText.AcceptLeague(faction.Label, helpers)
                : helpers.FirstOrDefault(h => h.role == "leader") is WarHelper leader ? AidText.AcceptLeader(faction.Label, leader.name, enemyLabel)
                : helpers.FirstOrDefault(h => h.role == "elder") is WarHelper elder ? AidText.AcceptElder(faction.Label, elder.name)
                : AidPressured(faction) ? AidText.AcceptCowed(faction.Label, helpers.Length)
                : AidText.AcceptDisciples(faction.Label, helpers.Length);
            if (AidPressured(faction)) return line;
            int gain = AidGoodwill > 0 ? 4 : 2;
            ShiftAttitude(faction, gain);
            return line + $"（態度 +{gain}）";
        }

        // ── 山門軍情：號召援軍 (defence) ──

        internal string RaidAidOffer(SectRaid raid)
        {
            if (raid == null || (raid.asked?.Length ?? 0) >= AidMaxFactions) return null;
            var faction = AidFaction(raid);
            string far = AidTooFar(raid.target, raid.faction, raid.asked);
            if (faction == null) return far;
            string offer = $"可請 {faction.Label}（{(AidPressured(faction) ? "懾於聲望" : HasTie(faction.id, Diplomacy.Pact | Diplomacy.Alliance) ? "願守盟約" : "鄰近門派")}・" +
                $"{(RaidAidMode(raid) == AidMode.League ? "包圍網之際，各派至多三人、掌門不出" : "至多三人，掌門長老至多一人")}）";
            return far == null ? offer : offer + "\n" + far;
        }

        internal float RaidAidChance(SectRaid raid, string worker)
        {
            var faction = AidFaction(raid);
            if (faction == null) return 0;
            return Mathf.Clamp(AidAcceptance(faction) +
                AttributeSystem.CheckBonus(AssignmentSystem.Attribute(this, worker, "cha")), .05f, .98f);
        }

        private string CallRaidAid(SectRaid raid, string worker)
        {
            var faction = AidFaction(raid);
            if (faction == null) return "鄰近已無門派可請。";
            raid.aidRequested = true;
            raid.asked = (raid.asked ?? Array.Empty<string>()).Append(faction.id).ToArray();
            string ask = AidText.Ask(faction.Label, NameOf(raid.faction), WarNode(raid.target));
            string result = AskForAid(faction, RaidAidMode(raid), NameOf(raid.faction), RaidAidChance(raid, worker), out var helpers);
            if (helpers.Length > 0)
            {
                raid.helpers = (raid.helpers ?? Array.Empty<WarHelper>()).Concat(helpers).ToArray();
                var first = raid.helpers.FirstOrDefault(h => h.Named) ?? raid.helpers[0];
                raid.aidFaction = first.faction; // S2REP fields kept for old readers: the first named helper
                raid.aidName = first.name;
                raid.aidRank = first.rank;
            }
            return ask + "\n" + result;
        }

        /// <summary>
        /// Every helper on our side of the 門派戰役. Saves from S2REP carry a single aidName (no helpers array) — it still
        /// fights. Each fighter is a zero-troop named unit (S2REP stats: 氣血 85＋12×段位 …), attack × <see cref="GuestCohesion"/>.
        /// </summary>
        internal static WarUnit[] RaidAidUnits(SectRaid raid)
        {
            if (raid == null) return Array.Empty<WarUnit>();
            var helpers = raid.helpers is { Length: > 0 } ? raid.helpers
                : string.IsNullOrEmpty(raid.aidName) ? Array.Empty<WarHelper>()
                : new[] { new WarHelper { faction = raid.aidFaction, name = raid.aidName, rank = raid.aidRank, role = "elder" } };
            return helpers.Select((h, i) => HelperWarUnit(h, i, raid.counter == "謠言惑眾", false)).ToArray();
        }

        /// <summary>The first helper (S2REP API, kept for the audit and old callers).</summary>
        internal static WarUnit RaidAidUnit(SectRaid raid) => RaidAidUnits(raid).FirstOrDefault();

        /// <summary>v1129 S2C: the attackers' borrowed fighters (各派三員) at our gate.</summary>
        internal static WarUnit[] RaidFoeHelperUnits(SectRaid raid) =>
            (raid?.foeHelpers ?? Array.Empty<WarHelper>()).Select((h, i) => HelperWarUnit(h, i, false, true)).ToArray();

        private static WarUnit HelperWarUnit(WarHelper helper, int index, bool rumoured, bool foe)
        {
            int rank = RankSystem.Index(helper.rank);
            var faction = FindFaction(helper.faction);
            return new WarUnit
            {
                Id = "raid_aid:" + helper.faction + (index > 0 ? ":" + index : ""), Name = helper.name, Rear = !foe,
                Portrait = helper.role == "leader" ? faction?.PortraitId : null,
                Kind = TroopKind.Disciples, Qi = rumoured ? 15 : 30,
                BaseHealth = 85 + rank * 12,
                Attack = Mathf.RoundToInt((15 + rank * 4) * GuestCohesion), Defense = 4 + rank, Speed = 12 + rank
            };
        }

        // ── 攻山 helpers ──

        /// <summary>v1129 S2C: up to three neighbours the player may ask before a 攻山 (with each one's chance).</summary>
        internal (MapFaction faction, float chance)[] AssaultAidOptions(string node, MapFaction foe, string worker = HeroId) =>
            AidCandidates(node, foe?.id).Take(3).Select(f => (f, Mathf.Clamp(AidAcceptance(f) +
                AttributeSystem.CheckBonus(AssignmentSystem.Attribute(this, worker, "cha")), .05f, .98f))).ToArray();

        internal string InviteAssaultAid(MapFaction faction, MapFaction foe, string node, float chance, List<WarHelper> into)
        {
            string ask = AidText.AskAssault(faction.Label, foe.Label, WarNode(node));
            string result = AskForAid(faction, AssaultAidMode(foe), foe.Label, chance, out var helpers);
            into.AddRange(helpers);
            return ask + "\n" + result;
        }

        /// <summary>v1129 S2C: the player joined a league besieging <paramref name="foe"/> — every member lends 3 non-掌門.</summary>
        internal WarHelper[] LeagueAssaultHelpers(MapFaction foe) =>
            foe != null && League.playerJoined && LeagueBesieged(foe.id)
                ? League.members.SelectMany(id => ComposeHelpers(FindFaction(id), AidMode.League, false)).ToArray()
                : Array.Empty<WarHelper>();

        /// <summary>v1129 S2C: we attack a member of the league besieging us — the other members each send 3 non-掌門 to its gate.</summary>
        internal WarHelper[] DefenderLeagueHelpers(MapFaction foe) =>
            foe != null && LeagueTargetsPlayer && InLeague(foe.id)
                ? League.members.Where(id => id != foe.id).SelectMany(id => ComposeHelpers(FindFaction(id), AidMode.League, false)).ToArray()
                : Array.Empty<WarHelper>();

        /// <summary>v1129 S2C 守方全員上場: the defending sect's own 名宿 stand at its gate (the 掌門 is the boss).</summary>
        internal static KeqingFoe[] DefenderNotables(MapFaction foe) =>
            (foe?.notables ?? Array.Empty<FactionNotable>()).Where(n => !string.IsNullOrWhiteSpace(n?.name) && !string.IsNullOrWhiteSpace(n.rank))
                .Select(n =>
                {
                    var person = GateCharacter(n.name);
                    return new KeqingFoe { name = n.name, portrait = person?.portrait ?? "npc_am02",
                        gender = person?.gender ?? "男", line = "", tier = RankSystem.Index(n.rank) };
                })
                .ToArray();

        /// <summary>v1129 S2C: one place that fills a 攻山 request's rosters (game and balance sim share it).</summary>
        internal void FillAssaultRoster(BattleRequest req, MapFaction foe, IEnumerable<WarHelper> invited)
        {
            req.gateFaction = foe;
            req.gateMorale = GateMoraleFor(foe);
            if (!GatePersonAvailable(foe.id, foe.leader))
            {
                req.enemyLeadName = foe.Label + "代掌門";
                req.enemyLeadPortrait = "npc_am02";
            }
            req.minionNames = new[] { foe.Label + "守門弟子", foe.Label + "巡山門人", foe.Label + "護院" };
            req.keqingFoes = KeqingFoes(foe);
            req.defenderNotables = DefenderNotables(foe).Where(n => GatePersonAvailable(foe.id, n.name)).ToArray();
            req.foeGuests = DefenderLeagueHelpers(foe);
            req.allyGuests = LeagueAssaultHelpers(foe).Concat(invited ?? Array.Empty<WarHelper>()).ToArray();
        }

        // ── the player and an AI-target league ──

        internal string LeagueJoinBlock()
        {
            var league = League;
            if (!league.Active) return "眼下江湖並無包圍網。";
            if (LeagueTargetsPlayer) return "這張包圍網正是衝著本門而來。";
            if (league.playerJoined) return "本門已在盟中。";
            if (league.target == Story.patronFaction ||
                HasTie(league.target, Diplomacy.Pact | Diplomacy.Alliance | Diplomacy.Merged | Diplomacy.Vassal))
                return $"本門與{NameOf(league.target)}有約在先，不便與盟。";
            return null;
        }

        private void InviteToLeague(List<string> news)
        {
            if (LeagueJoinBlock() != null) return;
            if (FactionWorld.envoy == null)
                FactionWorld.envoy = new FactionEnvoy { faction = League.leader, kind = "league", target = League.target, due = MonthStamp + 2 };
            news.Add(LeagueText.InviteNews(NameOf(League.leader), NameOf(League.target)));
        }

        internal string JoinLeague()
        {
            if (LeagueJoinBlock() is string block) return block;
            var league = League;
            league.playerJoined = true;
            league.playerJoins++;
            foreach (string id in league.members) ShiftAttitude(FindFaction(id), 6);
            ShiftAttitude(FindFaction(league.target), -20);
            return LeagueText.Joined(NameOf(league.leader), NameOf(league.target), string.Join("、", league.members.Select(NameOf)));
        }

        internal string DeclineLeague(string leaderId)
        {
            ShiftAttitude(FindFaction(leaderId), -5);
            return LeagueText.Declined(NameOf(leaderId));
        }

        /// <summary>One-line status for the 山門軍情 desk / faction notices.</summary>
        internal string LeagueStatus()
        {
            var league = League;
            if (!league.Active) return null;
            string members = string.Join("、", league.members.Select(NameOf));
            int left = Mathf.Max(0, league.until - MonthStamp);
            string count = $"成軍 {league.founders} 家、今 {league.members.Length} 家";
            return LeagueTargetsPlayer
                ? $"包圍網：{members}圍堵本門（{count}；擊退 {league.repelled}/{LeagueRepelToBreak}；盟約尚餘 {left} 個月）"
                : $"包圍網：{members}合圍{NameOf(league.target)}（{count}；尚餘 {left} 個月{(league.playerJoined ? "；本門在盟" : "")}）";
        }
    }
}
