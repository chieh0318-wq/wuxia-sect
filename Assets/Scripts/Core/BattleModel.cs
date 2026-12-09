using System;
using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    [Serializable]
    internal sealed class BattleSkill
    {
        public string id, label, element, status;
        public string category;
        public int qi, restoreQi, heal;
        public float power;
        public bool all, telegraph, allyTarget, inner;
        public bool TargetsAllies => allyTarget || heal > 0;
    }

    [Serializable]
    internal sealed class BattleStatus
    {
        public string id, label;
        public int turns, speed, qi;
        public float dot, attack = 1, incoming = 1, defense = 1;
        public bool skip, seal, evade;

        /// <summary>v1129 T40: true when any field hurts the bearer (內傷 / 瘋狂 count as afflictions, not buffs).</summary>
        internal bool Harmful => attack < 1 || defense < 1 || incoming > 1 || speed < 0 || qi < 0 || dot > 0 || skip || seal;

        internal bool Boon => !Harmful && (attack > 1 || incoming < 1 || speed > 0 || qi > 0 || evade || defense > 1);

        /// <summary>v1129 T40: every field the status really changes, e.g. 內傷「攻擊 −15%、防禦 −15%、受傷 +15%、速度 −12」.</summary>
        internal string Describe()
        {
            static string Pct(float value) => (value > 1 ? "+" : "−") + Math.Round(Math.Abs(value - 1) * 100) + "%";
            var parts = new List<string>();
            if (Math.Abs(attack - 1) > .001f) parts.Add("攻擊 " + Pct(attack));
            if (Math.Abs(defense - 1) > .001f) parts.Add("防禦 " + Pct(defense));
            if (Math.Abs(incoming - 1) > .001f) parts.Add("受傷 " + Pct(incoming));
            if (speed != 0) parts.Add("速度 " + (speed > 0 ? "+" : "−") + Math.Abs(speed));
            if (qi != 0) parts.Add("每回合內力 " + (qi > 0 ? "+" : "−") + Math.Abs(qi));
            if (dot > 0) parts.Add($"每回合失血 {dot * 100:0.#}%");
            if (skip) parts.Add("無法出招");
            if (seal) parts.Add("封招（不能用耗內力招式）");
            if (evade) parts.Add("閃避下一次攻擊");
            return string.Join("、", parts);
        }
    }

    [Serializable]
    internal sealed class BattleEnemy
    {
        public string id, element;
        public int phaseAt;
        public BattleAiRule[] moves;
    }

    [Serializable]
    internal sealed class BattleAiRule
    {
        public string skill;
        public int weight, phase, every, opening;
    }

    internal sealed class BattleEvent
    {
        public string Text, Float, Cue;
        public BattleCombatant Actor, Target;
        public bool Hit, Critical, Recovery;
        public BattleSkill Skill;
    }

    internal sealed class BattleModel
    {
        public const int MaxActivePerSide = 4;
        private readonly List<BattleCombatant> party, enemies;
        private readonly Queue<BattleCombatant> partyReserve = new(), enemyReserve = new();
        private readonly BattleCatalog catalog;
        private readonly Random random;
        private readonly Func<bool> hasMedicine;
        private readonly Func<(string name, int hp, int qi)> useMedicine;
        private readonly List<BattleCombatant> order = new();
        private readonly List<BattleEvent> events = new();
        private readonly int intentSeed;
        private readonly int initialEnemyCount, initialPartyCount;
        private int cursor;
        private readonly GateMorale gate;
        private readonly bool playerDefendsGate;
        private bool leaderFell;
        private readonly Random gateRandom;
        private readonly List<GatePrisoner> gateOutcomes = new();
        public IReadOnlyList<GatePrisoner> GateOutcomes => gateOutcomes;
        public int? DefenderMorale { get; private set; }

        internal static int OpeningMorale(GateMorale kind) => kind switch
        {
            GateMorale.Renowned => 80,
            GateMorale.Bandit => 45,
            GateMorale.Merchant => 30,
            _ => 60
        };

        public int Round { get; private set; }
        public int PartyReserveCount => partyReserve.Count;
        public int EnemyReserveCount => enemyReserve.Count;
        public int AliveEnemyCount => enemies.Count(u => u.Alive);
        public BattleCombatant Actor => Finished ? null : order[cursor];
        public bool Won => !enemies.Any(u => u.Alive) && enemyReserve.Count == 0;
        public bool Finished => Won || (!party.Any(u => u.Alive) && partyReserve.Count == 0);
        public bool NeedsCommand => Actor is { isPlayer: true } actor &&
            !Effects(actor).Any(status => status.skip) && actor.hp > TurnDamage(actor);

        public BattleModel(List<BattleCombatant> party, List<BattleCombatant> enemies, BattleCatalog catalog,
            int seed, Func<bool> hasMedicine, Func<(string name, int hp, int qi)> useMedicine)
        {
            this.party = party;
            this.enemies = enemies;
            initialPartyCount = this.party.Count;
            initialEnemyCount = this.enemies.Count;
            var defender = party.FirstOrDefault(unit => unit.gateMorale != GateMorale.None);
            playerDefendsGate = defender != null;
            gate = defender?.gateMorale ?? enemies.FirstOrDefault(unit => unit.gateMorale != GateMorale.None)?.gateMorale ?? GateMorale.None;
            if (gate != GateMorale.None) DefenderMorale = OpeningMorale(gate);
            while (this.party.Count > MaxActivePerSide)
            {
                partyReserve.Enqueue(this.party[MaxActivePerSide]);
                this.party.RemoveAt(MaxActivePerSide);
            }
            while (this.enemies.Count > MaxActivePerSide)
            {
                enemyReserve.Enqueue(this.enemies[MaxActivePerSide]);
                this.enemies.RemoveAt(MaxActivePerSide);
            }
            this.catalog = catalog;
            this.hasMedicine = hasMedicine;
            this.useMedicine = useMedicine;
            random = new Random(seed);
            gateRandom = new Random(seed ^ 0x32871);
            intentSeed = seed;
            StartRound();
        }

        /// <summary>
        /// The move behind a command id. v1124 C14: the acting fighter's own martial arts replace the generic
        /// 「skill」/「ultimate」 slots (e.g. 回雪劍 for 許雁), so labels, costs and effects follow each character.
        /// </summary>
        private static readonly BattleSkill CoverMove = new()
        {
            id = "cover", label = "援護代擋", qi = 0, power = 0, allyTarget = true, all = false
        };
        private static readonly BattleSkill PartyGuardMove = new()
        {
            id = "party_guard", label = "金剛護陣", qi = 18, power = 0, allyTarget = true, all = true, status = "defend"
        };

        public BattleSkill Skill(string id)
        {
            if (id == "cover") return CoverMove;
            if (id == "party_guard") return PartyGuardMove;
            var actor = Finished || cursor >= order.Count ? null : order[cursor];
            if (actor?.moves != null && actor.moves.TryGetValue(id, out var own) && catalog.Skills.TryGetValue(own, out var move))
                return move;
            return catalog.Skills[id];
        }
        private IEnumerable<BattleStatus> Effects(BattleCombatant unit) =>
            unit.statuses.Keys.Select(id => catalog.Statuses[id]);

        public BattleStatus Status(string id) => catalog.Statuses[id];
        internal BattleStatus MoveStatus(BattleSkill move) =>
            string.IsNullOrEmpty(move.status) ? null : catalog.Statuses.GetValueOrDefault(move.status);

        public IEnumerable<BattleCombatant> RemainingTurns =>
            order.Skip(cursor).Where(unit => unit.Alive);

        internal int EffectiveSpeed(BattleCombatant unit) =>
            unit == null ? 0 : unit.speed + Effects(unit).Sum(s => s.speed);

        internal IEnumerable<BattleCombatant> NextRoundOrder =>
            party.Concat(enemies).Where(u => u.Alive).OrderByDescending(EffectiveSpeed).ThenByDescending(u => u.isPlayer);

        public (BattleSkill move, BattleCombatant target, string unavailable) PreviewIntent(BattleCombatant unit)
        {
            if (TurnDamage(unit) >= unit.hp) return (null, null, "傷勢將發作");
            if (Effects(unit).Any(status => status.skip)) return (null, null, "無法出招");
            if (unit.intent != null)
            {
                if (!unit.intent.all && !unit.intentTarget.Alive)
                    return (unit.intent, unit.intentTarget, "目標已倒下");
                if (unit.intent.qi > 0 && Effects(unit).Any(status => status.seal))
                    return (unit.intent, unit.intentTarget, "已被封招");
                return (unit.intent, unit.intentTarget, null);
            }
            if (Finished) return (null, null, "戰鬥結束");

            int round = RemainingTurns.Contains(unit) ? Round : Round + 1;
            var (move, target) = PlanEnemyMove(unit, round, TurnQi(unit), EnemyPhase(unit));
            return (move, target, null);
        }

        internal string[] KnownMoves => Actor?.knownMoves ?? Array.Empty<string>();

        /// <summary>v1126e #1: true when <paramref name="id"/> is an inner-power strike (內功威力 against 內防).</summary>
        internal bool IsInnerMove(string id) => id != "item" && Actor != null && IsInnerStrike(Actor, Skill(id));

        /// <summary>
        /// v1126e #1: inner-art moves (and enemy 截脈手／黑松崩山) are inner strikes; a plain 普攻 follows the fighter's
        /// stronger figure, so a 內功 master's palm meets 內防 with 內功威力 instead of a weak 外功.
        /// </summary>
        private bool IsInnerStrike(BattleCombatant actor, BattleSkill move) =>
            move.inner || actor.isInstrument || catalog.IsInner(move) ||
            (!AttributeSystem.LegacyV1126d && move.id == "attack" && actor.internalAttack > actor.attack);

        public string Reason(string id, BattleCombatant target)
        {
            if (!NeedsCommand) return "尚未輪到我方";
            var actor = Actor;
            if (id == "item")
                return !hasMedicine() ? "沒有靈藥" :
                    actor.hp == actor.maxHp && actor.qi == actor.maxQi ? "氣血內力已滿" : "";
            if (actor.personalArts && ((id is "skill" or "ultimate") ||
                (id.StartsWith("mv_", StringComparison.Ordinal) && !actor.knownMoves.Contains(id)))) return "未習得";
            var move = Skill(id);
            if (id == "cover")
            {
                if (party.Count(u => u.Alive) <= 1) return "僅單人出戰無須援護";
                if (target == null || target == actor || !target.Alive || !party.Contains(target)) return "請點擊場上一名隊友作為護衛對象";
                return "";
            }
            if (id == "party_guard")
            {
                if (party.Count(u => u.Alive) <= 1) return "僅單人出戰無須護陣";
                if (!actor.hasPartyGuard) return "須根骨 14／防禦天賦或拳槍內功 B 階";
                return TurnQi(actor) < move.qi ? "內力不足" : "";
            }
            if (!move.TargetsAllies && move.power > 0 && (target?.Alive != true || !enemies.Contains(target))) return "沒有目標";
            if ((move.qi > 0 || actor.knownMoves.Contains(id)) && Effects(actor).Any(status => status.seal)) return "已被封招";
            if (TurnQi(actor) < move.qi) return "內力不足";
            if (id == "interrupt" && target.intent == null) return "目標未蓄勢";
            return "";
        }

        public (string id, BattleCombatant target) AutoCommand(BattleCombatant target)
        {
            var threatened = enemies.FirstOrDefault(u => u.Alive && u.intent != null && u.intentRound < Round);
            if (threatened != null && Reason("interrupt", threatened) == "") return ("interrupt", threatened);
            if (threatened != null && (threatened.intent.all || threatened.intentTarget == Actor))
                return ("defend", target);
            if (Actor.hp * 3 < Actor.maxHp && Reason("item", target) == "") return ("item", target);
            var own = KnownMoves.Where(id => Reason(id, target) == "" && Skill(id).power > 0)
                .OrderByDescending(id => Skill(id).power * (Skill(id).all ? enemies.Count(unit => unit.Alive) : 1))
                .FirstOrDefault();
            if (own != null) return (own, target);
            return ("attack", target);
        }

        public IReadOnlyList<BattleEvent> Step(string command, BattleCombatant target)
        {
            events.Clear();
            if (Finished || (NeedsCommand && (command == null || Reason(command, target) != ""))) return events;

            var actor = Actor;
            if (actor.guardTurns > 0)
            {
                actor.guardTurns--;
                if (actor.guardTurns <= 0)
                {
                    actor.guardingTarget = null;
                    actor.guardingAll = false;
                }
            }
            var expiring = actor.statuses.Keys.ToArray();
            int damage = TurnDamage(actor);
            if (damage > 0)
            {
                actor.hp = Math.Max(0, actor.hp - damage);
                Emit($"{actor.name} 受持續傷害 {damage}。", target: actor, floating: $"-{damage}");
            }
            actor.qi = Math.Min(actor.maxQi, TurnQi(actor) + Math.Max(0, actor.qiRegen));

            bool skip = Effects(actor).Any(status => status.skip);
            if (actor.Alive)
            {
                if (skip)
                {
                    actor.intent = null;
                    Emit($"{actor.name} 無法出招！");
                }
                else if (!actor.isPlayer)
                    EnemyTurn(actor);
                else if (command == "item")
                {
                    var medicine = useMedicine();
                    int hp = actor.hp;
                    actor.hp = Math.Min(actor.maxHp, actor.hp + medicine.hp);
                    actor.qi = Math.Min(actor.maxQi, actor.qi + medicine.qi);
                    Emit($"{actor.name} 使用{medicine.name}，氣血 +{actor.hp - hp}。", target: actor,
                        floating: $"+{actor.hp - hp}", cue: "complete", recovery: true);
                }
                else
                    Use(actor, Skill(command), target);
            }

            string refreshed = actor.isPlayer && actor.Alive && !skip && command != null && command != "item"
                && Skill(command).power == 0 ? Skill(command).status : null;
            foreach (var id in expiring)
            {
                if (id == refreshed || !actor.statuses.TryGetValue(id, out int turns)) continue;
                if (turns <= 1) actor.statuses.Remove(id);
                else actor.statuses[id] = turns - 1;
            }

            if (damage > 0 && !actor.Alive && gate != GateMorale.None) ReinforceFallen(actor);

            while (++cursor < order.Count && !order[cursor].Alive) { }
            if (cursor == order.Count && !Finished) StartRound();
            return events;
        }

        private void StartRound()
        {
            Round++;
            cursor = 0;
            order.Clear();
            order.AddRange(party.Concat(enemies).Where(u => u.Alive)
                .OrderByDescending(u => u.speed + Effects(u).Sum(status => status.speed))
                .ThenByDescending(u => u.isPlayer));
        }

        private int TurnQi(BattleCombatant actor) =>
            Math.Clamp(actor.qi + Effects(actor).Sum(status => status.qi), 0, actor.maxQi);

        private int TurnDamage(BattleCombatant actor)
        {
            float rate = Effects(actor).Sum(status => status.dot);
            return rate > 0 ? Math.Max(1, (int)Math.Round(actor.maxHp * rate)) : 0;
        }

        private void EnemyTurn(BattleCombatant actor)
        {
            if (actor.intent != null)
            {
                var move = actor.intent;
                var target = actor.intentTarget;
                actor.intent = null;
                if (!move.all && !target.Alive)
                    Emit($"{actor.name} 的{move.label}失去目標。");
                else if ((move.qi > 0 || actor.knownMoves.Contains(move.id)) && Effects(actor).Any(status => status.seal))
                    Emit($"{actor.name} 被封招，{move.label}無法施展。");
                else
                    Use(actor, move, target);
                return;
            }

            int phase = EnemyPhase(actor);
            if (actor.phase != phase)
            {
                actor.phase = phase;
                Emit($"{actor.name} 轉入第二階段，攻勢更烈！");
            }

            var (skill, victim) = PlanEnemyMove(actor, Round, actor.qi, phase);
            if (skill.telegraph)
            {
                actor.intentRound = Round;
                actor.intent = skill;
                actor.intentTarget = victim;
                Emit($"{actor.name} 蓄勢準備{skill.label}，目標：{(skill.all ? "全體" : victim.name)}！");
            }
            else
                Use(actor, skill, victim);
        }

        private int EnemyPhase(BattleCombatant actor)
        {
            int threshold = catalog.Enemies[actor.enemyProfile].phaseAt;
            // A forecast uses the same phase check as the eventual enemy turn.
            return actor.phase == 1 && threshold > 0 && actor.hp * 100 <= actor.maxHp * threshold
                ? 2 : actor.phase;
        }

        private (BattleSkill move, BattleCombatant target) PlanEnemyMove(
            BattleCombatant actor, int round, int qi, int phase)
        {
            // Keep each enemy's decision roll stable for the round, while eligibility and
            // target preference still use the current state when its turn actually arrives.
            var decision = new Random(unchecked(intentSeed ^ (round * 73856093) ^
                ((enemies.IndexOf(actor) + 1) * 19349663)));
            var profile = catalog.Enemies[actor.enemyProfile];
            bool sealedMoves = Effects(actor).Any(status => status.seal);
            if (actor.personalArts)
            {
                var available = actor.knownMoves.Select(id => catalog.Skills[id])
                    .Where(move => !sealedMoves && move.qi <= qi && move.power > 0)
                    .OrderByDescending(move => move.power).FirstOrDefault();
                return (available ?? catalog.Skills["attack"], party.First(unit => unit.Alive));
            }
            var rules = profile.moves.Where(rule =>
                (rule.phase == 0 || rule.phase == phase) &&
                (rule.every == 0 || round % rule.every == 0) &&
                (rule.opening == 0 || rule.opening == round) &&
                Skill(rule.skill).qi <= qi &&
                (!sealedMoves || Skill(rule.skill).qi == 0)).ToArray();
            var opening = rules.FirstOrDefault(rule => rule.opening == round);
            var moveId = opening?.skill ?? "attack";
            if (opening == null && rules.Length > 0)
            {
                int roll = decision.Next(rules.Sum(rule => rule.weight));
                foreach (var rule in rules)
                {
                    roll -= rule.weight;
                    if (roll >= 0) continue;
                    moveId = rule.skill;
                    break;
                }
            }

            // Stronghold leaders retain authored telegraphs and phase transitions.
            // An ordinary strike can instead use an affordable technique from their own repertoire.
            if (moveId == "attack" && opening == null && !sealedMoves && round % 3 == 0)
            {
                moveId = actor.knownMoves.Select(id => catalog.Skills[id])
                    .FirstOrDefault(move => move.qi <= qi && move.power > 0 && !move.telegraph)?.id ?? moveId;
            }
            var alive = party.Where(u => u.Alive).ToArray();
            var shuffled = alive.OrderBy(_ => decision.Next()).ToArray();
            var wounded = shuffled.Where(u => u.hp * 100 < u.maxHp * 55).OrderBy(u => (double)u.hp / u.maxHp).FirstOrDefault();
            double preference = decision.NextDouble();
            BattleCombatant victim;
            if (wounded != null && preference < 0.35)
                victim = wounded;
            else if (preference < 0.60)
                victim = shuffled[0];
            else if (preference < 0.80)
                victim = shuffled.OrderByDescending(u => u.attack).First();
            else
                victim = shuffled.OrderBy(u => u.outerDefense + u.innerDefense).First();
            return (Skill(moveId), victim);
        }

        // Uses current combatants and the non-critical roll endpoints without consuming RNG.
        internal IEnumerable<BattleCombatant> AllPlayerUnits => party.Concat(partyReserve);
        internal static int ElementCounter(string moveElement, string targetElement) => Counter(moveElement, targetElement);
        internal bool HasEvade(BattleCombatant unit) => unit != null && Effects(unit).Any(s => s.evade);

        internal static (float powerMult, float hitBonus, string label) WeaponAffinity(BattleCombatant actor, BattleSkill move)
        {
            if (actor == null || move == null || move.power <= 0 || move.allyTarget || string.IsNullOrEmpty(actor.weaponKind))
                return (1f, 0f, null);
            string cat = move.category;
            if (string.IsNullOrEmpty(cat)) return (1f, 0f, null);
            if (cat == actor.weaponKind)
                return (1.15f, 0.05f, $"稱手契合（{GearItem.WeaponKindLabel(cat)}威力 +15%・命中 +5%）");
            if (cat == "qinggong")
                return (1.08f, 0f, "隨手御器（輕功威力 +8%）");
            if (cat == "neigong")
                return (1.08f, 0f, "真氣貫兵（內功威力 +8%）");
            return (1f, 0f, null);
        }

        internal string PreviewAffinity(string moveId) =>
            Actor == null || moveId == "item" ? null : WeaponAffinity(Actor, Skill(moveId)).label;

        internal (float hitChance, float critChance, int counter, bool guaranteedEvade) PreviewOdds(string moveId, BattleCombatant target)
        {
            var actor = Actor;
            if (actor == null) return (1f, 0f, 0, false);
            var move = Skill(moveId);
            int counter = Counter(move.element, target?.element);
            float counterHitBonus = counter > 0 ? 0.10f : 0f;
            var aff = WeaponAffinity(actor, move);
            bool evading = HasEvade(target);
            float miss = evading ? 1f : move.telegraph ? 0f
                : Math.Clamp((target?.dodge ?? 0f) - actor.hit - actor.talentHit - counterHitBonus - aff.hitBonus, 0f, 0.75f);
            float crit = Math.Clamp(actor.crit + actor.talentCrit, 0f, 1f);
            return (1f - miss, crit, counter, evading);
        }

        internal (int minDamage, int maxDamage, int healing, int healPerTarget) PreviewMove(string id, BattleCombatant target)
        {
            var actor = Actor;
            if (actor == null) return default;
            var move = Skill(id);
            if (move.heal > 0)
            {
                var allies = (actor.isPlayer ? party : enemies).Where(unit => unit.Alive);
                // Step applies the acting unit's turn damage before Use chooses the heal recipient.
                int HpAtCast(BattleCombatant unit) => unit == actor ? unit.hp - TurnDamage(actor) : unit.hp;
                if (HpAtCast(actor) <= 0) return default;
                var recipients = move.all ? allies : allies.Contains(target) ? new[] { target } :
                    allies.OrderBy(unit => (float)HpAtCast(unit) / Math.Max(1, unit.maxHp)).Take(1);
                int heal = Math.Max(15, (int)Math.Round(move.heal + actor.internalAttack * 0.45f));
                return (0, 0, recipients.Sum(unit => Math.Min(unit.maxHp - HpAtCast(unit), heal)), heal);
            }
            if (move.allyTarget || move.power <= 0 || target?.Alive != true) return default;

            bool inner = IsInnerStrike(actor, move);
            int baseAttack = inner && actor.internalAttack > 0 ? actor.internalAttack : actor.attack;
            if (move.id == "attack") baseAttack += actor.talentBasicAttack;
            float attack = Effects(actor).Aggregate((float)baseAttack, (value, effect) => value * effect.attack);
            var aff = WeaponAffinity(actor, move);
            var targets = move.all ? (actor.isPlayer ? enemies : party).Where(unit => unit.Alive) : new[] { target };
            int min = 0, max = 0;
            foreach (var victim in targets)
            {
                float defense = Effects(victim).Aggregate((float)(inner ? victim.innerDefense : victim.outerDefense),
                    (value, effect) => value * effect.defense);
                int counter = Counter(move.element, victim.element);
                double multiplier = counter > 0 ? 1.25 : counter < 0 ? .8 : 1;
                float reduction = Effects(victim).Aggregate(1f, (value, effect) => value * effect.incoming);
                reduction *= 1 - victim.talentReduction;
                double damage = move.power * aff.powerMult * attack * attack / (attack + defense) * multiplier * reduction;
                min += Math.Max(1, (int)Math.Round(damage * .95));
                max += Math.Max(1, (int)Math.Round(damage * 1.05));
            }
            return (min, max, 0, 0);
        }

        private void Use(BattleCombatant actor, BattleSkill move, BattleCombatant target)
        {
            actor.qi = Math.Clamp(actor.qi - move.qi + move.restoreQi, 0, actor.maxQi);
            if (move.id == "cover")
            {
                actor.guardingTarget = target;
                actor.guardingAll = false;
                actor.guardTurns = 1;
                actor.guardReduction = actor.hasPartyGuard ? 0.45f : 0.35f;
                Emit($"{actor.name} 踏步上前，本回合援護 {target.name}（減傷 {actor.guardReduction:P0}）！",
                    actor, target, "援護就位", cue: "page", skill: move, recovery: true);
                return;
            }
            if (move.id == "party_guard")
            {
                actor.guardingTarget = null;
                actor.guardingAll = true;
                actor.guardTurns = 2;
                actor.guardReduction = 0.45f;
                Apply(actor, "defend");
                Emit($"{actor.name} 施展【金剛護陣】，護衛全體隊友 2 回合！",
                    actor, actor, "金剛護陣", cue: "page", skill: move, recovery: true);
                return;
            }
            if (move.TargetsAllies || move.power == 0)
            {
                var ownSide = (actor.isPlayer ? party : enemies).Where(u => u.Alive).ToArray();
                var recipients = new[] { actor };
                if (move.TargetsAllies)
                    recipients = move.all ? ownSide : new[] { ownSide.Contains(target) ? target :
                        ownSide.OrderBy(u => (float)u.hp / Math.Max(1, u.maxHp)).FirstOrDefault() ?? actor };
                foreach (var ally in recipients)
                {
                    if (move.heal > 0)
                    {
                        int healAmt = Math.Max(15, (int)Math.Round(move.heal + actor.internalAttack * 0.45f));
                        int gained = Math.Min(ally.maxHp - ally.hp, healAmt);
                        ally.hp = Math.Min(ally.maxHp, ally.hp + healAmt);
                        Emit($"{actor.name}・{move.label} → {ally.name} 回復 {gained} 氣血。",
                            actor, ally, $"+{gained} 氣血", cue: "page", skill: move, recovery: true);
                    }
                    if (move.restoreQi > 0 && ally != actor)
                    {
                        ally.qi = Math.Min(ally.maxQi, ally.qi + move.restoreQi);
                        Emit($"{ally.name} 內力回復 +{move.restoreQi}。", actor, ally, $"+{move.restoreQi} 內力", recovery: true);
                    }
                    if (!string.IsNullOrEmpty(move.status))
                        Apply(ally, move.status);
                }
                if (move.heal <= 0)
                {
                    string scope = recipients.Length > 1 ? "全隊" : recipients[0].name;
                    Emit($"{actor.name} 施展{move.label}（{scope}）。", actor, recipients[0], move.label, cue: "page", skill: move, recovery: true);
                }
                return;
            }

            var targets = move.all ? (actor.isPlayer ? enemies : party).Where(u => u.Alive).ToArray()
                : new[] { target };
            // v1126e #1: an inner strike uses 內功威力 and meets 內防; any other strike uses 外功攻擊 and meets 外防.
            bool inner = IsInnerStrike(actor, move);
            int baseAttack = inner && actor.internalAttack > 0 ? actor.internalAttack : actor.attack;
            if (move.id == "attack") baseAttack += actor.talentBasicAttack;
            float attack = Effects(actor).Aggregate((float)baseAttack, (value, effect) => value * effect.attack);
            var aff = WeaponAffinity(actor, move);
            foreach (var rawVictim in targets)
            {
                var victim = rawVictim;
                if (!victim.Alive) continue;
                float coverMult = 1f;
                if (!move.all)
                {
                    var side = victim.isPlayer ? party : enemies;
                    var protector = side.FirstOrDefault(g => g != victim && g.Alive && g.guardTurns > 0 && (g.guardingAll || g.guardingTarget == victim));
                    if (protector != null)
                    {
                        Emit($"◆ {protector.name} 挺身援護，替 {victim.name} 擋下此擊！", protector, protector, "【援護代擋】", cue: "page", recovery: true);
                        coverMult = 1f - protector.guardReduction;
                        victim = protector;
                    }
                }
                int counter = Counter(move.element, victim.element);
                float counterHitBonus = counter > 0 ? 0.10f : 0f;
                var evasion = Effects(victim).FirstOrDefault(status => status.evade);
                if (evasion != null || (!move.telegraph && random.NextDouble() < Math.Clamp(victim.dodge - actor.hit - actor.talentHit - counterHitBonus - aff.hitBonus, 0, .75f)))
                {
                    if (evasion != null) victim.statuses.Remove(evasion.id);
                    Emit($"{victim.name} 閃過了{actor.name}的{move.label}！", actor, victim, "閃避！");
                    continue;
                }

                float defense = Effects(victim).Aggregate((float)(inner ? victim.innerDefense : victim.outerDefense),
                    (value, effect) => value * effect.defense);
                double multiplier = counter > 0 ? 1.25 : counter < 0 ? .8 : 1;
                float reduction = Effects(victim).Aggregate(1f, (value, effect) => value * effect.incoming) * coverMult;
                double roll = random.NextDouble();
                bool critical = roll >= 1 - Math.Clamp(actor.crit + actor.talentCrit, 0, 1);
                reduction *= 1 - victim.talentReduction;
                int amount = Math.Max(1, (int)Math.Round(move.power * aff.powerMult * attack * attack / (attack + defense) *
                    multiplier * reduction * (.95 + roll * .1) * (critical ? (1.5 + actor.talentCritDmg) : 1)));
                victim.hp = Math.Max(0, victim.hp - amount);
                string element = counter > 0 ? " 剋制！" : counter < 0 ? " 被剋" : "";
                string damageType = critical ? "暴擊" : "傷害";
                Emit($"{actor.name}・{move.label} → {victim.name} {amount} {damageType}。{element}",
                    actor, victim, $"-{amount}{element}", hit: true, skill: move, critical: critical);
                if (!victim.Alive)
                {
                    victim.intent = null;
                    ReinforceFallen(victim);
                    continue;
                }
                if (move.id == "interrupt" && victim.intent != null)
                {
                    Emit($"{victim.name} 的{victim.intent.label}被打斷！");
                    victim.intent = null;
                }
                Apply(victim, move.status);
            }
        }

        private void ReinforceFallen(BattleCombatant fallen)
        {
            bool killed = false;
            if (!fallen.isPlayer && fallen.gateIdentity is GatePrisoner person)
            {
                var origin = GameState.FindFaction(person.faction);
                var kind = origin == null ? gate : GameState.GateMoraleFor(origin);
                killed = gateRandom.NextDouble() < GameState.GateDeathChance(kind, fallen.gateRank);
                person.disposition = killed ? "dead" : "captured";
                gateOutcomes.Add(person);
            }
            if (DefenderMorale.HasValue && fallen.isPlayer == playerDefendsGate)
                OnGateDefenderFell(fallen, killed);
            var active = fallen.isPlayer ? party : enemies;
            var reserve = fallen.isPlayer ? partyReserve : enemyReserve;
            ReplaceSlot(fallen, active, reserve);
        }

        private void ReplaceSlot(BattleCombatant fallen, List<BattleCombatant> active, Queue<BattleCombatant> reserve)
        {
            if (reserve.Count == 0) return;
            int idx = active.IndexOf(fallen);
            if (idx < 0) return;
            var next = reserve.Dequeue();
            active[idx] = next;
            if (!order.Contains(next)) order.Add(next);
            if (next.guest)
            {
                // v1129 S2C 守方優勢 3: a borrowed fighter switching in is not yet in step with the line — half 內力.
                next.qi /= 2;
                Emit($"◆ {next.name}倉促補位，與陣中尚未呼應（內力減半）。", next, next, "倉促補位", recovery: true);
                return;
            }
            if (!next.guest && next.gateRank == 2)
            {
                Emit($"★ 主將親臨！{next.name} 提兵壓陣上場（尚餘候補 {reserve.Count} 人）！", next, next, "主將壓陣！", recovery: true);
                return;
            }
            Emit($"◆ 援軍補位！{next.name} 躍入戰陣接戰（尚餘候補 {reserve.Count} 人）！", next, next, "援軍上陣！", recovery: true);
        }

        private void OnGateDefenderFell(BattleCombatant fallen, bool killed)
        {
            int loss = fallen.gateRank switch { 2 => killed ? 50 : 35, 1 => killed ? 22 : 15, _ => 5 };
            int morale = Math.Max(0, DefenderMorale.Value - loss);
            DefenderMorale = morale;
            leaderFell |= fallen.gateRank == 2;
            Emit($"◆ {fallen.name}倒地，守山陣中旌旗一晃（士氣 −{loss}）。", target: fallen);
            int threshold = gate switch
            {
                GateMorale.Renowned => 5,
                GateMorale.Bandit => 20,
                GateMorale.Merchant => 15,
                _ => 10
            };
            if (morale > threshold) return;

            var defenders = playerDefendsGate ? party : enemies;
            var reserves = playerDefendsGate ? partyReserve : enemyReserve;
            int remaining = defenders.Count(u => u.Alive) + reserves.Count;
            int initial = playerDefendsGate ? initialPartyCount : initialEnemyCount;
            if (!leaderFell && remaining * 3 > initial) return;

            bool surrender = gate == GateMorale.Merchant && leaderFell;
            bool rout = leaderFell && gate != GateMorale.Renowned && morale == 0;
            bool CanLeave(BattleCombatant unit) => (rout && (surrender || unit.gateRank < 2))
                || (unit.gateRank == 0 && (gate != GateMorale.Renowned || unit.hp * 3 <= unit.maxHp));

            var waiting = reserves.ToArray();
            reserves.Clear();
            foreach (var unit in waiting.Where(unit => !CanLeave(unit))) reserves.Enqueue(unit);
            var fleeing = defenders.Where(unit => unit.Alive && CanLeave(unit)).ToArray();
            foreach (var unit in fleeing)
            {
                unit.hp = 0;
                unit.intent = null;
                // Detached units never go through the defeat or prisoner path.
                ReplaceSlot(unit, defenders, reserves);
            }
            if (fleeing.Length + waiting.Count(CanLeave) > 0)
                Emit(surrender ? "◆ 守門眾人把兵刃擱在石階上：「掌門既倒，我等願降！」"
                    : "◆ 陣腳已亂，幾道人影棄旗翻過山脊，再也不曾回頭。");
        }

        private void Apply(BattleCombatant target, string id)
        {
            if (!string.IsNullOrEmpty(id) && catalog.Statuses.TryGetValue(id, out var st))
                target.statuses[id] = st.turns;
        }

        private static int Counter(string attack, string defense)
        {
            const string cycle = "金木土水火";
            if (string.IsNullOrEmpty(attack) || string.IsNullOrEmpty(defense)) return 0;
            int a = cycle.IndexOf(attack, StringComparison.Ordinal);
            int d = cycle.IndexOf(defense, StringComparison.Ordinal);
            if (a < 0 || d < 0) return 0;
            return (a + 1) % 5 == d ? 1 : (d + 1) % 5 == a ? -1 : 0;
        }

        private void Emit(string text, BattleCombatant actor = null, BattleCombatant target = null,
            string floating = null, string cue = null, bool hit = false, BattleSkill skill = null,
            bool critical = false, bool recovery = false) =>
            events.Add(new BattleEvent
            {
                Text = text, Actor = actor, Target = target, Float = floating, Cue = cue,
                Hit = hit, Skill = skill, Critical = critical, Recovery = recovery
            });
    }
}
