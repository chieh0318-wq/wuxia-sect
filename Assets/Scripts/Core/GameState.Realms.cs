using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    // ---- realms.json (v1124 C15 / C16) ---------------------------------------------------------------

    [Serializable] internal sealed class RealmScene { public string id, fallback, caption; public bool paintedCast; }

    [Serializable] internal sealed class RealmSpeaker { public string name, subtitle, portrait, gender, standee; }

    [Serializable] internal sealed class RealmLine { public string speaker, text; }

    /// <summary>A battle that a realm choice or a treasure guardian can start (built into a <see cref="BattleRequest"/>).</summary>
    [Serializable] internal sealed class RealmBattle
    {
        public string lead, portrait, standee, gender, rank, escortRank, line;
        public string[] minions;
        public int count = 3;
        public float difficulty = 1;
        public bool boss;
    }

    /// <summary>One answer in a road encounter: an attribute check, a battle, or a plain choice.</summary>
    [Serializable] internal sealed class RoadChoice
    {
        public string label, type, attr, text, success, failure;
        public Cost cost;
        public RealmBattle battle;
        public GameEffect[] successEffects, failureEffects;
    }

    [Serializable] internal sealed class RoadEvent
    {
        public string id, title, scene;
        public int weight = 10;
        public RealmSpeaker speaker;
        public RealmLine[] lines;
        public RoadChoice[] choices;
    }

    [Serializable] internal sealed class TreasureGuardian
    {
        public string name, subtitle, portrait, standee, gender, win, lose, rank, escortRank, line;
        public string[] minions;
        public int count = 2;
        public float difficulty = 1.3f;
        public bool boss = true;
        public RealmLine[] lines;
    }

    /// <summary>A fixed, one-time 寶物秘境 on the world map (C16).</summary>
    [Serializable] internal sealed class TreasureSite
    {
        public string id, name, node, kind, treasureType, treasure, scene, intro;
        public float dx = 24, dy = -30;
        public RealmStage[] stages;
        public TreasureGuardian guardian;
        public GameEffect[] rewards;
        internal bool Guarded => kind == "guarded" && guardian != null;
        internal string KindLabel => Guarded ? "高手鎮守" : "探索";
        internal string TypeLabel => treasureType switch
        {
            "manual" => "秘笈", "weapon" => "神兵", "pill" => "丹藥", "chance" => "突破機緣", _ => "寶物"
        };
        internal string TypeIcon => treasureType switch
        {
            "manual" => "item_manual_sword", "weapon" => "item_sword", "pill" => "item_pill_hp", "chance" => "item_manual_qi",
            _ => "item_trinket"
        };
    }

    [Serializable] internal sealed class RealmCatalog
    {
        public RealmScene[] scenes;
        public RoadEvent[] roadEvents;
        public TreasureSite[] treasures;
    }

    internal static class RealmContent
    {
        private static RealmCatalog data;
        internal static RealmCatalog Data => data ??= Normalize(M2Data.Load<RealmCatalog>("realms"));

        private static RealmCatalog Normalize(RealmCatalog catalog)
        {
            catalog.scenes ??= Array.Empty<RealmScene>();
            catalog.roadEvents = (catalog.roadEvents ?? Array.Empty<RoadEvent>())
                .Where(entry => entry != null && entry.choices is { Length: > 0 }).ToArray();
            foreach (var road in catalog.roadEvents)
                if (T48ManualSources.IsBookstall(road.id)) road.weight = T48ManualSources.BookstallWeight;
            catalog.treasures = (catalog.treasures ?? Array.Empty<TreasureSite>())
                .Where(entry => entry != null && !string.IsNullOrEmpty(entry.id)).ToArray();
            foreach (var site in catalog.treasures)
            {
                site.stages ??= Array.Empty<RealmStage>();
                site.rewards ??= Array.Empty<GameEffect>();
            }
            return catalog;
        }

        internal static RealmScene Scene(string id) =>
            Data.scenes.FirstOrDefault(scene => scene.id == id) ?? new RealmScene { id = id, fallback = "Story/cg_ruins" };

        /// <summary>Background for a scene: the painted Resources/Realms/&lt;id&gt; when present, else the stand-in.</summary>
        internal static Texture2D Background(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            var scene = Scene(id);
            return Resources.Load<Texture2D>("Realms/" + id) ??
                (string.IsNullOrEmpty(scene.fallback) ? null : Resources.Load<Texture2D>(scene.fallback));
        }

        internal static TreasureSite Treasure(string id) => Data.treasures.FirstOrDefault(site => site.id == id);

        internal static RoadEvent PickRoadEvent()
        {
            var pool = Data.roadEvents;
            if (pool.Length == 0) return null;
            int total = pool.Sum(entry => Mathf.Max(1, entry.weight));
            int roll = UnityEngine.Random.Range(0, total);
            foreach (var entry in pool)
            {
                roll -= Mathf.Max(1, entry.weight);
                if (roll < 0) return entry;
            }
            return pool[0];
        }

        /// <summary>The battle request a realm fight starts: named lead and escorts, optional beast standee.</summary>
        internal static BattleRequest Battle(RealmBattle fight, BattleGround ground) => new()
        {
            encounter = fight.boss ? BattleEncounter.Boss : BattleEncounter.Normal,
            ground = ground,
            enemyLeadName = fight.lead,
            enemyLeadPortrait = string.IsNullOrEmpty(fight.portrait) ? "npc_am01" : fight.portrait,
            enemyLeadStandee = fight.standee, enemyLeadGender = fight.gender,
            leadAsStandee = string.IsNullOrEmpty(fight.standee),
            minionNames = fight.minions,
            enemyCount = Mathf.Clamp(fight.count, 1, 4),
            fighterRank = fight.rank, fighterLine = fight.line, escortRank = fight.escortRank,
            difficulty = fight.difficulty
        };

        internal static BattleRequest Battle(TreasureGuardian guardian) => Battle(new RealmBattle
        {
            lead = guardian.name, portrait = guardian.portrait, standee = guardian.standee, gender = guardian.gender, minions = guardian.minions,
            rank = guardian.rank, escortRank = guardian.escortRank, line = guardian.line,
            count = guardian.count, difficulty = guardian.difficulty, boss = guardian.boss
        }, BattleGround.MountainGate);
    }

    /// <summary>An in-progress visit to a fixed treasure realm.</summary>
    internal sealed class TreasureRun
    {
        public TreasureSite site;
        public int stage, score;
        public readonly List<string> log = new();
    }

    public sealed partial class GameState
    {
        // ---- Treasure realms (C16) ------------------------------------------------------------------

        private static string TreasureFlag(string id) => "treasure_" + id;
        private static string T50bTreasureFlag(string id) => "t50b_manuals_" + id;

        internal bool TreasureClaimed(string id) => ValueOf(Story.flags ?? Array.Empty<StoryValue>(), TreasureFlag(id)) > 0;

        internal int TreasuresClaimed => RealmContent.Data.treasures.Count(site => TreasureClaimed(site.id));

        private static string TreasureScoutFlag(string id) => "treasure_scout_" + id;

        internal bool TreasureDiscovered(string id) => TreasureClaimed(id) ||
            ValueOf(Story.flags ?? Array.Empty<StoryValue>(), TreasureScoutFlag(id)) > 0;

        internal string TreasureAccessBlock(TreasureSite site)
        {
            if (site == null) return "此處沒有秘境。";
            if (HoldsNode(site.node)) return null;
            var mapData = WorldMapData.Load();
            if (!mapData.Nodes.TryGetValue(site.node ?? "", out var node)) return null;
            var owner = FactionControllers(node).FirstOrDefault();
            if (owner != null)
            {
                if (HasTie(owner.id, Diplomacy.Alliance) || Patron?.id == owner.id) return null;
                return $"須先佔領{node.Label}，或與{owner.Label}結盟，方可探索取寶。";
            }
            bool near = mapData.Connections(node).Any(r =>
            {
                string adjId = r.Other(node.id);
                if (HoldsNode(adjId)) return true;
                if (!mapData.Nodes.TryGetValue(adjId, out var adjNode)) return false;
                var adjOwner = FactionControllers(adjNode).FirstOrDefault();
                return adjOwner != null && (HasTie(adjOwner.id, Diplomacy.Alliance) || Patron?.id == adjOwner.id);
            });
            return near ? null : $"須先佔領鄰近據點（或與鄰近勢力結盟），方可深入探索{node.Label}。";
        }

        internal string TreasureScoutBlock(TreasureSite site)
        {
            if (site == null) return "此處沒有秘境。";
            if (TreasureClaimed(site.id)) return "秘寶已經取走。";
            if (AiTreasureHolder(site.id) is MapFaction holder)
                return $"秘寶已被{holder.Label}捷足先登（可攻佔其總壇奪回，或交好後於外交「秘笈交換」換取）。";
            if (TreasureDiscovered(site.id)) return "此處秘境已探明。";
            if (TreasureAccessBlock(site) is string accessBlock) return accessBlock;
            if (ActionPoints < 1) return "探索秘境需要 1 點行動力。";
            return null;
        }

        internal string ScoutTreasure(TreasureSite site)
        {
            if (TreasureScoutBlock(site) is string blocked) return blocked;
            if (!TrySpendAp(1, "scout_treasure:" + site.id)) return "行動力不足。";
            SetValue(ref Story.flags, TreasureScoutFlag(site.id), 1, false);
            string guard = site.Guarded && site.guardian != null
                ? $"由 {site.guardian.name}【{site.guardian.rank ?? "?"} 級】鎮守"
                : "內設機關考驗";
            return $"探明【{site.name}】：{guard}，藏有秘寶「{site.treasure}」。";
        }

        /// <summary>Why the party cannot enter a treasure realm right now, or null when it can (1 AP).</summary>
        internal string TreasureBlock(TreasureSite site, string[] party = null)
        {
            if (site == null) return "此處沒有秘境。";
            if (TreasureClaimed(site.id)) return "秘寶已經取走。";
            if (AiTreasureHolder(site.id) is MapFaction holder)
                return $"秘寶已被{holder.Label}捷足先登（可攻佔其總壇奪回，或交好後於外交「秘笈交換」換取）。";
            if (TreasureAccessBlock(site) is string accessBlock) return accessBlock;
            if (!TreasureDiscovered(site.id)) return "尚未探索此處秘境，請先點擊「探索秘境」查明（行動力 1）。";
            if (party != null && party.Any(id => PersonNode(id) is not string origin ||
                (origin != site.node && WorldMapData.Load().Route(origin, site.node) == null))) return "沒有可通的道路。";
            if (ActionPoints < 1) return "行動力不足（需 1 點）。";
            if (Protagonist.injury >= 6) return "主角傷勢太重，先回山養傷。";
            return null;
        }

        /// <summary>Scene check odds for a treasure-realm floor (same curve as the random secret realms).</summary>
        internal float TreasureChance(RealmChoice choice, int stage, string worker = HeroId, IEnumerable<string> party = null) =>
            SecretRealms.Chance(this, choice, stage, worker, party: party);

        internal bool ResolveTreasureStage(TreasureRun run, RealmChoice choice, string worker = HeroId,
            IEnumerable<string> party = null, float? checkRoll = null, float? injuryRoll = null)
        {
            bool success = (checkRoll ?? UnityEngine.Random.value) < TreasureChance(choice, run.stage, worker, party);
            if (success) run.score++;
            run.log.Add($"{choice.label}（{SecretRealms.AttrName(choice.attr)}）{(success ? "成功" : "失手")}：" +
                ExpeditionText(success ? choice.success : choice.failure, worker) +
                (success ? "" : "　" + RollExpeditionFloorInjuries(worker, party, injuryRoll)));
            run.stage++;
            return success;
        }

        /// <summary>Marks the site taken and grants its rewards; returns the reward lines.</summary>
        internal List<string> ClaimTreasure(TreasureSite site, string worker = HeroId, IEnumerable<string> party = null,
            Func<string, float> attributeRoll = null)
        {
            var lines = GrantRealmRewards(site.rewards, worker, party, attributeRoll: attributeRoll);
            SetValue(ref Story.flags, TreasureFlag(site.id), 1, false);
            if (site.rewards?.Any(effect => effect.key == "art" && effect.retroactiveManual) == true)
                SetValue(ref Story.flags, T50bTreasureFlag(site.id), 1, false);
            Story.realmsCleared++;
            return lines;
        }

        internal void MigrateT50bTreasureManuals()
        {
            foreach (var site in RealmContent.Data.treasures)
            {
                string flag = T50bTreasureFlag(site.id);
                if (!TreasureClaimed(site.id) || RouteFlag(flag) > 0) continue;
                var manuals = site.rewards.Where(effect => effect.key == "art" && effect.retroactiveManual).ToArray();
                if (manuals.Length == 0) continue;
                foreach (var manual in manuals.Where(effect => !SectObtainedManual(effect.@ref)))
                    pendingArtNotices.Add($"秘境補發（{site.name}）：{StoreRealmManual(manual.@ref)}");
                SetValue(ref Story.flags, flag, 1, false);
            }
        }

        // ---- Road encounters (C15 山道巡訪) ------------------------------------------------------------

        internal string RoadChoiceBlock(RoadChoice choice) =>
            choice.cost != null && !CanPay(choice.cost) ? "銀兩或糧食不足" : null;

        /// <summary>Odds of a check choice (attribute based, like a first-floor realm check).</summary>
        internal float RoadChance(RoadChoice choice, string worker = HeroId, IEnumerable<string> party = null) =>
            SecretRealms.Chance(this, new RealmChoice { attr = choice.attr }, 0, worker, party: party);

        /// <summary>The 「影響」 line for a road choice: costs, success effects and (for checks / fights) the failure.</summary>
        internal string RoadImpact(RoadChoice choice, string worker = HeroId, IEnumerable<string> party = null)
        {
            var parts = new List<string>();
            if (choice.cost != null && (choice.cost.silver > 0 || choice.cost.food > 0))
                parts.Add("花費 " + string.Join("、", new[]
                {
                    choice.cost.silver > 0 ? $"銀兩 {choice.cost.silver}" : null, choice.cost.food > 0 ? $"糧食 {choice.cost.food}" : null
                }.Where(text => text != null)));
            string win = EffectText.DescribeExpedition(choice.successEffects, this, worker, party);
            string lose = choice.type == "battle"
                ? string.Join("、", new[] { ExpeditionInjuryPreview(BattleLossSeverity(choice), worker, party),
                    EffectText.DescribeExpedition(WithoutInjury(choice.failureEffects), this, worker, party) }.Where(text => text.Length > 0))
                : EffectText.DescribeExpedition(choice.failureEffects, this, worker, party);
            if (choice.type == "plain")
                parts.Add(win.Length > 0 ? win : "劇情：無數值變化");
            else
            {
                parts.Add((choice.type == "battle" ? "勝：" : "成：") + (win.Length > 0 ? win : "無"));
                parts.Add((choice.type == "battle" ? "敗：" : "敗：") + (lose.Length > 0 ? lose : "無"));
            }
            return string.Join("　", parts);
        }

        /// <summary>Applies a road outcome (cost already paid) and returns the reward lines.</summary>
        internal List<string> ResolveRoad(RoadChoice choice, bool success, string worker = HeroId,
            IEnumerable<string> party = null, float? injuryRoll = null, float? softenRoll = null)
        {
            var effects = success ? choice.successEffects : choice.failureEffects;
            if (success || choice.type != "battle")
                return GrantRealmRewards(effects, worker, party, injuryRoll: injuryRoll, softenRoll: softenRoll);
            var lines = GrantRealmRewards(WithoutInjury(effects), worker, party);
            lines.Add(SettleExpeditionBattleLoss(worker, party, BattleLossSeverity(choice), injuryRoll, softenRoll));
            return lines;
        }

        private static IEnumerable<GameEffect> WithoutInjury(IEnumerable<GameEffect> effects) =>
            (effects ?? Array.Empty<GameEffect>()).Where(effect => effect?.key != "injury");

        private static int BattleLossSeverity(RoadChoice choice) => Mathf.Max(1, Mathf.RoundToInt(
            choice.failureEffects?.FirstOrDefault(effect => effect?.key == "injury")?.value ?? 1));

        internal string SettleExpeditionBattleLoss(string worker, IEnumerable<string> party, int amount = 1,
            float? injuryRoll = null, float? softenRoll = null) =>
            RollExpeditionInjuries(amount, worker, party, injuryRoll, softenRoll);

        internal const int OutingCapXp = 120, OutingRankXp = 150;
        internal const float CompanionAttributeChance = .50f;

        internal static float ExpeditionStudyExperience(GameEffect effect) => effect.key == "progress"
            ? (effect.value <= 5f ? effect.value * BalanceV1126c.Martial.drillProgress : effect.value)
            : Mathf.RoundToInt(effect.value) * OutingRankXp;

        private static float ExpeditionInjuryChance(int count) => Mathf.Clamp(1f / count, .35f, 1f);

        internal string ExpeditionInjuryPreview(int amount, string worker, IEnumerable<string> party)
        {
            int count = RealmPartyMembers(party, worker).Length;
            string degree = amount >= 2 ? "可能重傷" : "輕傷";
            return count == 1 ? $"單人必傷（{degree}）"
                : $"隊員各 {ExpeditionInjuryChance(count) * 100:0}% 受傷（{degree}）";
        }

        internal string RollExpeditionFloorInjuries(string worker, IEnumerable<string> party, float? injuryRoll) =>
            RollExpeditionInjuries(1, worker, party, injuryRoll);

        private string RollExpeditionInjuries(int amount, string worker, IEnumerable<string> party,
            float? injuryRoll, float? softenRoll = null)
        {
            var members = RealmPartyMembers(party, worker);
            float chance = ExpeditionInjuryChance(members.Length);
            var results = new List<string>();
            foreach (string id in members)
            {
                if (chance < 1 && (injuryRoll ?? UnityEngine.Random.value) >= chance)
                {
                    results.Add($"{SparName(id)}幸未受傷");
                    continue;
                }
                int wound = amount;
                if (amount >= 2 && (softenRoll ?? UnityEngine.Random.value) <
                    AttributeSystem.GraveToLight(AssignmentSystem.Attribute(this, id, "luk")))
                    wound = 1;
                int before = id == HeroId ? Protagonist.injury : Disciples.Find(member => member.id == id).injury;
                int after = Mathf.Clamp(before + wound, 0, 9);
                if (id == HeroId) Protagonist.injury = after;
                else Disciples.Find(member => member.id == id).injury = after;
                results.Add(after > before ? $"{SparName(id)}{(wound >= 2 ? "重傷" : "輕傷")}（傷勢 +{after - before}）"
                    : $"{SparName(id)}傷勢已達上限");
            }
            return string.Join("、", results) + "。";
        }

        /// <summary>Applies outing rewards and returns recipient-specific result lines.</summary>
        internal List<string> GrantRealmRewards(IEnumerable<GameEffect> effects, string worker = HeroId,
            IEnumerable<string> party = null, Func<string, float> attributeRoll = null, float? injuryRoll = null,
            float? softenRoll = null)
        {
            var lines = new List<string>();
            var members = RealmPartyMembers(party, worker);
            var manuals = members.ToDictionary(id => id, id => CurrentStudy(id, out _));
            foreach (var effect in effects ?? Array.Empty<GameEffect>())
            {
                if (effect == null) continue;
                int amount = Mathf.RoundToInt(effect.value);
                if (effect.key == "cap")
                {
                    lines.AddRange(OutingCapRewards(amount * OutingCapXp, worker, members));
                    continue;
                }
                if (effect.key is "progress" or "rank" or "lineRank")
                {
                    float total = ExpeditionStudyExperience(effect);
                    foreach (string id in members)
                        lines.Add(GrantRealmStudy(manuals[id], total / members.Length, id,
                            applyStudyMultiplier: effect.key == "progress" || members.Length > 1));
                    continue;
                }
                if (effect.key == "injury" && amount > 0)
                {
                    lines.Add(RollExpeditionInjuries(amount, worker, members, injuryRoll, softenRoll));
                    continue;
                }
                int attribute = AttributeSystem.Index(effect.key);
                if (attribute >= 0)
                {
                    foreach (string id in members)
                    {
                        if (id != worker && (attributeRoll?.Invoke(id) ?? UnityEngine.Random.value) >= CompanionAttributeChance)
                            continue;
                        AddAttributeReward(id, attribute, amount);
                        lines.Add($"{SparName(id)}・{EffectText.Describe(effect, this)}");
                    }
                    continue;
                }
                string text = effect.key switch
                {
                    "art" => StoreOrConvertManual(effect.@ref, worker, members), // v1129 T48/T49: duplicates → party XP, split
                    "gear" => StoreInventoryGear(MakeGear(effect.@ref, amount)),
                    _ => EffectText.Describe(effect, this)
                };
                if (effect.key is not ("gear" or "art"))
                    ApplyEffects(new[] { effect }, worker);
                if (!string.IsNullOrEmpty(text)) lines.Add(text);
            }
            return lines;
        }

        internal IEnumerable<string> OutingCapRewards(int total, string worker,
            string[] members, bool preview = false)
        {
            foreach (string id in members)
            {
                int share = OutingShare(total, worker, members, id);
                var line = RewardLine("martial", id);
                string category = line == null ? "" : EffectText.LineName(line.id);
                if (preview)
                {
                    yield return $"{SparName(id)}・主修{category}上限經驗 +{share}";
                    continue;
                }
                string ceiling = OutingCeiling(id);
                string oldCap = line?.cap;
                string oldRank = line?.rank;
                float gained = line == null ? 0 : share - RankSystem.AddCapProgress(line, share, RankSystem.Index(ceiling));
                string cap = line?.cap != oldCap ? $"（上限升至 {line.cap}）" : "";
                string burst = line != null && line.rank != oldRank ? $"（厚積薄發，逕升至 {line.rank} 階！）" : "";
                string unused = gained < share ? $"（可用 {gained:0.##}）" : "";
                yield return $"{SparName(id)}・主修{category}上限經驗 +{share}{unused}{cap}{burst}。";
            }
        }

        /// <summary>
        /// The outing split (OutingCapRewards, reused by v1129 T49 duplicate manuals): every member gets total / n
        /// (integer division) and the remainder goes to the worker, or to the first member when the worker is not in the party.
        /// </summary>
        internal static int OutingShare(int total, string worker, string[] members, string id)
        {
            string remainderRecipient = members.Contains(worker) ? worker : members[0];
            return total / members.Length + (id == remainderRecipient ? total % members.Length : 0);
        }

        /// <summary>Per-member ceiling for outing 潛力 XP: the protagonist up to SS, disciples up to the creation cap A+.</summary>
        internal static string OutingCeiling(string id) => id == HeroId ? RankSystem.NormalMaxCap : RankSystem.CreationMaxCap;

        internal string[] RealmPartyMembers(IEnumerable<string> party, string worker)
        {
            var members = party?.Where(id => !string.IsNullOrEmpty(id) &&
                (id == HeroId || Disciples.Exists(member => member?.id == id))).Distinct().ToArray();
            return members is { Length: > 0 } ? members : new[] { worker };
        }

        internal float RealmPartyLuck(IEnumerable<string> party, string worker) =>
            (float)RealmPartyMembers(party, worker).Average(id => AssignmentSystem.Attribute(this, id, "luk"));

        internal string GrantRealmStudy(MartialArt art, float share, string worker, bool applyStudyMultiplier,
            bool preview = false)
        {
            string name = SparName(worker);
            if (art == null) return $"{name}・未在修練秘笈";
            float experience = share * (worker == HeroId && applyStudyMultiplier ? StudyMultiplier(art.category) : 1f);
            var option = SkillMastery.Find(art.id);
            SkillProgress skill = null;
            if (option != null)
            {
                if (worker == HeroId)
                {
                    var levels = Protagonist.skillLevels;
                    if (levels == null || levels.Length == 0)
                    {
                        levels = SkillMastery.InitCreationLevels(Protagonist.skills);
                        if (!preview) Protagonist.skillLevels = levels;
                    }
                    skill = levels.FirstOrDefault(entry => entry?.id == art.id);
                }
                else
                {
                    skill = MemberSkillLevels(worker).FirstOrDefault(entry => entry?.id == art.id);
                }
            }
            string notice = "";
            if (!preview && experience > 0f)
            {
                AddManualExperience(worker, art, experience);
                var line = MemberLines(worker).FirstOrDefault(l => l?.id == art.category);
                if (line != null) PracticeMartialLine(worker, line, experience);
                notice = AdvanceSkillLevel(skill, option, experience, worker);
            }
            string level = skill == null ? "" : $"（第 {skill.level}／{SkillMastery.MaxLevel} 級）";
            return $"{name}・《{art.name}》經驗 +{experience:0.##}{level}" +
                (notice.Length == 0 ? "" : "　" + notice);
        }

        internal SkillLine RewardLine(string id, string worker)
        {
            var lines = MemberLines(worker);
            return id == "martial" ? RankSystem.Major(lines, worker == HeroId ? Protagonist.major : null)
                : Array.Find(lines ?? Array.Empty<SkillLine>(), entry => entry.id == id);
        }

        /// <summary>Add progress to the recipient's martial line, respecting its cap.</summary>
        internal void StudyLine(string id, float amount, string worker = HeroId)
        {
            var line = RewardLine(string.IsNullOrEmpty(id) ? "martial" : id, worker);
            TrainLine(line, amount * (worker == HeroId && line != null ? StudyMultiplier(line.id) : 1));
        }

        internal float StudyEffectProgress(string id, float amount, string worker = HeroId)
        {
            var line = RewardLine(string.IsNullOrEmpty(id) ? "martial" : id, worker);
            return CanAdvance(line) ? ProgressFor(line, amount * (worker == HeroId ? StudyMultiplier(line.id) : 1)) : 0;
        }

        private static readonly System.Text.RegularExpressions.Regex ExpeditionPronoun =
            new("你(?!們|祖師|師父|師傅|師門|門派|掌門|師尊|師祖|門中|門下|家祖師|的(?:祖師|師父|師傅|師門|門派|掌門|師尊|師祖))");

        internal string ExpeditionText(string text, string worker) => text == null || worker == HeroId
            ? text : ExpeditionPronoun.Replace(text, _ => SparName(worker));
    }
}
