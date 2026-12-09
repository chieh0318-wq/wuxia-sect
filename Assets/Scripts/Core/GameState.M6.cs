using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    [Serializable]
    public sealed class ResearchPb
    {
        public string techId, workerId, line;
        public int xunLeft, totalXun, silverPaid;
    }

    public sealed partial class StoryProgress
    {
        public ResearchPb researchPb;
    }

    /// <summary>One research node of the Sutra Pavilion tech tree (four branches, four tiers each).</summary>
    internal sealed class TechNode
    {
        public string id, branch, name, effect, requires;
        public int tier, silver, ap, minReputation, minScale, durationXun;
        /// <summary>v1126d: protagonist major martial grade required (RankSystem tier index; 0 = no gate).</summary>
        public int minHeroTier;
        /// <summary>Effect magnitudes from balance_v1126c.json (see <see cref="GameState.TechEffectText"/>).</summary>
        public float value, value2, value3;
    }

    /// <summary>
    /// M6 systems on the save-backed state: the 藏經閣 tech tree (flags <c>tech_&lt;id&gt;</c>), protagonist gear and the
    /// sect armoury, the kitchen / smithy / teahouse / council actions, and taking outlaw strongholds on the world map.
    /// </summary>
    public sealed partial class GameState
    {
        internal static readonly (string id, string name, string motto)[] TechBranches =
        {
            ("sword", "【劍宗一脈】", "崤山劍門立派之本"),
            ("outer", "【外功百兵】", "拳掌刀槍暗器"),
            ("inner", "【內功輕功】", "吐納周天、琴韻音律、提縱騰挪"),
            ("craft", "【百工經世】", "醫藥鍛造營造經商")
        };

        /// <summary>
        /// v1126c PA3: names and branch/tier are fixed here; cost, gates and effect magnitudes come from
        /// balance_v1126c.json (techTree) — the defaults below mirror that file. The effect text is generated from the
        /// same numbers that <see cref="Research"/>, <see cref="TechStats"/> and <see cref="M6MonthIncome"/> apply.
        /// Args: id, branch, tier, name, silver, ap, minReputation, minScale, value, value2, value3.
        /// </summary>
        internal static readonly TechNode[] TechTree =
        {
            Node("sword1", "sword", 1, "崤山入門劍訣", 30, 1, 0, 0, 5, 3),
            Node("sword2", "sword", 2, "太白流雲劍譜", 90, 1, 40, 0, 6, 2),
            Node("sword3", "sword", 3, "兩儀化形劍陣", 200, 2, 110, 1, 6, 2),
            Node("sword4", "sword", 4, "崤山劍經全本", 420, 2, 260, 1, 10),
            Node("outer1", "outer", 1, "開碑拳譜精要", 30, 1, 0, 0, 5, 10),
            Node("outer2", "outer", 2, "邊軍破陣刀槍", 90, 1, 40, 0, 6),
            Node("outer3", "outer", 3, "八方風雨暗器錄", 180, 2, 110, 1, 3, 1),
            Node("outer4", "outer", 4, "萬兵總綱", 380, 2, 360, 1, 4),
            Node("inner1", "inner", 1, "崤山吐納心法", 30, 1, 0, 0, 15),
            Node("inner2", "inner", 2, "龜息周天功", 90, 1, 40, 0, 20, 25),
            Node("inner3", "inner", 3, "踏雪無痕輕功", 180, 2, 110, 1, 3),
            Node("inner4", "inner", 4, "紫府玄元無上功", 420, 2, 360, 1, 1, 60, 50),
            Node("craft1", "craft", 1, "百草金創藥方", 30, 1, 0, 0, 2, 1),
            Node("craft2", "craft", 2, "百煉精鋼鍛法", 90, 1, 40, 0, 3, 1.5f),
            Node("craft3", "craft", 3, "山門營造法式", 180, 2, 110, 1, 8, 1),
            Node("craft4", "craft", 4, "奇門經商總策", 360, 2, 360, 1, 8, 1)
        };

        private static TechNode Node(string id, string branch, int tier, string name, int silver, int ap, int minReputation,
            int minScale, float value, float value2 = 0, float value3 = 0)
        {
            var node = new TechNode
            {
                id = id, branch = branch, tier = tier, name = name, silver = silver, ap = ap, minReputation = minReputation,
                minScale = minScale, value = value, value2 = value2, value3 = value3,
                durationXun = tier switch { 1 => 2, 2 => 3, 3 => 6, _ => 12 },
                requires = tier > 1 ? branch + (tier - 1) : null
            };
            if (BalanceV1126c.Tech(id) is { } tuned)
            {
                node.silver = tuned.silver; node.ap = tuned.ap; node.minReputation = tuned.minReputation;
                node.minScale = tuned.minScale; node.value = tuned.value; node.value2 = tuned.value2; node.value3 = tuned.value3;
                if (tuned.durationXun > 0) node.durationXun = tuned.durationXun;
                if (!string.IsNullOrEmpty(tuned.requires)) node.requires = tuned.requires;
                if (!string.IsNullOrEmpty(tuned.minHeroRank)) node.minHeroTier = RankSystem.Index(tuned.minHeroRank);
            }
            node.effect = TechEffectText(node);
            return node;
        }

        /// <summary>Player-facing effect line built from the node's own numbers.</summary>
        internal static string TechEffectText(TechNode n, string line = null)
        {
            static string V(float x) => x.ToString("0.#");
            string innerLine = line == null ? "內功或音律" : ResearchLineName(line);
            return n.id switch
            {
                "sword1" => $"全武學修習速度 +{V(n.value)}%，主角攻擊 +{V(n.value2)}",
                "sword2" => $"主角劍法上限 +1 階，攻擊 +{V(n.value)}，先手 +{V(n.value2)}",
                "sword3" => $"全門派攻討戰力 +{V(n.value)}%，主角閃避 +{V(n.value2)}%",
                "sword4" => $"主角全武學上限 +1 階（至多 SSS），攻擊 +{V(n.value)}，解鎖鎮派絕學《崤山十三劍・真解》",
                "outer1" => $"全武學修習速度 +{V(n.value)}%，主角氣血 +{V(n.value2)}",
                "outer2" => $"主角刀法與槍棍上限 +1 階，攻擊 +{V(n.value)}",
                "outer3" => $"主角暗器上限 +1 階，先手 +{V(n.value)}，奇遇感悟 +{V(n.value2)}%",
                "outer4" => $"主角全戰鬥武學上限 +1 階（至多 SSS），全門派攻討戰力 +{V(n.value)}%",
                "inner1" => $"主角內力 +{V(n.value)}，月結時多療傷一次",
                "inner2" => $"主角{innerLine}上限 +1 階，氣血 +{V(n.value)}，內力 +{V(n.value2)}",
                "inner3" => $"主角輕功上限 +1 階，大地圖行軍行動力 −1（最低 1），閃避 +{V(n.value)}%",
                "inner4" => $"主角{innerLine}及輕功上限 +2 階、其餘戰鬥武學 +1 階（至多 SSS），內力與根骨 +{V(n.value)}，內力 +{V(n.value2)}，氣血 +{V(n.value3)}",
                "craft1" => $"有藥廬時每月銀 +{V(n.value)}，施藥義診另得聲望 +{V(n.value2)}，月結時多療傷一次",
                "craft2" => $"每座兵器坊每月銀 +{V(n.value)}，鍛造精品／神兵機率 ×{V(n.value2)}",
                "craft3" => $"興建與擴建屋舍耗銀 −{V(n.value)}%，每座弟子廂房床位 +{V(n.value2)}",
                "craft4" => $"主角全生活技藝上限 +2 階（至多 SSS），建築銀糧 +{V(n.value)}%，每旬行動力上限 +{V(n.value2)}",
                _ => ""
            };
        }

        /// <summary>Why a node whose prerequisite is learned is still closed by 聲望 / 山門規模 / 主修武學 (null when open).</summary>
        internal string TechGate(TechNode node)
        {
            string scale = Scales[Mathf.Clamp(node.minScale, 0, Scales.Length - 1)].name;
            var needs = new List<string>(3);
            if (Reputation < node.minReputation) needs.Add($"需聲望 {node.minReputation}");
            if (SectScale < node.minScale) needs.Add($"需山門{scale}");
            if (node.minHeroTier > 0 && HeroMajorTier < node.minHeroTier) needs.Add($"需主修達 {RankSystem.At(node.minHeroTier)}");
            return needs.Count == 0 ? null : string.Join("、", needs).Replace("、需", "、");
        }

        /// <summary>v1126d CF2: every 聲望 / 山門規模 / 主修 requirement of a node, met or not (null when none).</summary>
        internal static string TechGateSummary(TechNode node)
        {
            var needs = new List<string>(3);
            if (node.minReputation > 0) needs.Add($"聲望{node.minReputation}");
            if (node.minScale > 0) needs.Add(Scales[Mathf.Clamp(node.minScale, 0, Scales.Length - 1)].name);
            if (node.minHeroTier > 0) needs.Add($"主修{RankSystem.At(node.minHeroTier)}");
            return needs.Count == 0 ? null : string.Join("・", needs);
        }

        private float TechValue(string id, Func<TechNode, float> pick) => HasTech(id) && Tech(id) is { } node ? pick(node) : 0;

        internal static TechNode Tech(string id) => Array.Find(TechTree, node => node.id == id);

        internal bool HasTech(string id) => (Story.flags ?? Array.Empty<StoryValue>()).Any(flag => flag.id == "tech_" + id && flag.value > 0);

        internal int TechCount => TechTree.Count(node => HasTech(node.id));

        internal static bool HasResearchLineChoice(TechNode node) => node.id is "inner2" or "inner4";

        internal static string ResearchLineName(string line) => line == "music" ? "音律" : "內功";

        internal string ResearchLine(TechNode node)
        {
            if (!HasResearchLineChoice(node)) return null;
            if (ActiveResearch is { } active && active.techId == node.id)
                return active.line == "music" ? "music" : "neigong";
            if (!HasTech(node.id)) return null;
            return (Story.flags ?? Array.Empty<StoryValue>()).Any(flag => flag.id == "techline_" + node.id && flag.value == 1)
                ? "music" : "neigong";
        }

        internal ResearchPb ActiveResearch =>
            string.IsNullOrEmpty(Story.researchPb?.techId) ? null : Story.researchPb;

        /// <summary>"[已研習]" / "[可研習]" / "[需前置：…]" for a node card.</summary>
        internal string TechStatus(TechNode node)
        {
            if (HasTech(node.id)) return "[已研習]";
            if (ActiveResearch is { } active && active.techId == node.id)
                return $"研習中，尚餘 {FormatDuration(active.xunLeft)}";
            if (node.requires != null && !HasTech(node.requires)) return $"[需前置：{Tech(node.requires)?.name}]";
            if (TechGate(node) is string gate) return $"[{gate}]";
            return ActiveResearch == null ? "[可研習]" : "已有功法在研習";
        }

        internal string CampaignBlock(MapNode node, MapFaction foe)
        {
            if (foe != null && foe.IsMinorPower)
                return "此為諸勢力駐地，非江湖城鎮，征伐可直接跨過，無須攻打。";
            if (node != null && HoldsNode(node.id)) return "此處由本門守備。";
            if (node == null || foe == null || !FactionControllers(node).Any(f => f.id == foe.id))
                return "此處沒有可攻打的據點。";
            if (!IsFactionKnown(foe.id)) return "先打探此地守軍。";
            if (Patron?.id == foe.id || HasTie(foe.id, Diplomacy.Alliance | Diplomacy.Pact) || Protected(HeroId, foe.id))
                return $"仍與{foe.Label}有約，請先解除盟約。";
            if (!foe.Outlaw && Attitude(foe) > -25)
                return foe.Court ? $"攻打將與{foe.Label}為敵，須先在外交交惡。"
                    : $"與{foe.Label}尚未敵對，須先在外交交惡。";
            if (SiegeBlock(foe) is string siege) return siege; // v1129 S: 叩關 rank gate & 安撫 after a conquest
            if (PartyNode != node.id) return "須先率隊抵達此地。";
            if (ActionPoints < 2) return "攻打需要 2 點行動力。";
            return null;
        }

        private bool MarchPaidForAssault(MapNode node, string[] party) =>
            PartyNode == node.id && Story.arrivedMapMarchXun == XunStamp &&
            ArrivedMapParty != null && party.All(id => ArrivedMapParty.Contains(id));

        internal string AssaultPartyBlock(MapNode node, MapFaction foe, string[] party)
        {
            if (CampaignBlock(node, foe) is string blocked) return blocked;
            if (party == null || party.Length == 0) return "無可用出戰人員。";
            bool marched = MarchPaidForAssault(node, party);
            foreach (string id in party)
            {
                if (PersonNode(id) != node.id) return $"{SparName(id)}：尚未抵達出征地點。";
                string reason = AssignmentSystem.Block(this, id, "combat");
                if (reason != null && !(marched && reason == "本旬行動已用完"))
                    return $"{SparName(id)}：{reason}。";
            }
            return null;
        }

        internal string BeginAssault(MapNode node, MapFaction foe, string[] party, string refusal)
        {
            if (refusal != null) return refusal;
            if (AssaultPartyBlock(node, foe, party) is string blocked) return blocked;
            if (MarchPaidForAssault(node, party)) Story.arrivedMapMarchXun = 0;
            else if (!AssignmentSystem.Commit(this, party, "combat")) return "本旬出勤次數不足。";
            TrySpendAp(2, "campaign:" + node.id);
            return null;
        }

        internal bool CanResearch(TechNode node) => ActiveResearch == null && !HasTech(node.id) && (node.requires == null || HasTech(node.requires)) &&
            TechGate(node) == null && BuildingLevel("library") > 0 && Silver >= Mathf.CeilToInt(node.silver * (100 - CourtTechPct) / 100f) &&
            ActionPoints >= node.ap;

        /// <summary>Starts research and pays the costs once; permanent effects apply on completion.</summary>
        internal string Research(TechNode node, string worker = null, string line = null)
        {
            if (node == null || HasTech(node.id)) return "此功法已經研習過了。";
            if (BuildingLevel("library") <= 0) return "須先有藏經閣，才能研習功法。";
            if (node.requires != null && !HasTech(node.requires)) return $"需先研習「{Tech(node.requires)?.name}」。";
            if (TechGate(node) is string gate) return gate + "，方可研習此重。";
            if (ActiveResearch != null) return "已有功法在研習";
            if (worker != null && IsGuestOfficer(worker) && node.branch == "sword")
                return "客將不可由本門傳授崤山武學。";
            if (worker != null && AssignmentSystem.Block(this, worker) is string unavailable) return unavailable;
            float quality = worker == null ? 1 : AssignmentSystem.Predict(this, "study", worker).Quality;
            int silver = Mathf.CeilToInt(node.silver * (100 - CourtTechPct) / 100f / Mathf.Max(1, quality)); // v1129 S2ECON 朝廷互市
            if (Silver < silver) return "銀兩不足，買不起燈油紙墨。";
            if (!TrySpendAp(node.ap, "tech:" + node.id)) return "行動力不足。";
            Silver -= silver;
            if (worker != null)
            {
                AssignmentSystem.Commit(this, new[] { worker }, "study");
                AssignmentSystem.Credit(this, worker, 1);
            }
            Story.researchPb = new ResearchPb
            {
                techId = node.id, workerId = worker, silverPaid = silver,
                line = HasResearchLineChoice(node) ? (line == "music" ? "music" : "neigong") : null,
                xunLeft = node.durationXun, totalXun = node.durationXun
            };
            return $"開始研習「{node.name}」，預計 {FormatDuration(node.durationXun)} 功成";
        }

        internal void CancelResearch()
        {
            if (ActiveResearch is not { } active) return;
            Silver += active.silverPaid / 2;
            Story.researchPb = null;
        }

        internal void TickResearch(MonthlyReport report)
        {
            if (ActiveResearch is not { } active) return;
            var node = Tech(active.techId);
            if (node == null || HasTech(active.techId))
            {
                Story.researchPb = null;
                return;
            }
            if (--active.xunLeft > 0)
            {
                report?.Lines.Add($"【研習進度】「{node.name}」尚餘 {FormatDuration(active.xunLeft)}");
                return;
            }
            string line = ResearchLine(node);
            string learned = CompleteResearch(node, line);
            Story.researchPb = null;
            report?.Lines.Add($"【研習功成】研習「{node.name}」功成：{TechEffectText(node, line)}{learned}");
        }

        /// <summary>Applies a finished node; returns 「，習得《…》」 when it taught an art (sword4), else "".</summary>
        internal string CompleteResearch(TechNode node, string innerLine)
        {
            string learned = "";
            SetValue(ref Story.flags, "tech_" + node.id, 1, false);
            if (innerLine == "music") SetValue(ref Story.flags, "techline_" + node.id, 1, false);
            SkillLine Line(string id) => Array.Find(Protagonist.lines ?? Array.Empty<SkillLine>(), entry => entry.id == id);
            switch (node.id)
            {
                case "sword1": case "outer1": Story.trainBonusPct += Mathf.RoundToInt(node.value); break;
                case "sword2": RankSystem.Raise(Line("sword"), 0, 1); break;
                case "sword4":
                    // v1128: tier-4 mastery opens all combat lines toward SSS (no longer sword-only).
                    foreach (var line in (Protagonist.lines ?? Array.Empty<SkillLine>()).Where(l => l != null && RankSystem.IsCombat(l.id)))
                        RankSystem.Raise(line, 0, 1);
                    SetValue(ref Story.flags, "sect_ultimate", 1, false);
                    // v1129 T42: the 鎮派絕學 this node unlocks is 崤山十三劍・真解 (no-op when 師父歸來 already taught it).
                    learned = RecordArt(SectUltimateArt);
                    break;
                case "outer2": RankSystem.Raise(Line("blade"), 0, 1); RankSystem.Raise(Line("polearm"), 0, 1); break;
                case "outer3": RankSystem.Raise(Line("hidden"), 0, 1); Story.insightChance += node.value2 / 100f; break;
                case "outer4":
                    foreach (var line in (Protagonist.lines ?? Array.Empty<SkillLine>()).Where(l => l != null && RankSystem.IsCombat(l.id)))
                        RankSystem.Raise(line, 0, 1);
                    break;
                case "inner2": RankSystem.Raise(Line(innerLine), 0, 1); break;
                case "inner3": RankSystem.Raise(Line("qinggong"), 0, 1); break;
                case "inner4":
                    foreach (var line in (Protagonist.lines ?? Array.Empty<SkillLine>()).Where(l => l != null && RankSystem.IsCombat(l.id)))
                        RankSystem.Raise(line, 0, line.id == innerLine || line.id == "qinggong" ? 2 : 1);
                    int points = Mathf.RoundToInt(node.value);
                    ApplyEffects(new[] { new GameEffect { key = "qi", value = points }, new GameEffect { key = "con", value = points } });
                    break;
                case "craft3": Story.buildCostPct -= Mathf.RoundToInt(node.value); break;
                case "craft4":
                    foreach (var line in (Protagonist.lines ?? Array.Empty<SkillLine>()).Where(l => l != null && !RankSystem.IsCombat(l.id)))
                        RankSystem.Raise(line, 0, 2);
                    Story.apBonus += Mathf.RoundToInt(node.value2);
                    break;
            }
            return learned;
        }

        // ---- Derived bonuses ---------------------------------------------------------------

        private (int attack, int speed, int hp, int qi, float dodge) TechStats()
        {
            int attack = 0, speed = 0, hp = 0, qi = 0;
            float dodge = 0;
            int I(string id, Func<TechNode, float> pick) => Mathf.RoundToInt(TechValue(id, pick));
            attack += I("sword1", n => n.value2) + I("sword2", n => n.value) + I("sword4", n => n.value) + I("outer2", n => n.value);
            speed += I("sword2", n => n.value2) + I("outer3", n => n.value);
            dodge += (TechValue("sword3", n => n.value2) + TechValue("inner3", n => n.value)) / 100f;
            hp += I("outer1", n => n.value2) + I("inner2", n => n.value) + I("inner4", n => n.value3);
            qi += I("inner1", n => n.value) + I("inner2", n => n.value2) + I("inner4", n => n.value2);
            return (attack, speed, hp, qi, dodge);
        }

        /// <summary>Hero figures with skill mastery, worn gear, and researched tech folded in.</summary>
        private DerivedStats WithBonuses(DerivedStats raw)
        {
            var mastered = AttributeSystem.LegacyV1126d
                ? raw
                : SkillMastery.Apply(raw, Protagonist.lines, Protagonist.skills, Protagonist.arts, Protagonist.skillLevels);
            return WithGearBonuses(mastered, Protagonist.gear, TechStats(), Story.insightChance,
                AttributeSystem.LegacyV1126d);
        }

        private static DerivedStats WithGearBonuses(DerivedStats mastered, GearItem[] gear,
            (int attack, int speed, int hp, int qi, float dodge) tech = default,
            float insight = 0, bool legacyHeroDefense = false)
        {
            gear ??= Array.Empty<GearItem>();
            int attack = mastered.Attack + tech.attack + gear.Sum(item => item?.attack ?? 0);
            int qiPower = mastered.QiPower + gear.Sum(item => item?.qiPower ?? 0);
            int outerDef = mastered.OuterDefense + gear.Sum(item => item?.outerDefense ?? 0);
            int innerDef = mastered.InnerDefense + gear.Sum(item => item?.innerDefense ?? 0);
            int legacyDefense = Math.Max(AttributeSystem.MinDefense, attack / 3);
            return new DerivedStats(attack,
                mastered.Speed + tech.speed + gear.Sum(item => item?.speed ?? 0),
                mastered.MaxHp + tech.hp + gear.Sum(item => item?.hp ?? 0),
                mastered.MaxQi + tech.qi + gear.Sum(item => item?.qi ?? 0), qiPower,
                Mathf.Clamp(mastered.Dodge + tech.dodge + gear.Sum(item => item?.dodge ?? 0), 0, .75f), mastered.Fortune, mastered.Study,
                mastered.Hit + gear.Sum(item => item?.hit ?? 0f),
                Mathf.Clamp(mastered.Crit + gear.Sum(item => item?.crit ?? 0f), 0.02f, 0.65f),
                mastered.QiRegen + gear.Sum(item => item?.qiRegen ?? 0),
                legacyHeroDefense ? legacyDefense : outerDef,
                legacyHeroDefense ? legacyDefense : innerDef,
                mastered.Insight + insight);
        }

        /// <summary>Beds across all 弟子廂房 in all owned strongholds + Shi-Gao city population bonus.</summary>
        internal int Beds =>
            (Buildings.Where((building, slot) => building != null && !IsUnderConstruction(slot) && building.actions.Contains("lodge")).Count()
             + OtherStrongholdQuartersCount()) *
            (BalanceV1126c.Sect.bedsPerQuarters + Mathf.Max(0, BuildingLevel("quarters") - 1) * 2 + Mathf.RoundToInt(TechValue("craft3", n => n.value2)))
            + StrongholdPopulationBonus();

        /// <summary>Month-end extras: tech building income, the 奇門經商總策 boost, held strongholds, faster healing.</summary>
        private void M6MonthIncome(ref int silver, ref int food, MonthlyReport report)
        {
            if (HasTech("craft1") && BuildingLevel("infirmary") > 0) silver += Mathf.RoundToInt(TechValue("craft1", n => n.value));
            if (HasTech("craft2"))
                silver += Mathf.RoundToInt(TechValue("craft2", n => n.value)) * Buildings.Where((building, slot) => building?.id == "smithy" && !IsUnderConstruction(slot)).Count();
            if (HasTech("craft4"))
            {
                float boost = 1 + TechValue("craft4", n => n.value) / 100f;
                silver = Mathf.RoundToInt(silver * boost);
                food = Mathf.RoundToInt(food * boost);
            }
            int held = ConqueredNodeCount;
            if (held > 0)
            {
                var (holdingSilver, holdingFood) = MonthlyHoldingIncome;
                silver += holdingSilver;
                food += holdingFood;
                report?.Lines.Add($"轄下據點 {held} 處　上繳銀兩 {holdingSilver}、糧食 {holdingFood}");
            }
            if (report != null && (HasTech("inner1") || HasTech("craft1")))
                RecoverInjuries();
        }

        // ---- Gear ---------------------------------------------------------------------------

        internal static readonly string[] GearSlots = { "武器", "護腕", "飾品", "冠帽", "衣袍", "履靴" };
        internal static readonly string[] GearGrades = { "凡品", "良品", "精品", "神兵" };
        internal static readonly string[] WeaponKinds = { "sword", "blade", "polearm", "fist", "hidden", "music" };
        private static readonly Dictionary<string, string[]> WeaponNames = new()
        {
            ["sword"] = new[] { "青鋼長劍", "秋水劍", "龍吟寶劍", "太阿古劍" },
            ["blade"] = new[] { "百煉環首刀", "雁翎寶刀", "血飲長刀", "鳴鴻神刀" },
            ["polearm"] = new[] { "白蠟長槍", "點鋼亮銀槍", "盤龍鐵戟", "瀝泉神槍" },
            ["fist"] = new[] { "熟銅指虎", "精鐵拳套", "玄鐵護指", "金剛降魔手套" },
            ["hidden"] = new[] { "玄鐵飛針匣", "透骨梅花鏢", "孔雀銀羽匣", "暴雨梨花神匣" },
            ["music"] = new[] { "桐木古琴", "松風玉笛", "焦尾古琴", "九霄環佩琴" }
        };
        private static readonly string[][] GearNames =
        {
            new[] { "青鋼長劍", "秋水劍", "龍吟寶劍", "太阿古劍" },
            new[] { "牛皮護腕", "鐵線護腕", "烏金護腕", "玄蠶臂鞲" },
            new[] { "平安玉珮", "辟邪香囊", "碧血玉玦", "鳳凰銜珠佩" },
            new[] { "青布幞頭", "束髮銀冠", "紫金冠", "天蠶星冠" },
            new[] { "粗布勁裝", "青衫錦袍", "軟甲戰袍", "金絲寶甲" },
            new[] { "麻鞋", "快靴", "踏雲靴", "凌波仙履" }
        };

        internal static string WeaponNameFor(string kind, int grade)
        {
            grade = Mathf.Clamp(grade, 0, GearGrades.Length - 1);
            return WeaponNames.TryGetValue(kind ?? "sword", out var list) ? list[grade] : WeaponNames["sword"][grade];
        }

        internal static GearItem MakeGear(string slot, int grade, string name = null, string weaponKind = null)
        {
            int index = Mathf.Max(0, Array.IndexOf(GearSlots, slot));
            grade = Mathf.Clamp(grade, 0, GearGrades.Length - 1);
            int scale = grade + 1;
            var item = new GearItem { slot = GearSlots[index], grade = GearGrades[grade] };
            if (index == 0)
            {
                string kind = weaponKind == "random" ? WeaponKinds[UnityEngine.Random.Range(0, WeaponKinds.Length)]
                    : Array.IndexOf(WeaponKinds, weaponKind) >= 0 ? weaponKind
                    : !string.IsNullOrEmpty(name) ? GearItem.InferWeaponKind(name) : "sword";
                item.weaponKind = kind;
                item.name = name ?? WeaponNameFor(kind, grade);
                item.attributeBonus = grade;
                switch (kind)
                {
                    case "blade":
                        item.attribute = "str"; item.attack = 7 * scale + (grade == 3 ? 9 : 0); item.crit = .01f * scale;
                        break;
                    case "polearm":
                        item.attribute = "con"; item.attack = 6 * scale + (grade == 3 ? 7 : 0); item.hp = 12 * scale; item.hit = .01f * scale;
                        break;
                    case "fist":
                        item.attribute = "con"; item.attack = 5 * scale + (grade == 3 ? 7 : 0); item.outerDefense = 2 * scale; item.hp = 15 * scale; item.crit = .01f * scale;
                        break;
                    case "hidden":
                        item.attribute = "agi"; item.attack = 5 * scale + (grade == 3 ? 7 : 0); item.speed = 2 * scale; item.crit = .02f * scale; item.hit = .02f * scale;
                        break;
                    case "music":
                        item.attribute = "qi"; item.qiPower = 6 * scale + (grade == 3 ? 8 : 0); item.qi = 15 * scale; if (grade >= 1) item.qiRegen = grade;
                        break;
                    default:
                        item.attribute = "str"; item.attack = 6 * scale + (grade == 3 ? 8 : 0); item.crit = .01f * scale; if (grade >= 2) item.hit = .01f;
                        break;
                }
                return item;
            }
            item.name = name ?? GearNames[index][grade];
            item.attribute = new[] { "str", "con", "qi", "wit", "con", "agi" }[index];
            item.attributeBonus = grade;
            switch (index)
            {
                case 1: item.attack = 2 * scale; item.outerDefense = 2 * scale; item.hp = 10 * scale; break;
                case 2: item.qiPower = 4 * scale; item.qi = 15 * scale; item.innerDefense = 2 * scale; if (grade >= 2) item.qiRegen = grade - 1; break;
                case 3: item.hp = 12 * scale; item.qi = 8 * scale; item.innerDefense = 2 * scale; break;
                case 4: item.hp = 20 * scale; item.outerDefense = 3 * scale; item.innerDefense = 2 * scale; break;
                default: item.speed = 3 * scale; item.dodge = .01f * scale; item.hit = .01f * scale; break;
            }
            return item;
        }

        private static int GearAttributeBonus(GearItem[] gear, int index) =>
            (gear ?? Array.Empty<GearItem>()).Where(item => item?.attribute == AttributeSystem.Keys[index])
                .Sum(item => item.attributeBonus);

        private GearItem[] WornGear(DiscipleData member) =>
            (member == null ? Protagonist.gear : member.gear) ?? Array.Empty<GearItem>();

        internal GearItem Equipped(string slot, DiscipleData member = null) =>
            WornGear(member).FirstOrDefault(item => item?.slot == slot);

        internal void RecordOwnedMythicGear()
        {
            Story.mythicGearSeen ??= Array.Empty<string>();
            foreach (var item in (Protagonist.gear ?? Array.Empty<GearItem>())
                .Concat(Story.armoury ?? Array.Empty<GearItem>())
                .Concat(Disciples.SelectMany(member => member?.gear ?? Array.Empty<GearItem>())))
                RecordMythicGear(item);
        }

        internal void RecordMythicGear(GearItem item)
        {
            if (item?.grade != GearGrades[3] || string.IsNullOrEmpty(item.name)) return;
            var seen = Story.mythicGearSeen ?? Array.Empty<string>();
            if (!seen.Contains(item.name))
                Story.mythicGearSeen = seen.Append(item.name).ToArray();
        }

        internal bool AutoDelegateEnabled
        {
            get => ValueOf(Story.flags, "auto_delegate_enabled") > 0;
            set => SetValue(ref Story.flags, "auto_delegate_enabled", value ? 1 : 0, false);
        }

        internal int AutoDelegatePolicy
        {
            get => Mathf.Clamp(ValueOf(Story.flags, "auto_delegate_policy"), 0, 4);
            set => SetValue(ref Story.flags, "auto_delegate_policy", Mathf.Clamp(value, 0, 4), false);
        }

        internal bool AutoDelegateSkipHero
        {
            get => ValueOf(Story.flags, "auto_delegate_skip_hero") > 0;
            set => SetValue(ref Story.flags, "auto_delegate_skip_hero", value ? 1 : 0, false);
        }

        private const string UnseenGearFlag = "new_gear_unseen";
        internal int UnseenGearCount => ValueOf(Story.flags, UnseenGearFlag);
        internal void MarkNewGear(int delta = 1)
        {
            if (delta > 0) SetValue(ref Story.flags, UnseenGearFlag, delta, true);
        }
        internal void ClearUnseenGear() => SetValue(ref Story.flags, UnseenGearFlag, 0, false);

        internal string StoreFreshGear(GearItem item)
        {
            if (item == null) return "";
            RecordOwnedMythicGear();
            string prefix = "";
            if (item.grade == GearGrades[3] && Story.mythicGearSeen.Contains(item.name))
            {
                prefix = $"神兵「{item.name}」已現世，改得精品。";
                item = MakeGear(item.slot, 2, weaponKind: item.EffectiveWeaponKind);
            }
            RecordMythicGear(item);
            Story.armoury = (Story.armoury ?? Array.Empty<GearItem>()).Append(item).ToArray();
            MarkNewGear(1);
            return prefix + $"【{item.grade}】{item.name}（{item.slot}・{item.Stats}）已收入庫房，可前往分配。";
        }

        internal string EquipFreshGear(GearItem item, string memberId = HeroId)
        {
            RecordOwnedMythicGear();
            if (item.grade == GearGrades[3] && Story.mythicGearSeen.Contains(item.name))
                return $"神兵「{item.name}」已現世，改得精品。" + EquipOrStore(MakeGear(item.slot, 2), memberId);
            return EquipOrStore(item, memberId);
        }

        /// <summary>Equips the item when its slot is empty or it beats what is worn (the old piece goes to the armoury).</summary>
        internal string EquipOrStore(GearItem item, string memberId = HeroId)
        {
            RecordMythicGear(item);
            var member = memberId == HeroId ? null : Disciples.Find(entry => entry?.id == memberId);
            var worn = Equipped(item.slot, member);
            string label = $"【{item.grade}】{item.name}（{item.slot}・{item.Stats}）";
            if ((memberId != HeroId && member == null) || (worn != null && worn.Power >= item.Power))
            {
                Story.armoury = (Story.armoury ?? Array.Empty<GearItem>()).Append(item).ToArray();
                return $"{label}已存入門派裝備庫。";
            }
            WearGear(item, member);
            if (worn != null)
                Story.armoury = (Story.armoury ?? Array.Empty<GearItem>()).Append(worn).ToArray();
            return $"{member?.name ?? "主角"}裝備{label}{(worn != null ? $"，換下的{worn.name}收入裝備庫" : "")}。";
        }

        private void WearGear(GearItem item, DiscipleData member)
        {
            var gear = WornGear(member).Where(entry => entry != null && entry.slot != item.slot).Append(item).ToArray();
            if (member == null) Protagonist.gear = gear;
            else member.gear = gear;
        }

        internal bool EquipFromArmoury(GearItem item, string memberId, out GearItem displaced)
        {
            displaced = null;
            var member = memberId == HeroId ? null : Disciples.Find(entry => entry?.id == memberId);
            if (item == null || (memberId != HeroId && member == null)) return false;
            var armoury = (Story.armoury ?? Array.Empty<GearItem>()).ToList();
            if (!armoury.Remove(item)) return false;
            displaced = Equipped(item.slot, member);
            if (displaced != null) armoury.Add(displaced);
            RecordMythicGear(item);
            RecordMythicGear(displaced);
            WearGear(item, member);
            Story.armoury = armoury.ToArray();
            return true;
        }

        internal bool UnequipSlot(string slot, string memberId, out GearItem removed)
        {
            removed = null;
            var member = memberId == HeroId ? null : Disciples.Find(entry => entry?.id == memberId);
            if (memberId != HeroId && member == null) return false;
            removed = Equipped(slot, member);
            if (removed == null) return false;
            var next = WornGear(member).Where(entry => entry != null && entry.slot != slot).ToArray();
            if (member == null) Protagonist.gear = next;
            else member.gear = next;
            Story.armoury = (Story.armoury ?? Array.Empty<GearItem>()).Append(removed).ToArray();
            return true;
        }

        internal static string GearIconFor(GearItem item, string slot)
        {
            string n = item?.name ?? "";
            if (n.Contains("琴")) return "item_guqin";
            if (n.Contains("笛") || n.Contains("簫")) return "item_flute";
            if (n.Contains("拂塵")) return "item_fuchen";
            if (n.Contains("刀")) return "item_blade";
            if (n.Contains("劍")) return "item_sword";
            return item?.EffectiveWeaponKind switch
            {
                "music" => "item_guqin",
                "blade" => "item_blade",
                "sword" => "item_sword",
                "polearm" => "skill_polearm",
                "fist" => "skill_fist",
                "hidden" => "skill_hidden",
                _ => UiKit.SlotIcon(slot)
            };
        }

        internal static int GearGradeIndex(string grade) => grade switch
        {
            "神兵" => 4,
            "珍品" => 3,
            "精品" => 2,
            "精良" or "良品" => 1,
            _ => 0
        };

        internal static Color GearGradeColor(string grade) => grade switch
        {
            "神兵" => new Color(0.96f, 0.78f, 0.33f, 1f),
            "珍品" => new Color(0.78f, 0.55f, 1.00f, 1f),
            "精品" => new Color(0.36f, 0.72f, 1.00f, 1f),
            "精良" or "良品" => new Color(0.42f, 0.87f, 0.56f, 1f),
            _ => new Color(0.85f, 0.80f, 0.72f, 1f)
        };

        internal static string GearDiffRichText(GearItem candidate, GearItem current)
        {
            var parts = new System.Collections.Generic.List<string>();
            for (int i = 0; i < AttributeSystem.Count; i++)
            {
                string key = AttributeSystem.Keys[i];
                int cA = candidate != null && candidate.attribute == key ? candidate.attributeBonus : 0;
                int cB = current != null && current.attribute == key ? current.attributeBonus : 0;
                AddInt(AttributeSystem.Names[i], cA - cB);
            }
            AddInt("外功", (candidate?.attack ?? 0) - (current?.attack ?? 0));
            AddInt("內功", (candidate?.qiPower ?? 0) - (current?.qiPower ?? 0));
            AddInt("外防", (candidate?.outerDefense ?? 0) - (current?.outerDefense ?? 0));
            AddInt("內防", (candidate?.innerDefense ?? 0) - (current?.innerDefense ?? 0));
            AddInt("氣血", (candidate?.hp ?? 0) - (current?.hp ?? 0));
            AddInt("內力", (candidate?.qi ?? 0) - (current?.qi ?? 0));
            AddInt("先手", (candidate?.speed ?? 0) - (current?.speed ?? 0));
            AddInt("回氣", (candidate?.qiRegen ?? 0) - (current?.qiRegen ?? 0));
            AddPct("閃避", Mathf.RoundToInt(((candidate?.dodge ?? 0f) - (current?.dodge ?? 0f)) * 100f));
            AddPct("命中", Mathf.RoundToInt(((candidate?.hit ?? 0f) - (current?.hit ?? 0f)) * 100f));
            AddPct("暴擊", Mathf.RoundToInt(((candidate?.crit ?? 0f) - (current?.crit ?? 0f)) * 100f));
            return parts.Count == 0 ? "<color=#C8BCA8>能力無變化</color>" : string.Join("・", parts);

            void AddInt(string label, int delta)
            {
                if (delta > 0) parts.Add($"<color=#6BDD8F>{label} +{delta}</color>");
                else if (delta < 0) parts.Add($"<color=#FF7468>{label} {delta}</color>");
            }
            void AddPct(string label, int delta)
            {
                if (delta > 0) parts.Add($"<color=#6BDD8F>{label} +{delta}%</color>");
                else if (delta < 0) parts.Add($"<color=#FF7468>{label} {delta}%</color>");
            }
        }

        /// <summary>Six slot names for the equipment panel (gear first, then a story weapon in the 武器 slot).</summary>
        internal string[] GearLabels(string storyWeapon, DiscipleData member = null) => GearSlots.Select(slot =>
        {
            var item = Equipped(slot, member);
            if (item != null) return $"{item.name}\n{item.Stats}";
            return slot == "武器" ? storyWeapon : null;
        }).ToArray();

        /// <summary>鍛造兵甲: forging rank and 百煉精鋼鍛法 decide the grade.</summary>
        internal string ForgeGear(string worker = HeroId, string slot = null, string weaponKind = null)
        {
            var odds = ForgeGearOdds(worker);
            float roll = UnityEngine.Random.value;
            int grade = roll < odds[3] ? 3 : roll < odds[3] + odds[2] ? 2 : roll < 1 - odds[0] ? 1 : 0;
            string chosenSlot = Array.IndexOf(GearSlots, slot) >= 0 ? slot : GearSlots[UnityEngine.Random.Range(0, GearSlots.Length)];
            string chosenKind = chosenSlot == "武器" ? (string.IsNullOrEmpty(weaponKind) ? "random" : weaponKind) : null;
            var item = MakeGear(chosenSlot, grade, weaponKind: chosenKind);
            return "爐火熊熊，鍛成一件" + StoreFreshGear(item);
        }

        // ---- Building actions ---------------------------------------------------------------

        internal string Feast()
        {
            ApplyEffects(new[] { new GameEffect { key = "loyaltyAll", value = FeastLoyalty } });
            RecoverInjuries();
            Protagonist.injury = Mathf.Max(0, Protagonist.injury - FeastExtraHealing);
            return $"大鍋燉肉香飄滿院，全體弟子忠誠 +{FeastLoyalty}，傷勢加速恢復。";
        }

        internal string Decree()
        {
            ApplyEffects(new[] { new GameEffect { key = "loyaltyAll", value = DecreeLoyalty } });
            return $"門規張貼於議事堂前，全門忠誠 +{DecreeLoyalty}。";
        }

        internal string Lodge()
        {
            int month = Year * 12 + Month;
            if (Story.lodgeMonth == month)
                return "本月已安頓過弟子。";
            Story.lodgeMonth = month;
            foreach (var disciple in Disciples)
            {
                disciple.loyalty = Mathf.Clamp(disciple.loyalty + LodgeLoyalty, 0, 100);
                disciple.injury = Mathf.Max(0, disciple.injury - LodgeHealing);
            }
            return $"被褥曬過、床板修好，全門弟子忠誠 +{LodgeLoyalty}、傷勢 −{LodgeHealing}。";
        }

        /// <summary>江湖聽風: raises the next qi-yu chance; sometimes the rumour leads straight to a secret realm.</summary>
        internal bool GatherRumors(string worker = HeroId)
        {
            Story.rumorBonus = NextRumorBonus;
            return UnityEngine.Random.value < RumorDiscoveryChance(worker);
        }

        /// <summary>Chance that 山道巡訪 stumbles on a secret realm (幸運 / 身法 and gathered rumours help).</summary>
        internal float RealmChance => RealmChanceFor(null, Story.rumorBonus);

        internal float RealmChanceFor(IEnumerable<string> party, float rumor, string worker = HeroId) =>
            Mathf.Clamp((.22f + rumor) * AdventureFactorFor(party, worker), .05f, .9f);

        internal float ConsumeRumors()
        {
            float bonus = Story.rumorBonus;
            Story.rumorBonus = 0;
            return bonus;
        }

        internal void GrantAp(int amount)
        {
            int cap = ApMax;
            ActionPoints = Mathf.Min(ActionPoints, cap);
            ActionPoints += Mathf.Clamp(amount, 0, cap - ActionPoints);
        }

        internal void Injure(int amount)
        {
            // v1126b 決定 1: 幸運 can soften a grave wound (2+ levels) into a light one.
            if (amount >= 2 && UnityEngine.Random.value < AttributeSystem.GraveToLight(AttributeValue("luk"))) amount = 1;
            Protagonist.injury = Mathf.Clamp(Protagonist.injury + amount, 0, 9);
        }

        // ---- World map strongholds ------------------------------------------------------------

        public string SectLabel => Data.Start.sectName;

        public bool HoldsNode(string id) => id == StartNode || (Story.heldNodes ?? Array.Empty<string>()).Contains(id);

        internal int ConqueredNodeCount => Story.heldNodes?.Count(id => id != StartNode) ?? 0;

        public int TravelCost(int ap) => HasTech("inner3") ? Mathf.Max(Mathf.Min(ap, 1), ap - 1) : ap;

        /// <summary>Sect martial power for 率眾攻討: the hero's figures, every disciple's rank, tech formations.</summary>
        public int SectPower
        {
            get
            {
                var hero = HeroStats;
                float power = hero.Offense * 1.35f + hero.MaxHp / 8f + hero.Speed; // v1128: hero personal martial weight raised for conquest
                foreach (var disciple in Disciples.Where(member => member.injury < 3))
                    power += 14 * RankSystem.Multiplier(RankSystem.Martial(disciple.lines ?? Array.Empty<SkillLine>()));
                power *= 1 + (TechValue("sword3", n => n.value) + TechValue("outer4", n => n.value)) / 100f + DiplomacyPowerBonus;
                return Mathf.RoundToInt(power);
            }
        }

    }
}
