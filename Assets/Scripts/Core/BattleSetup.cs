using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    internal sealed class BattleCombatant
    {
        public string rank;
        public bool beast;
        public string RankLabel => FormatRank(rank, beast);
        internal static string FormatRank(string rank, bool beast) =>
            string.IsNullOrEmpty(rank) ? "" : beast ? $"（相當於 {rank} 階）" : $"【{rank}】";
        public string name, spriteId, portraitId, gender, memberId;
        public Texture2D standee;
        public bool isPlayer;
        public int level, hp, maxHp, qi, maxQi, attack, speed;
        public float dodge, hit, crit = AttributeSystem.BaseCrit;
        public float talentHit, talentCrit, talentCritDmg, talentReduction;
        public int talentBasicAttack, qiRegen, internalAttack;
        /// <summary>v1126e #1: 外防 takes outer strikes, 內防 takes inner-power strikes (BattleCatalog.IsInner).</summary>
        public int outerDefense, innerDefense, phase = 1, intentRound;
        /// <summary>Both defences at once (enemies and the sect-war roster read or set them together).</summary>
        public int defense
        {
            get => (outerDefense + innerDefense) / 2;
            set => outerDefense = innerDefense = value;
        }
        /// <summary>v1126e #1: the stronger of 外功攻擊 / 內功威力.</summary>
        public int Offense => Math.Max(attack, internalAttack);
        public string element, enemyProfile;
        public BattleSkill intent;
        public BattleCombatant intentTarget;
        /// <summary>v1124 C14: slot ("skill" / "ultimate") → battle_skills.json id from the arts this fighter knows.</summary>
        public Dictionary<string, string> moves = new();
        public string[] knownMoves = Array.Empty<string>();
        public bool personalArts, isInstrument;
        public string weaponKind;
        /// <summary>v1129 S2C: a fighter lent by another sect (助陣) — hits at GameState.GuestCohesion, half 內力 when switched in.</summary>
        public bool guest;
        public GateMorale gateMorale;
        public int gateRank;
        public GatePrisoner gateIdentity;
        public readonly Dictionary<string, int> statuses = new();
        public BattleCombatant guardingTarget;
        public bool guardingAll;
        public int guardTurns;
        public float guardReduction;
        public bool hasPartyGuard;
        public bool Alive => hp > 0;
    }

    internal enum BattleEncounter
    {
        Normal,
        Boss
    }

    internal enum GateMorale { None, Renowned, Ordinary, Bandit, Merchant }

    internal enum BattleGround { Road, MountainGate, Fortification }

    internal sealed class BattleRequest
    {
        public BattleEncounter encounter;
        public BattleGround ground;
        public GateMorale gateMorale;
        public string enemyLeadGender;
        public bool BeastParty => enemyLeadPortrait?.StartsWith("beast_", StringComparison.Ordinal) == true;
        public string enemyLeadPortrait = "npc_am01";
        public string enemyLeadName = "山賊頭目";
        public int enemyCount = 3;
        public float difficulty = 1.0f;
        public Action<bool> onComplete;
        public Action<IEnumerable<GatePrisoner>> onGateAftermath;
        public Action<string> onBattleRefusal;
        public MapFaction gateFaction;
        public bool defendingGate;
        public int defenseBonus;
        /// <summary>
        /// v1124 C15/C16: a named guardian fights as its own portrait standee; a beast names a Resources standee path
        /// (falls back to the generic boss art until P2 paints it). Escorts can carry their own names.
        /// </summary>
        public bool leadAsStandee, commanderDuel;
        public string enemyLeadStandee;
        public string[] minionNames;
        public string fighterRank, fighterLine, escortRank;
        /// <summary>
        /// v1124 C17 同門切磋: the player side is exactly these fighters ("hero" or disciple ids) and the opposing side
        /// is built from <see cref="sparOpponents"/> with the same stat derivation — no bandits involved.
        /// </summary>
        public string[] sparParty, sparOpponents, expeditionParty;
        /// <summary>v1129 S2ECON: named 客卿 fighting for the defender; they take the escort slots (max four enemies on the field).</summary>
        public KeqingFoe[] keqingFoes;
        /// <summary>
        /// v1129 S2C 守方全員上場: the defending sect's 名宿 (its 掌門 is the boss) — they take escort places before 客卿, and any
        /// beyond four wait in the reserve. foeGuests: other 包圍網 members' fighters at the gate; allyGuests: fighters lent to
        /// the player (invited neighbours, or league members when the player joined the league). Filled by GameState.FillAssaultRoster.
        /// </summary>
        public KeqingFoe[] defenderNotables;
        internal DiscipleData[] enemyPeople;
        internal int keqingLimit = 3;
        public WarHelper[] allyGuests, foeGuests;
        public bool IsSparring => sparParty is { Length: > 0 } && sparOpponents is { Length: > 0 };
        public bool IsBoss => encounter == BattleEncounter.Boss;
        public bool realmBattle;
        public Dictionary<string, (int hp, int qi)> persistentVitals;
        public string MusicCue => realmBattle ? "realm_battle" : gateFaction != null || defendingGate || ground == BattleGround.Fortification ? "siege" : "battle";

        public static BattleRequest MapAssault(string factionName, string leaderName, string leaderPortrait,
            float guard) => new()
        {
            encounter = guard >= .9f ? BattleEncounter.Boss : BattleEncounter.Normal,
            enemyLeadName = guard >= .9f && !string.IsNullOrWhiteSpace(leaderName) ? leaderName : factionName + "頭目",
            enemyLeadPortrait = guard >= .9f ? leaderPortrait : "npc_am01",
            enemyCount = 4,
            difficulty = Mathf.Clamp(guard + .15f, .8f, 1.4f)
        };
    }

    // Encounter construction preserves the stats derived from each party member.
    internal static class BattleSetup
    {
        // v1126e #1: 內功威力 now shares 外功攻擊's base, so the sheet figure is the battle figure. Only the v1126d
        // before/after simulation still converts the old base-25 figure.
        private static int InnerAttack(int power) => AttributeSystem.LegacyV1126d
            ? Mathf.RoundToInt(power * (AttributeSystem.BaseAttack / (float)AttributeSystem.LegacyBaseQiPower))
            : power;

        // Kept for the historical v1126e sweep's API. S5 combat does not use this weight.
        internal static float InnerSurplusScaling = .25f;

        public static (List<BattleCombatant> party, List<BattleCombatant> enemies) Create(GameState state, BattleRequest req, BattleCatalog catalog)
        {
            if (req.IsSparring)
                return Sparring(state, req, catalog);
            var players = Party(state, req, catalog);

            if (req.defendingGate)
            {
                players[0].gateMorale = GateMorale.Ordinary;
                for (int i = 0; i < players.Count; i++)
                {
                    var unit = players[i];
                    unit.gateRank = unit.memberId == GameState.HeroId ? 2
                        : i == 0 || AssignmentSystem.Grade(state, unit.memberId) == AssignmentSystem.Ladder.Length - 1 ? 1 : 0;
                    unit.outerDefense += req.defenseBonus;
                    unit.innerDefense += req.defenseBonus;
                }
            }

            var enemies = EnemyRoster(state, req, catalog);
            AddGuests(state, players, enemies, req, catalog);
            if (req.gateFaction != null && !req.defendingGate && enemies.Count > BattleModel.MaxActivePerSide)
            {
                enemies = enemies
                    .OrderBy(u => u.gateRank == 2 ? 3 : u.gateRank == 1 ? 2 : (u.guest || (u.memberId?.StartsWith("keqing:") == true)) ? 1 : 0)
                    .ToList();
            }
            if (req.persistentVitals != null)
            {
                foreach (var unit in players)
                {
                    if (unit != null && !string.IsNullOrEmpty(unit.memberId) &&
                        req.persistentVitals.TryGetValue(unit.memberId, out var saved))
                    {
                        unit.hp = Mathf.Clamp(saved.hp, 1, unit.maxHp);
                        unit.qi = Mathf.Clamp(saved.qi, 0, unit.maxQi);
                    }
                }
            }
            return (players, enemies);
        }

        internal static List<BattleCombatant> Party(GameState state, BattleRequest req, BattleCatalog catalog)
        {
            var players = new List<BattleCombatant>();
            var ids = req.expeditionParty ?? new[] { GameState.HeroId }
                .Concat(state.Disciples.Where(member => member != null).Take(2).Select(member => member.id)).ToArray();
            foreach (string id in ids)
            {
                if (id == GameState.HeroId) players.Add(Hero(state, catalog));
                else if (state.Disciples.Find(member => member?.id == id) is DiscipleData member)
                {
                    if (req.onBattleRefusal != null && (players.Count > 0 || ids.Contains(GameState.HeroId))
                        && member.loyalty < 40 && state.CanRefuseBattle(member, UnityEngine.Random.value))
                    {
                        req.onBattleRefusal($"{member.name}按住劍柄，低聲道：「此陣，我不去。」");
                        continue;
                    }
                    players.Add(Member(state, member, catalog, true));
                }
            }
            if (players.Count == 0) players.Add(Hero(state, catalog));

            return players;
        }

        internal static List<BattleCombatant> EnemyRoster(GameState state, BattleRequest req, BattleCatalog catalog)
        {
            string[] profiles = { "scout", "axe", "assassin" };
            var enemies = new List<BattleCombatant>();
            var roster = req.enemyPeople ?? state.SandboxEncounterRoster(req);
            for (int slot = 0; slot < roster.Length; slot++)
            {
                string profile = slot == 0 ? (req.IsBoss ? "boss" : "leader") : profiles[(slot - 1) % profiles.Length];
                var person = roster[slot];
                var unit = Opponent(state, person, catalog, profile);
                unit.beast = req.BeastParty;
                if (slot == 0)
                {
                    unit.gateRank = 2;
                    unit.gateMorale = req.gateMorale;
                    if (req.gateFaction != null && (person.name == state.FactionLeaderName(req.gateFaction) ||
                        req.defenderNotables?.Any(n => n.name == person.name) == true ||
                        req.gateFaction.notables?.Any(n => n != null && n.name == person.name) == true))
                        unit.gateIdentity = state.GateIdentity(req.gateFaction, person.name, unit.portraitId, unit.gender, unit.rank);
                    unit.standee = string.IsNullOrEmpty(req.enemyLeadStandee) ? null : Resources.Load<Texture2D>(req.enemyLeadStandee);
                    if (req.leadAsStandee || unit.standee != null) unit.spriteId = null;
                    else unit.spriteId = "enemy_boss";
                    if (req.IsBoss)
                    {
                        int rankIdx = RankSystem.Index(unit.rank);
                        float soloBoost = roster.Length == 1 ? 1.35f : roster.Length == 2 ? 1.15f : 1.0f;
                        float bossHpMult = 1.45f * soloBoost;
                        int rankHpFloor = rankIdx switch
                        {
                            >= 8 => 1250,
                            7 => 980,
                            6 => 780,
                            5 => 620,
                            4 => 500,
                            3 => 360,
                            2 => 260,
                            _ => 200
                        };
                        int targetHp = Mathf.Max(Mathf.RoundToInt(unit.maxHp * bossHpMult),
                            Mathf.RoundToInt(rankHpFloor * (roster.Length == 1 ? 1.1f : 0.9f)));
                        unit.hp = unit.maxHp = targetHp;
                        unit.qi = unit.maxQi = Mathf.Max(unit.maxQi, 120 + rankIdx * 30);
                    }
                }
                if (slot > 0 && req.gateFaction != null &&
                    (req.defenderNotables?.Any(n => n.name == person.name) == true || person.id.StartsWith("keqing:")))
                {
                    unit.gateRank = req.defenderNotables?.Any(n => n.name == person.name) == true ? 1 : 0;
                    unit.gateIdentity = state.GateIdentity(req.gateFaction, person.name, unit.portraitId, unit.gender, unit.rank);
                }
                enemies.Add(unit);
            }

            return enemies;
        }

        private static BattleCombatant Opponent(GameState state, DiscipleData person, BattleCatalog catalog, string profile)
        {
            var unit = Member(state, person, catalog, false);
            unit.enemyProfile = profile;
            unit.element = catalog.Enemies[profile].element;
            if (person.portrait == "npc_am02") unit.spriteId = "enemy_" + profile;
            return unit;
        }

        private static void AddGuests(GameState state, List<BattleCombatant> players, List<BattleCombatant> enemies,
            BattleRequest req, BattleCatalog catalog)
        {
            BattleCombatant Build(WarHelper h, int k, bool ally)
            {
                var faction = GameState.FindFaction(h.faction);
                var person = state.FactionFighter(faction, h.name, fallbackRank: h.rank);
                var unit = Opponent(state, person, catalog, new[] { "scout", "axe", "assassin" }[k % 3]);
                unit.isPlayer = ally;
                unit.guest = true;
                unit.attack = Mathf.RoundToInt(unit.attack * GameState.GuestCohesion);
                unit.internalAttack = Mathf.RoundToInt(unit.internalAttack * GameState.GuestCohesion);
                if (!ally && req.gateFaction != null && h.Named && faction != null)
                    unit.gateIdentity = state.GateIdentity(faction, h.name, unit.portraitId, unit.gender, unit.rank);
                return unit;
            }
            if (req.foeGuests is { Length: > 0 })
                enemies.AddRange(req.foeGuests.Select((h, k) => Build(h, k, false)));
            if (req.allyGuests is not { Length: > 0 }) return;
            var guests = req.allyGuests.Select((h, k) => Build(h, k, true)).ToList();
            bool guestsFirst = !req.defendingGate && players.Count + guests.Count >= 2 * enemies.Count;
            var own = players.ToList();
            players.Clear();
            if (guestsFirst) players.AddRange(guests.Concat(own));
            else players.AddRange(own.Take(BattleModel.MaxActivePerSide).Concat(guests).Concat(own.Skip(BattleModel.MaxActivePerSide)));
        }
        /// <summary>v1124 C17: a bout between fellow disciples — both sides use their own derived stats and arts.</summary>
        private static (List<BattleCombatant>, List<BattleCombatant>) Sparring(GameState state, BattleRequest req,
            BattleCatalog catalog)
        {
            BattleCombatant Build(string id, bool ally)
            {
                if (id == "hero")
                {
                    var hero = Hero(state, catalog);
                    hero.isPlayer = ally;
                    return hero;
                }
                var member = state.Disciples.FirstOrDefault(d => d?.id == id);
                return member == null ? null : Member(state, member, catalog, ally);
            }
            var players = req.sparParty.Select(id => Build(id, true)).Where(unit => unit != null).ToList();
            var enemies = req.sparOpponents.Select(id => Build(id, false)).Where(unit => unit != null).ToList();
            string[] profiles = { "leader", "scout", "axe", "assassin" };
            for (int i = 0; i < enemies.Count; i++)
            {
                enemies[i].enemyProfile = profiles[i % profiles.Length];
                enemies[i].element = catalog.Enemies[enemies[i].enemyProfile].element;
            }
            return (players, enemies);
        }

        private static BattleCombatant Hero(GameState state, BattleCatalog catalog)
        {
            var stats = state.HeroStats;
            bool instrument = SkillMoveCatalog.IsInstrumentName(state.Equipped("武器")?.name);
            var baseMoves = catalog == null ? Array.Empty<string>() :
                MartialArts.KnownMoves(state.ProtagonistArts, state.Protagonist.major, catalog.Skills.ContainsKey);
            var bookMoves = catalog == null ? Array.Empty<string>() : SkillMoveCatalog.RegisterCombatantMoves(catalog, "hero", state.Protagonist.skillLevels, state.Protagonist.lines, instrument);
            var allMoves = bookMoves.Concat(baseMoves).Distinct().Take(6).ToArray();
            return state.ApplyBattleTalents(GameState.HeroId, new BattleCombatant
            {
                // v1124 B10/A5: the battle HUD names the protagonist, never 「三師兄／三師姐」.
                memberId = GameState.HeroId,
                rank = state.FighterRank(state.Protagonist.lines, state.Protagonist.weapon),
                name = !string.IsNullOrWhiteSpace(state.Protagonist.name) ? state.Protagonist.name
                    : state.Protagonist.title,
                standee = catalog == null ? null : CharacterFactory.HeroOriginStandee(state.Protagonist.gender,
                    state.Protagonist.lookId ?? state.Protagonist.portrait,
                    state.Protagonist.backgroundId, state.Protagonist.title),
                portraitId = state.Protagonist.portrait ?? state.Protagonist.lookId,
                gender = state.Protagonist.gender,
                isPlayer = true,
                isInstrument = instrument,
                weaponKind = state.Equipped("武器")?.EffectiveWeaponKind ?? (!string.IsNullOrEmpty(state.Protagonist.weapon) ? GearItem.InferWeaponKind(state.Protagonist.weapon) : null),
                level = 10 + state.Year * 2 + state.TechCount,
                hp = stats.MaxHp, maxHp = stats.MaxHp,
                qi = stats.MaxQi, maxQi = stats.MaxQi,
                attack = Math.Max(28, stats.Attack),
                speed = Math.Max(15, stats.Speed),
                outerDefense = stats.OuterDefense, innerDefense = stats.InnerDefense,
                element = "木",
                dodge = stats.Dodge,
                hit = stats.Hit, crit = stats.Crit, qiRegen = stats.QiRegen,
                internalAttack = InnerAttack(stats.QiPower),
                personalArts = true,
                hasPartyGuard = HasPartyGuardTrait(state, GameState.HeroId, state.HeroAttributes, state.Protagonist.lines),
                knownMoves = allMoves,
                moves = catalog == null ? null : MartialArts.Moves(state.ProtagonistArts,
                    RankSystem.Major(state.Protagonist.lines, state.Protagonist.major)?.id, catalog.Skills.ContainsKey)
            });
        }

        internal static BattleCombatant Member(GameState state, DiscipleData d, BattleCatalog catalog, bool ally)
        {
            var lines = d.lines is { Length: > 0 }
                ? d.lines
                : RankSystem.Seed(null, d.rank, d.cap, RankSystem.BaseCap, RankSystem.BaseRank);
            var derived = state.DiscipleCombatStats(d, lines);
            var baseMoves = catalog == null ? Array.Empty<string>() : MartialArts.KnownMoves(state.ArtsOf(d), RankSystem.BestCombat(lines)?.id, catalog.Skills.ContainsKey);
            bool inst = SkillMoveCatalog.IsInstrumentName(d.weapon)
                || SkillMoveCatalog.IsInstrumentName(state.Equipped("武器", d)?.name);
            var bookMoves = catalog == null ? Array.Empty<string>() : SkillMoveCatalog.RegisterCombatantMoves(catalog, d.id ?? d.name, null, lines, inst);
            // v1129 T40: levelled starting arts (青梅竹馬) always keep their move; the lowest book moves make room.
            var starterMoves = catalog == null ? Array.Empty<string>() : (d.skillLevels ?? Array.Empty<SkillProgress>())
                .Select(entry => MartialArts.Find(entry?.id)?.move)
                .Where(id => !string.IsNullOrEmpty(id) && catalog.Skills.ContainsKey(id)).Distinct().Take(6).ToArray();
            // Keep the faction fighter's signature in the usable list even when the generic rank moves fill it.
            var personalMoves = d.id?.StartsWith("faction:", StringComparison.Ordinal) == true
                ? baseMoves.Where(id => id.StartsWith("mv_sect_", StringComparison.Ordinal)).Take(2).Concat(starterMoves).Distinct().Take(6).ToArray()
                : starterMoves;
            var allMoves = (personalMoves.Length == 0 ? bookMoves : bookMoves.Skip(Mathf.Max(0, bookMoves.Length - (6 - personalMoves.Length))))
                .Concat(personalMoves).Concat(baseMoves).Distinct().Take(6).ToArray();
            float loyalty = GameState.LoyaltyFactor(d.loyalty);
            return state.ApplyBattleTalents(d.id, new BattleCombatant
            {
                memberId = d.id,
                rank = state.FighterRank(lines, d.weapon),
                name = d.name,
                spriteId = null,
                portraitId = PortraitService.IdOrDefault(d.portrait, d.id),
                gender = d.gender,
                isPlayer = ally,
                isInstrument = inst,
                weaponKind = state.Equipped("武器", d)?.EffectiveWeaponKind ?? (!string.IsNullOrEmpty(d.weapon) ? GearItem.InferWeaponKind(d.weapon) : null),
                level = 8 + state.Year,
                hp = derived.MaxHp, maxHp = derived.MaxHp, qi = derived.MaxQi, maxQi = derived.MaxQi,
                attack = Mathf.RoundToInt(derived.Attack * loyalty),
                speed = derived.Speed,
                outerDefense = derived.OuterDefense, innerDefense = derived.InnerDefense,
                element = "水",
                dodge = derived.Dodge,
                hit = derived.Hit, crit = derived.Crit, qiRegen = derived.QiRegen,
                internalAttack = Mathf.RoundToInt(InnerAttack(derived.QiPower) * loyalty),
                personalArts = true,
                hasPartyGuard = HasPartyGuardTrait(state, d.id, state.DiscipleAttributes(d), lines),
                knownMoves = allMoves,
                moves = catalog == null ? null : MartialArts.Moves(state.ArtsOf(d), RankSystem.BestCombat(lines)?.id, catalog.Skills.ContainsKey)
            });
        }

        private static bool HasPartyGuardTrait(GameState state, string id, int[] attrs, SkillLine[] lines)
        {
            if (AttributeSystem.Value(attrs, "con") >= 14) return true;
            if ((lines ?? Array.Empty<SkillLine>()).Any(l => l != null &&
                l.id is "fist" or "polearm" or "neigong" && RankSystem.Index(l.rank) >= RankSystem.Index("B")))
                return true;
            var talents = state?.TalentsOf(id) ?? Array.Empty<string>();
            return talents.Any(t => t is "diamond_body" or "iron_shirt" or "stone_body" or "p_hermit" or "baidu_buqin");
        }
    }
}
