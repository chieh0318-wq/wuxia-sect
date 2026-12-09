using System;
using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    public sealed partial class GameState
    {
        private readonly Dictionary<string, DiscipleData> sandboxFighters = new();
        private bool sandboxWorldSeeded, sandboxFightersAdded;

        private static string FactionFighterKey(string faction, string name, int slot = 0) =>
            name?.StartsWith("客卿・", StringComparison.Ordinal) == true ? $"keqing:{name}" : $"faction:{faction}:{name}:{slot}";

        internal DiscipleData FactionFighter(MapFaction faction, string name, string portrait = null,
            string gender = null, string fallbackRank = null, string preferredLine = null, int slot = 0)
        {
            var notable = faction?.notables?.FirstOrDefault(n => n?.name == name);
            bool leader = faction != null && faction.leader == name && !string.IsNullOrEmpty(name);
            var character = GateCharacter(name);
            string key = FactionFighterKey(faction?.id, name, slot);
            string[] arts = (character?.signatureSkills ?? Array.Empty<string>())
                .Concat(faction?.martialArts ?? Array.Empty<string>()).Distinct().ToArray();
            var known = arts.Select(MartialArts.Find).Where(a => a != null && a.Combat).ToArray();
            var sectArts = known.Where(a => a.id.StartsWith("sect_", StringComparison.Ordinal)).ToArray();
            var signature = leader ? sectArts.FirstOrDefault()
                : notable != null ? sectArts.Skip(1).FirstOrDefault() : null;
            if (signature != null) preferredLine = signature.category;
            if (known.Length > 0 && preferredLine == null)
                preferredLine = known[StableFighterNumber(key) % known.Length].category;
            var lines = leader ? faction.leaderLines?.Where(l => l != null).Select(l =>
                new SkillLine { id = l.id, rank = l.rank, cap = l.cap }).ToArray() : null;
            if (leader || notable != null) lines ??= character?.lines;
            string rank = (leader ? faction.leaderRank : notable?.rank) ?? fallbackRank;
            string cap = leader ? faction.leaderCap : notable?.cap;
            if (faction != null && notable == null && !leader && slot > 0 && name == GuardName(faction, slot))
            {
                rank = GuardRank(faction, slot);
                cap = RankSystem.At(Math.Min(RankSystem.Index("S"), RankSystem.Index(rank) + 1));
            }
            if (rank == "B+") rank = "B"; // Legacy faction data has three pre-catalog B+ entries.
            if (RankSystem.Order(rank) < 0)
            {
                int head = RankSystem.Index(faction?.leaderRank ?? "B");
                int low = faction == null || faction.Outlaw || faction.type == "merchant" ? 0 : 1;
                rank = RankSystem.At(Math.Clamp(head - 3 + StableFighterNumber(key) % 3, low, low + 2));
            }
            var fighter = SandboxFighter(key, name, portrait ?? (leader ? faction.PortraitId : character?.portrait ?? character?.id),
                gender ?? character?.gender, rank, cap, preferredLine, arts, lines, leader ? faction.leaderWeapon : null, character?.attrs);
            // Existing saves cache the old generic moves. Add the authored move without reseeding ranks or learned arts.
            if (signature != null && !fighter.signatureSkills.Contains(signature.id))
            {
                fighter.signatureSkills = fighter.signatureSkills.Prepend(signature.id).ToArray();
                sandboxFightersAdded = true;
            }
            return fighter;
        }

        internal DiscipleData EncounterFighter(BattleRequest req, int slot, string name, string portrait)
        {
            if (req.gateFaction != null || req.commanderDuel)
            {
                if (req.gateFaction != null && slot == 0 && name == GuardName(req.gateFaction, 1))
                    return FactionFighter(req.gateFaction, name, portrait, slot: 1);
                return FactionFighter(req.gateFaction ?? WorldMapData.Load().Factions.FirstOrDefault(f => f.leader == req.enemyLeadName),
                    name, portrait, slot: slot);
            }
            string key = $"encounter:{req.enemyLeadStandee ?? req.enemyLeadName}:{slot}";
            string rank = slot == 0 ? req.fighterRank ?? (req.IsBoss ? "B" : "C")
                : req.escortRank ?? (req.IsBoss ? "C" : "D");
            return SandboxFighter(key, name, portrait, slot == 0 ? req.enemyLeadGender : null, rank, null, req.fighterLine, null, null, null);
        }

        private DiscipleData SandboxFighter(string key, string name, string portrait, string gender, string rank,
            string cap, string preferredLine, string[] factionArts, SkillLine[] authored, string weapon, int[] attrs = null)
        {
            if (sandboxFighters.TryGetValue(key, out var existing) && existing.lines is { Length: > 0 }
                && existing.signatureSkills is { Length: > 0 }) return existing;

            int seed = StableFighterNumber(key);
            var supported = new[] { "sword", "blade", "fist", "polearm", "hidden", "neigong", "qinggong" };
            string major = RankSystem.BestCombat((authored ?? Array.Empty<SkillLine>()).Where(line => line != null).ToArray())?.id
                ?? (RankSystem.IsCombat(preferredLine) ? preferredLine : supported[seed % supported.Length]);
            cap = RankSystem.Order(cap) < 0 ? RankSystem.At(Math.Min(RankSystem.Index("SS"), RankSystem.Index(rank) + 1)) : cap;
            if (RankSystem.Index(cap) < RankSystem.Index(rank)) cap = rank;
            var lines = RankSystem.Seed(authored, null, null, "D", "E");
            var primary = lines.First(l => l.id == major);
            primary.rank = RankSystem.At(Math.Max(RankSystem.Index(primary.rank), RankSystem.Index(rank)));
            primary.cap = RankSystem.At(Math.Max(RankSystem.Index(primary.cap), RankSystem.Index(cap)));
            lines = existing?.lines is { Length: > 0 } ? existing.lines : lines;

            var arts = (factionArts ?? Array.Empty<string>()).Select(MartialArts.Find).Where(a => a != null && a.Combat)
                .Where(a => a.category == major || authored?.Any(l => l.id == a.category) == true)
                .Select(a => a.id).Distinct().ToArray();
            if (arts.Length == 0)
            {
                // v1129 T49／T50: the C 入門冊 (first and second) stay out of NPC kits so existing sandbox fighters keep their seeded art.
                var choices = MartialArts.All.Where(a => a.category == major && !string.IsNullOrEmpty(a.move)
                    && RankSystem.Index(a.tier) <= RankSystem.Index(rank) && !T48ManualSources.IsIntroC(a.id)).ToArray();
                if (choices.Length == 0)
                    choices = MartialArts.All.Where(a => a.category == major && !string.IsNullOrEmpty(a.move)
                        && !T48ManualSources.IsIntroC(a.id)).ToArray();
                if (choices.Length > 0) arts = new[] { choices[seed % choices.Length].id };
            }

            var person = existing ?? new DiscipleData
            {
                id = key, name = name, portrait = portrait ?? "npc_am02", gender = gender ?? "男",
                loyalty = 100, weapon = weapon,
                attrs = attrs is { Length: > 0 } ? (int[])attrs.Clone()
                    : Enumerable.Range(0, AttributeSystem.Count).Select(i => 9 + (seed >> (i * 3 % 24) & 7)).ToArray()
            };
            person.lines = lines;
            person.signatureSkills = arts;
            sandboxFighters[key] = person;
            sandboxFightersAdded = true;
            return person;
        }

        private static int StableFighterNumber(string key)
        {
            uint hash = 2166136261;
            foreach (char ch in key) hash = unchecked((hash ^ ch) * 16777619);
            return (int)(hash & int.MaxValue);
        }

        private void EnsureSandboxWorld()
        {
            if (sandboxWorldSeeded) return;
            foreach (var faction in WorldMapData.Load().Factions)
            {
                if (!string.IsNullOrEmpty(faction.leader)) FactionFighter(faction, faction.leader);
                foreach (var notable in faction.notables ?? Array.Empty<FactionNotable>())
                    if (notable != null && !string.IsNullOrEmpty(notable.name)) FactionFighter(faction, notable.name);
                for (int slot = 1; slot < Math.Max(16, (faction.notables?.Length ?? 0) + 4); slot++)
                    FactionFighter(faction, GuardName(faction, slot), "npc_am02", slot: slot);
                string helperRank = RankSystem.At(Math.Clamp(RankSystem.Index(faction.leaderRank) - 4,
                    RankSystem.Index("C"), RankSystem.Index("B")));
                foreach (string mark in HelperMarks.Take(AidPerFaction))
                    FactionFighter(faction, $"{faction.Label}{HelperNoun(faction)}・{mark}", fallbackRank: helperRank);
            }
            foreach (var profile in Economy.keqing ?? Array.Empty<KeqingProfile>())
                if (profile != null) FactionFighter(null, "客卿・" + profile.name, profile.portrait, profile.gender, profile.rank, profile.line);
            foreach (var road in RealmContent.Data.roadEvents)
                foreach (var choice in road.choices)
                    if (choice?.battle != null) SandboxEncounterRoster(RealmContent.Battle(choice.battle, BattleGround.Road));
            foreach (var request in SandboxRealms()) SandboxEncounterRoster(request);
            sandboxWorldSeeded = true;
        }

        private static IEnumerable<BattleRequest> SandboxRealms() =>
            SecretRealms.All.Where(realm => realm.boss != null)
                .Select(realm => RealmContent.Battle(realm.boss, BattleGround.MountainGate))
                .Concat(RealmContent.Data.treasures.Where(site => site.Guarded).Select(site => RealmContent.Battle(site.guardian)));

        internal Dictionary<string, string> SandboxRealmRanks() =>
            SandboxRealms().SelectMany(SandboxEncounterRoster).Distinct().ToDictionary(person => person.id, FighterRank);

        internal Dictionary<string, string> SandboxRanks()
        {
            EnsureSandboxWorld();
            return sandboxFighters.ToDictionary(entry => entry.Key, entry => FighterRank(entry.Value));
        }

        internal bool AiBreakthroughRoster(MapFaction faction, bool raiseCap, string grantArtId = null)
        {
            if (faction == null) return false;
            EnsureSandboxWorld();
            var roster = FactionCombatRoster(faction);
            bool broke = false;
            foreach (var person in roster)
            {
                if (person?.lines is not { Length: > 0 }) continue;
                var best = RankSystem.BestCombat(person.lines);
                if (best != null) TrainLine(best, 10f);
            }
            if (raiseCap)
            {
                var star = roster.FirstOrDefault(p => p != null && RankSystem.BestCombat(p.lines) is { } b &&
                    RankSystem.Index(b.cap) < (p.name == faction.leader ? RankSystem.Index("SSS") : RankSystem.Index("SS")));
                if (star != null && RankSystem.BestCombat(star.lines) is { } starBest)
                {
                    int capIdx = RankSystem.Index(starBest.cap);
                    starBest.cap = RankSystem.At(Math.Min(RankSystem.Index("SSS"), capIdx + 1));
                    TrainLine(starBest, 15f);
                    broke = true;
                }
            }
            if (!string.IsNullOrEmpty(grantArtId))
            {
                var art = MartialArts.Find(grantArtId);
                var lead = roster.FirstOrDefault();
                if (art != null && art.Combat && !string.IsNullOrEmpty(art.move) && lead != null &&
                    !(lead.signatureSkills?.Contains(grantArtId) == true))
                {
                    lead.signatureSkills = (lead.signatureSkills ?? Array.Empty<string>()).Append(grantArtId).ToArray();
                }
            }
            return broke;
        }

        private void TrainSandboxWorld()
        {
            EnsureSandboxWorld();
            var absent = GatePrisoners.Where(p => p.disposition != "released")
                .Select(p => FactionFighterKey(p.faction, p.name)).ToHashSet();
            foreach (var person in sandboxFighters.Values)
                if (!absent.Contains(person.id) && person.lines is { Length: > 0 })
                    TrainLine(RankSystem.BestCombat(person.lines), 2f + StableFighterNumber(person.id) % 3);
        }

        private void CarryCaptiveMartial(GatePrisoner captive, DiscipleData recruit)
        {
            if (!sandboxFighters.TryGetValue(FactionFighterKey(captive.faction, captive.name), out var fighter)) return;
            recruit.rank = RankSystem.Martial(fighter.lines);
            recruit.cap = FighterCap(fighter);
            recruit.lines = fighter.lines;
            recruit.attrs = fighter.attrs;
            recruit.signatureSkills = fighter.signatureSkills;
        }

        internal BattleRequest AssaultBattleRequest(MapFaction foe, string[] party = null, IEnumerable<WarHelper> invited = null, MapNode targetNode = null)
        {
            bool isSeat = targetNode == null || IsFactionSeat(foe, targetNode.id);
            string curLeader = FactionLeaderName(foe);
            string curPortrait = FactionPortrait(foe);
            string leadName;
            string leadPortrait;
            bool duel = false;
            if (isSeat)
            {
                bool avail = !string.IsNullOrWhiteSpace(curLeader) && GatePersonAvailable(foe.id, curLeader);
                leadName = avail ? curLeader : GuardName(foe, 1);
                leadPortrait = avail ? curPortrait : "npc_am02";
                duel = avail;
            }
            else
            {
                var notables = DefenderNotables(foe)
                    .Where(n => GatePersonAvailable(foe.id, n.name) && n.name != curLeader)
                    .ToArray();
                if (notables.Length > 0)
                {
                    var picked = notables[Math.Abs(StableFighterNumber(foe.id + ":" + targetNode.id)) % notables.Length];
                    leadName = picked.name;
                    leadPortrait = string.IsNullOrEmpty(picked.portrait) ? "npc_am02" : picked.portrait;
                }
                else
                {
                    int startSlot = 1 + Math.Abs(StableFighterNumber(targetNode.id)) % 4;
                    leadName = GuardName(foe, startSlot);
                    for (int k = 0; k < 8; k++)
                    {
                        string cand = GuardName(foe, startSlot + k);
                        if (GatePersonAvailable(foe.id, cand)) { leadName = cand; break; }
                    }
                    leadPortrait = "npc_am02";
                }
            }
            var request = new BattleRequest
            {
                encounter = BattleEncounter.Boss, ground = BattleGround.MountainGate, expeditionParty = party,
                enemyCount = isSeat ? AssaultEnemyCount(foe) : Math.Max(7, Math.Min(10, AssaultEnemyCount(foe) * 2 / 3)),
                enemyLeadName = leadName,
                enemyLeadPortrait = leadPortrait,
                leadAsStandee = isSeat && duel,
                commanderDuel = duel
            };
            FillAssaultRoster(request, foe, invited, isSeat);
            return request;
        }

        internal string SandboxOpposition(BattleRequest request)
        {
            var people = SandboxEncounterRoster(request);
            string Grade(DiscipleData person) => person.name + BattleCombatant.FormatRank(FighterRank(person), request.BeastParty);
            if (request.gateFaction == null)
                return string.Join("、", people.Select(Grade).Distinct());
            return "守方名冊\n" + RosterRows(people.Select(p => RosterName(p) + BattleCombatant.FormatRank(FighterRank(p), false)));
        }

        private static string GuardRank(MapFaction faction, int slot)
        {
            if (faction.id is "huayue" or "shaolin")
                return new[] { "S", "A+", "A", "A", "A", "B", "A", "A+", "B", "A" }[(slot - 1) % 10];
            if (faction.id == "yeyu" && slot == 3) return "S";
            if (faction.id == "yeyu" && slot == 4) return "A+";
            if (faction.id == "heisong" && slot == 4) return "A";
            if (faction.type == "sect" && faction.disciples >= 300)
                return new[] { "A+", "A", "B", "B", "A", "C" }[(slot - 1) % 6];
            if (faction.type is "court" or "military" or "foreign")
                return new[] { "A", "B", "C", "B", "D" }[(slot - 1) % 5];
            if (faction.type is "merchant" or "clan")
                return new[] { "B", "A", "C", "B", "D", "C" }[(slot - 1) % 6];
            if (faction.Outlaw)
                return new[] { "D", "C", "D", "C", "D", "E" }[(slot - 1) % 6];
            return new[] { "B", "A", "C", "B", "C", "D" }[(slot - 1) % 6];
        }

        internal static string GuardRole(DiscipleData person)
        {
            string name = person.name.Split('・')[0];
            return new[] { "長老", "護法", "親傳", "內門", "護衛", "門人" }.FirstOrDefault(role => name.EndsWith(role, StringComparison.Ordinal));
        }

        internal static bool IsRosterGuard(DiscipleData person) =>
            person.id.StartsWith("faction:", StringComparison.Ordinal) && !person.id.EndsWith(":0", StringComparison.Ordinal);

        internal static string GuardName(MapFaction faction, int slot)
        {
            string role = faction.type == "sect" ? slot switch
            {
                1 => "長老",
                2 or 3 => "護法",
                4 or 5 => "親傳",
                _ => "內門"
            } : slot <= 3 ? "護衛" : "門人";
            const string surnames = "韋柳趙鄭陸葉韓崔李鄧郭魏蘇陶錢秦";
            string[] names = { "行遠", "知白", "承岳", "守拙", "懷瑾", "季川", "聽松", "雲舟", "長風",
                "行簡", "景明", "昭衡", "文琢", "聞溪", "松亭", "望舒", "立雪", "景山", "敬之", "如晦" };
            int surname = StableFighterNumber(faction.id) % surnames.Length;
            return $"{faction.Label}{role}・{surnames[(surname + slot) % surnames.Length]}{names[(slot - 1) % names.Length]}";
        }

        internal DiscipleData[] FactionCombatRoster(MapFaction faction)
        {
            if (faction == null) return Array.Empty<DiscipleData>();
            string curLeader = FactionLeaderName(faction);
            bool lead = !string.IsNullOrEmpty(curLeader) && GatePersonAvailable(faction.id, curLeader);
            var request = new BattleRequest
            {
                gateFaction = faction, enemyCount = AssaultEnemyCount(faction),
                enemyLeadName = lead ? curLeader : GuardName(faction, 1),
                enemyLeadPortrait = lead ? FactionPortrait(faction) : "npc_am02",
                defenderNotables = DefenderNotables(faction).Where(n => GatePersonAvailable(faction.id, n.name) && n.name != curLeader).ToArray(),
                keqingFoes = KeqingFoes(faction), keqingLimit = int.MaxValue
            };
            return SandboxEncounterRoster(request);
        }

        internal DiscipleData[] RaidRoster(SectRaid raid)
        {
            var faction = FindFaction(raid.faction);
            if (faction == null) return Array.Empty<DiscipleData>();
            var available = FactionCombatRoster(faction);
            if (raid.fighters is not { Length: > 0 }) return available;
            var ids = raid.fighters.ToHashSet();
            var roster = available.Where(p => ids.Contains(p.id)).ToArray();
            return roster.Length > 0 ? roster : available;
        }

        internal string RaidRosterText(SectRaid raid) => RosterRows(RaidRoster(raid)
            .Concat((raid.foeHelpers ?? Array.Empty<WarHelper>()).Select(HelperFighter))
            .Select(person => $"{RosterName(person)}【{FighterRank(person)}】"));

        private static string RosterName(DiscipleData person) => IsRosterGuard(person)
            ? $"{GuardRole(person)} {person.name.Split('・').Last()}" : person.name;

        private static string RosterRows(IEnumerable<string> labels) => string.Join("\n", labels
            .Select((label, index) => (label, index)).GroupBy(entry => entry.index / 2)
            .Select(row => string.Join("　", row.Select(entry => entry.label))));

        internal DiscipleData HelperFighter(WarHelper helper) =>
            FactionFighter(FindFaction(helper.faction), helper.name, fallbackRank: helper.rank);

        internal DiscipleData[] SandboxEncounterRoster(BattleRequest req)
        {
            if (req.enemyPeople != null) return req.enemyPeople;
            var notable = req.defenderNotables ?? Array.Empty<KeqingFoe>();
            var guests = req.keqingFoes ?? Array.Empty<KeqingFoe>();
            int namedCount = notable.Length + Math.Min(req.keqingLimit, guests.Length);
            bool actingLeader = req.gateFaction != null && req.enemyLeadName == GuardName(req.gateFaction, 1);

            return Enumerable.Range(0, Math.Max(1, req.enemyCount)).Select(slot =>
            {
                if (slot == 0) return EncounterFighter(req, slot, req.enemyLeadName, req.enemyLeadPortrait);
                if (slot <= namedCount)
                {
                    var named = slot <= notable.Length ? notable[slot - 1] : guests[slot - 1 - notable.Length];
                    return FactionFighter(req.gateFaction, named.name, named.portrait, named.gender,
                        RankSystem.At(named.tier), named.line);
                }
                if (req.gateFaction != null)
                {
                    int guardSlot = slot - namedCount + (actingLeader ? 1 : 0);
                    string gName = GuardName(req.gateFaction, guardSlot);
                    if (gName == req.enemyLeadName) gName = GuardName(req.gateFaction, guardSlot + 10);
                    return EncounterFighter(req, guardSlot, gName, "npc_am02");
                }
                string name = req.minionNames is { Length: > 0 } ? req.minionNames[(slot - 1) % req.minionNames.Length] : $"隨從・{slot}";
                return EncounterFighter(req, slot, name, "npc_am02");
            }).ToArray();
        }

        internal string FighterRank(DiscipleData person) => FighterRank(person.lines, person.weapon);
        internal string FighterRank(SkillLine[] lines, string weapon) => RankSystem.Martial(lines, weaponDelta: WeaponRankDelta(weapon));
        internal static string FighterCap(DiscipleData person) => RankSystem.Martial(person.lines, true);
    }
}
