using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    internal sealed class BattleCombatant
    {
        public string name, spriteId, portraitId, gender, memberId;
        public Texture2D standee;
        public bool isPlayer;
        public int level, hp, maxHp, qi, maxQi, attack, speed;
        public float dodge, hit, crit = AttributeSystem.BaseCrit;
        public float talentHit, talentCrit, talentReduction;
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
        /// <summary>v1129 S2C: a fighter lent by another sect (助陣) — hits at GameState.GuestCohesion, half 內力 when switched in.</summary>
        public bool guest;
        public GateMorale gateMorale;
        public int gateRank;
        public GatePrisoner gateIdentity;
        public readonly Dictionary<string, int> statuses = new();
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
        public WarHelper[] allyGuests, foeGuests;
        public bool IsSparring => sparParty is { Length: > 0 } && sparOpponents is { Length: > 0 };
        public bool IsBoss => encounter == BattleEncounter.Boss;
        public string MusicCue => IsBoss ? "boss" : "battle";

        public static BattleRequest MapAssault(string factionName, string leaderName, string leaderPortrait,
            int garrison, float guard) => new()
        {
            encounter = guard >= .9f ? BattleEncounter.Boss : BattleEncounter.Normal,
            enemyLeadName = guard >= .9f && !string.IsNullOrWhiteSpace(leaderName) ? leaderName : factionName + "頭目",
            enemyLeadPortrait = guard >= .9f ? leaderPortrait : "npc_am01",
            enemyCount = garrison >= 45 ? 4 : 3,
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

        /// <summary>
        /// v1126e #1: enemies scale from 外功 plus half of any 內功 surplus. v1126d read 外功 only, so a 內功 build met
        /// bosses with ~30% less 氣血 (BattleSimV1126e: 6.0 rounds against 7.2 for 外功); scaling on the full 內功 swung
        /// it the other way (8.6), because the inner arts carry no area or armour-breaking moves. A quarter (sweep 0 / .25 / .5)
        /// keeps every build within about ±10% win rate and ±1 round of v1126d without either pure build pulling ahead.
        /// </summary>
        internal static float InnerSurplusScaling = .25f;
        private static int Scaled(int attack, int inner) => AttributeSystem.LegacyV1126d ? attack
            : attack + Mathf.RoundToInt(InnerSurplusScaling * Math.Max(0, inner - attack));
        private static int Offense(BattleCombatant unit) => Scaled(unit.attack, unit.internalAttack);
        private static int Offense(DerivedStats stats) => Scaled(stats.Attack, stats.QiPower);

        public static (List<BattleCombatant> party, List<BattleCombatant> enemies) Create(GameState state, BattleRequest req, BattleCatalog catalog)
        {
            if (req.IsSparring)
                return Sparring(state, req, catalog);
            var stats = state.HeroStats;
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

            // Build enemy squad
            var enemies = new List<BattleCombatant>();
            float diff = Mathf.Clamp(req.difficulty, 0.7f, 1.8f);
            // Budget about five rounds of focused damage for the boss, plus its escorts.
            // Attacks stay moderate so the party can spend those rounds fighting.
            float partyHp = (float)players.Average(unit => unit.maxHp);
            int bossHp = req.IsBoss
                ? Mathf.RoundToInt(players.Sum(Offense) * 7.9f * diff)
                : Mathf.RoundToInt(stats.MaxHp * 1.15f * diff);
            var leadStandee = string.IsNullOrEmpty(req.enemyLeadStandee) ? null : Resources.Load<Texture2D>(req.enemyLeadStandee);
            enemies.Add(new BattleCombatant
            {
                name = req.enemyLeadName,
                gateMorale = req.gateMorale,
                gateRank = 2,
                gateIdentity = req.gateFaction == null || string.IsNullOrEmpty(req.gateFaction.leader) ? null
                    : state.GateIdentity(req.gateFaction, req.gateFaction.leader, req.enemyLeadPortrait, "男", req.gateFaction.leaderRank),
                spriteId = leadStandee != null || req.leadAsStandee ? null : "enemy_boss",
                standee = leadStandee,
                portraitId = req.enemyLeadPortrait,
                gender = req.gateFaction == null ? "男" : GameState.GateCharacter(req.enemyLeadName)?.gender ?? "男",
                isPlayer = false,
                level = 10 + Mathf.RoundToInt(diff * 5),
                hp = bossHp, maxHp = bossHp, qi = 100, maxQi = 100,
                attack = Mathf.RoundToInt((req.IsBoss ? partyHp * .135f : Offense(stats) * .72f) * diff),
                speed = Math.Max(10, stats.Speed - 3),
                defense = Math.Max(AttributeSystem.MinDefense, (int)players.Average(Offense) / 3),
                enemyProfile = req.IsBoss ? "boss" : "leader",
                dodge = 0.05f
            });
            string[] minionSprites = { "enemy_scout", "enemy_axe", "enemy_assassin" };
            string[] minionProfiles = { "scout", "axe", "assassin" };
            string[] minionNames = req.minionNames is { Length: > 0 } ? req.minionNames : new[] { "山賊斥候", "山寨悍匪", "黑衣刺客" };
            int count = !req.defendingGate && req.gateMorale == GateMorale.None ? Mathf.Clamp(req.enemyCount, 1, 4) : req.enemyCount;
            for (int i = 1; i < count; i++)
            {
                int mHp = Mathf.RoundToInt(stats.MaxHp * 0.58f * diff);
                enemies.Add(new BattleCombatant
                {
                    name = minionNames[(i - 1) % minionNames.Length],
                    spriteId = minionSprites[(i - 1) % minionSprites.Length],
                    portraitId = "npc_am02",
                    gender = "男",
                    isPlayer = false,
                    level = 8 + Mathf.RoundToInt(diff * 4),
                    hp = mHp, maxHp = mHp, qi = 60, maxQi = 60,
                    attack = Mathf.RoundToInt((req.IsBoss ? partyHp * .055f : Offense(stats) * .52f) * diff),
                    speed = Math.Max(10, stats.Speed - 4 + (req.gateMorale == GateMorale.None ? i : (i - 1) % 3 + 1)),
                    defense = Math.Max(5, Offense(stats) / 5),
                    enemyProfile = minionProfiles[(i - 1) % minionProfiles.Length],
                    dodge = 0.06f
                });
            }

            AddKeqing(state, enemies, req, stats, partyHp, diff);
            AddGuests(state, players, enemies, req, stats, partyHp, diff, catalog);
            foreach (var enemy in enemies) enemy.element = catalog.Enemies[enemy.enemyProfile].element;
            var leader = WorldMapData.Load().Factions.FirstOrDefault(faction => faction.PortraitId == req.enemyLeadPortrait);
            var known = (leader?.martialArts ?? Array.Empty<string>()).Select(MartialArts.Find).Where(art => art != null);
            enemies[0].knownMoves = MartialArts.KnownMoves(known, null, catalog.Skills.ContainsKey);
            enemies[0].personalArts = req.commanderDuel && enemies[0].knownMoves.Length > 0;
            return (players, enemies);
        }

        /// <summary>
        /// v1129 S2ECON: 客卿 replace the generic escorts (and fill empty slots up to four enemies). Each tier above A adds 8%
        /// to an escort's 氣血 / 攻擊 baseline, and they start from a sturdier base (.72 / .60 instead of .58 / .52).
        /// </summary>
        private static void AddKeqing(GameState state, List<BattleCombatant> enemies, BattleRequest req, DerivedStats stats, float partyHp, float diff)
        {
            // v1129 S2C: the defender's own 名宿 first, then (at most three) 客卿. Escort places 1–3 are replaced, any
            // extra 名宿 join the reserve (BattleModel fields four). 客卿 alone behave exactly as in S2ECON (never past four).
            var named = (req.defenderNotables ?? Array.Empty<KeqingFoe>()).Select(n => (foe: n, notable: true))
                .Concat((req.keqingFoes ?? Array.Empty<KeqingFoe>()).Take(3).Select(k => (foe: k, notable: false))).ToArray();
            if (named.Length == 0) return;
            for (int k = 0; k < named.Length; k++)
            {
                var foe = named[k].foe;
                float tier = 1f + .08f * (foe.tier - RankSystem.Index("A"));
                int hp = Mathf.RoundToInt(stats.MaxHp * .72f * tier * diff);
                string profile = foe.line is "blade" or "polearm" or "fist" ? "axe" : foe.line == "hidden" ? "assassin" : "scout";
                var unit = new BattleCombatant
                {
                    name = foe.name,
                    gateRank = named[k].notable ? 1 : 0,
                    gateIdentity = req.gateFaction == null ? null : state.GateIdentity(req.gateFaction,
                        foe.name, foe.portrait, foe.gender, RankSystem.At(foe.tier)),
                    spriteId = req.gateFaction != null && foe.portrait != "npc_am02" ? null : "enemy_" + profile,
                    portraitId = foe.portrait,
                    gender = foe.gender ?? "男",
                    isPlayer = false,
                    level = 9 + Mathf.RoundToInt(diff * 4) + foe.tier,
                    hp = hp, maxHp = hp, qi = 70, maxQi = 70,
                    attack = Mathf.RoundToInt((req.IsBoss ? partyHp * .07f : Offense(stats) * .6f) * tier * diff),
                    speed = Math.Max(10, stats.Speed - 2 + k),
                    defense = Math.Max(5, Offense(stats) / 4),
                    enemyProfile = profile,
                    dodge = .07f
                };
                int slot = 1 + k;
                if (slot < enemies.Count) enemies[slot] = unit;
                else if (enemies.Count < 4 || named[k].notable || req.defenderNotables is { Length: > 0 }) enemies.Add(unit);
            }
        }

        /// <summary>
        /// v1129 S2C 助陣. Enemy-side guests (other 包圍網 members' fighters) join behind the defender's own people. Player-side
        /// guests are added after the boss was sized, so they really help (the boss does not grow with them). Same base as a
        /// 客卿 (.72 氣血 / .60 攻擊 × 8% per tier above A) and attack × GameState.GuestCohesion (不如本派齊心).
        /// 守方優勢 4: when the attackers number at least twice the defenders, the borrowed fighters go in first and the
        /// attacking sect's own people wait behind; otherwise our first four go in and the guests wait after them.
        /// </summary>
        private static void AddGuests(GameState state, List<BattleCombatant> players, List<BattleCombatant> enemies, BattleRequest req,
            DerivedStats stats, float partyHp, float diff, BattleCatalog catalog)
        {
            BattleCombatant Build(WarHelper h, int k, bool ally)
            {
                float tier = 1f + .08f * (RankSystem.Index(h.rank) - RankSystem.Index("A"));
                string profile = new[] { "scout", "axe", "assassin" }[k % 3];
                var faction = GameState.FindFaction(h.faction);
                int hp = Mathf.RoundToInt(stats.MaxHp * .72f * tier * (ally ? 1f : diff));
                return new BattleCombatant
                {
                    name = h.name, spriteId = ally ? null : "enemy_" + profile,
                    gateIdentity = !ally && req.gateFaction != null && h.Named && faction != null
                        ? state.GateIdentity(faction, h.name, h.role == "leader" ? faction.PortraitId : "npc_am02", "男", h.rank) : null,
                    portraitId = h.role == "leader" && faction != null ? faction.PortraitId : "npc_am02",
                    gender = "男", isPlayer = ally, guest = true,
                    level = 9 + Mathf.RoundToInt(diff * 4) + RankSystem.Index(h.rank),
                    hp = hp, maxHp = hp, qi = 70, maxQi = 70,
                    attack = Mathf.RoundToInt((ally ? Offense(stats) * .6f : req.IsBoss ? partyHp * .07f : Offense(stats) * .6f)
                        * tier * (ally ? 1f : diff) * GameState.GuestCohesion),
                    speed = Math.Max(10, stats.Speed - 2 + k % 3),
                    defense = Math.Max(5, Offense(stats) / 4),
                    element = ally ? "水" : null, enemyProfile = ally ? null : profile, dodge = .06f
                };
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
            var baseMoves = MartialArts.KnownMoves(state.ProtagonistArts, state.Protagonist.major, catalog.Skills.ContainsKey);
            var bookMoves = SkillMoveCatalog.RegisterCombatantMoves(catalog, "hero", state.Protagonist.skillLevels, state.Protagonist.lines, instrument);
            var allMoves = bookMoves.Concat(baseMoves).Distinct().Take(6).ToArray();
            return state.ApplyBattleTalents(GameState.HeroId, new BattleCombatant
            {
                // v1124 B10/A5: the battle HUD names the protagonist, never 「三師兄／三師姐」.
                memberId = GameState.HeroId,
                name = !string.IsNullOrWhiteSpace(state.Protagonist.name) ? state.Protagonist.name
                    : state.Protagonist.title,
                standee = CharacterFactory.HeroOriginStandee(state.Protagonist.gender,
                    state.Protagonist.lookId ?? state.Protagonist.portrait,
                    state.Protagonist.backgroundId, state.Protagonist.title),
                portraitId = state.Protagonist.portrait ?? state.Protagonist.lookId,
                gender = state.Protagonist.gender,
                isPlayer = true,
                isInstrument = instrument,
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
                knownMoves = allMoves,
                moves = MartialArts.Moves(state.ProtagonistArts,
                    RankSystem.Major(state.Protagonist.lines, state.Protagonist.major)?.id, catalog.Skills.ContainsKey)
            });
        }

        private static BattleCombatant Member(GameState state, DiscipleData d, BattleCatalog catalog, bool ally)
        {
            var lines = d.lines is { Length: > 0 }
                ? d.lines
                : RankSystem.Seed(null, d.rank, d.cap, RankSystem.BaseCap, RankSystem.BaseRank);
            var derived = AttributeSystem.Derive(state.DiscipleAttributes(d), lines, state.WeaponRankDelta(d.weapon));
            var baseMoves = MartialArts.KnownMoves(state.ArtsOf(d), RankSystem.BestCombat(lines)?.id, catalog.Skills.ContainsKey);
            bool inst = SkillMoveCatalog.IsInstrumentName(d.weapon);
            var bookMoves = SkillMoveCatalog.RegisterCombatantMoves(catalog, d.id ?? d.name, null, lines, inst);
            var allMoves = bookMoves.Concat(baseMoves).Distinct().Take(6).ToArray();
            float loyalty = GameState.LoyaltyFactor(d.loyalty);
            return state.ApplyBattleTalents(d.id, new BattleCombatant
            {
                memberId = d.id,
                name = d.name,
                spriteId = null,
                portraitId = PortraitService.IdOrDefault(d.portrait, d.id),
                gender = d.gender,
                isPlayer = ally,
                isInstrument = inst,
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
                knownMoves = allMoves,
                moves = MartialArts.Moves(state.ArtsOf(d), RankSystem.BestCombat(lines)?.id, catalog.Skills.ContainsKey)
            });
        }
    }
}
