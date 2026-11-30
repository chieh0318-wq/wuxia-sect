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
            if (known.Length > 0 && preferredLine == null)
                preferredLine = known[StableFighterNumber(key) % known.Length].category;
            var lines = leader ? faction.leaderLines?.Where(l => l != null).Select(l =>
                new SkillLine { id = l.id, rank = l.rank, cap = l.cap }).ToArray() : null;
            if (leader || notable != null) lines ??= character?.lines;
            string rank = (leader ? faction.leaderRank : notable?.rank) ?? fallbackRank;
            string cap = leader ? faction.leaderCap : notable?.cap;
            if (rank == "B+") rank = "B"; // Legacy faction data has three pre-catalog B+ entries.
            if (RankSystem.Order(rank) < 0)
            {
                int head = RankSystem.Index(faction?.leaderRank ?? "B");
                int low = faction == null || faction.Outlaw || faction.type == "merchant" ? 0 : 1;
                rank = RankSystem.At(Math.Clamp(head - 3 + StableFighterNumber(key) % 3, low, low + 2));
            }
            return SandboxFighter(key, name, portrait ?? (leader ? faction.PortraitId : character?.portrait ?? character?.id),
                gender ?? character?.gender, rank, cap, preferredLine, arts, lines, leader ? faction.leaderWeapon : null, character?.attrs);
        }

        internal DiscipleData EncounterFighter(BattleRequest req, int slot, string name, string portrait)
        {
            if (req.gateFaction != null || req.commanderDuel)
                return FactionFighter(req.gateFaction ?? WorldMapData.Load().Factions.FirstOrDefault(f => f.leader == req.enemyLeadName),
                    name, portrait, slot: slot);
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
                var choices = MartialArts.All.Where(a => a.category == major && !string.IsNullOrEmpty(a.move)
                    && RankSystem.Index(a.tier) <= RankSystem.Index(rank)).ToArray();
                if (choices.Length == 0)
                    choices = MartialArts.All.Where(a => a.category == major && !string.IsNullOrEmpty(a.move)).ToArray();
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

        internal BattleRequest AssaultBattleRequest(MapFaction foe, string[] party = null, IEnumerable<WarHelper> invited = null)
        {
            var request = new BattleRequest
            {
                encounter = BattleEncounter.Boss, ground = BattleGround.MountainGate, expeditionParty = party,
                enemyCount = AssaultEnemyCount(foe), enemyLeadName = string.IsNullOrWhiteSpace(foe.leader) ? foe.Label + "掌門" : foe.leader,
                enemyLeadPortrait = foe.PortraitId, leadAsStandee = true, commanderDuel = true
            };
            FillAssaultRoster(request, foe, invited);
            return request;
        }

        internal string SandboxOpposition(BattleRequest request)
        {
            var people = SandboxEncounterRoster(request);
            string Grade(DiscipleData person) => person.name + BattleCombatant.FormatRank(FighterRank(person), request.BeastParty);
            string lead = Grade(people[0]);
            if (request.gateFaction == null)
                return string.Join("、", people.Select(Grade).Distinct());
            var known = (request.defenderNotables ?? Array.Empty<KeqingFoe>()).Concat((request.keqingFoes ?? Array.Empty<KeqingFoe>()).Take(3)).ToArray();
            var names = known.Select(n => $"{n.name}【{FighterRank(FactionFighter(request.gateFaction, n.name, n.portrait, n.gender, RankSystem.At(n.tier), n.line))}】");
            var ranks = people.Skip(1 + known.Length).Select(p => RankSystem.Index(FighterRank(p))).Distinct().OrderBy(r => r).ToArray();
            string guards = ranks.Length == 0 ? null : "守門門人 " + string.Join("／", ranks.Select(RankSystem.At));
            return "守方　" + string.Join("、", new[] { lead }.Concat(names).Append(guards).Where(x => x != null));
        }

        internal static string GuardName(MapFaction faction, int slot) => $"{faction.Label}門人・{slot}";

        internal DiscipleData[] SandboxEncounterRoster(BattleRequest req) =>
            Enumerable.Range(0, Math.Max(1, req.enemyCount)).Select(slot =>
            {
                string name = slot == 0 ? req.enemyLeadName
                    : req.gateFaction != null ? GuardName(req.gateFaction, slot)
                    : req.minionNames is { Length: > 0 } ? req.minionNames[(slot - 1) % req.minionNames.Length]
                    : $"隨從・{slot}";
                return EncounterFighter(req, slot, name, slot == 0 ? req.enemyLeadPortrait : "npc_am02");
            }).ToArray();

        internal string FighterRank(DiscipleData person) => FighterRank(person.lines, person.weapon);
        internal string FighterRank(SkillLine[] lines, string weapon) => RankSystem.Martial(lines, weaponDelta: WeaponRankDelta(weapon));
        internal static string FighterCap(DiscipleData person) => RankSystem.Martial(person.lines, true);
    }
}
