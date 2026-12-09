using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    public sealed class MonthlyReport
    {
        public readonly List<string> Lines = new List<string>();
        /// <summary>v1126d CF2 #21: silver / food / reputation change across this month end, when recorded.</summary>
        public (int silver, int food, int reputation)? Net;
    }

    public sealed partial class GameState
    {
        private static readonly string[] Months =
        {
            "正月", "二月", "三月", "四月", "五月", "六月",
            "七月", "八月", "九月", "十月", "十一月", "臘月"
        };
        public readonly GameData Data;
        public readonly List<DiscipleData> Disciples;
        public readonly BuildingData[] Buildings;
        public int Year { get; private set; }
        public int Month { get; private set; }
        public int Silver
        {
            get => silverValue;
            private set
            {
#if UNITY_EDITOR
                if (value > silverValue) SilverGainObserver?.Invoke(value - silverValue); // v1129 T49 price probe only
#endif
                silverValue = value;
            }
        }
        private int silverValue;
#if UNITY_EDITOR
        /// <summary>v1129 T49 (editor research only): sees every silver gain; null outside the price probe.</summary>
        internal static System.Action<int> SilverGainObserver;
#endif
        public int Food { get; private set; }
        public int ActionPoints { get; private set; }
        public int ApMax => System.Math.Max(1, Data.Ap.baseMax + Story.apBonus + TalentApAdjustment() + ApSources.Sum(entry => entry.amount));
        // v1126e #6: talent points are listed by name (「王佐之才 +1」); 際遇 is what is left of Story.apBonus.
        public string ApDescription => $"基礎 {Data.Ap.baseMax}" + ApBonusDescription() +
            string.Concat(ApSources.Select(source => $"\n{source.name} {source.amount:+0;-0}"));

        private IEnumerable<(string name, int amount)> ApSources
        {
            get
            {
                foreach (var source in Data.Ap.sources ?? System.Array.Empty<ApSource>())
                {
                    int actual = source.type switch
                    {
                        "building" => BuildingLevel(source.@ref),
                        "age" => Protagonist.age,
                        "delegation" => Disciples.Any(d => d.id == Story.delegateId) ? 1 : 0,
                        "tech" => Story.flags.FirstOrDefault(entry => entry.id == source.@ref)?.value ?? 0,
                        "talent" => Protagonist.talents.Contains(source.@ref) ? 1 : 0,
                        "attr" => AttributeValue(source.@ref),
                        _ => -1
                    };
                    if (actual >= source.threshold)
                        yield return (source.desc, source.value);
                }
            }
        }

        /// <summary>Signed distance of a protagonist attribute from the base 10 (negative when lowered).</summary>
        internal int AttributeBonus(string id) => AttributeValue(id) - AttributeSystem.Base;

        private int AttributeValue(string id)
        {
            int index = AttributeSystem.Index(id);
            return index < 0 ? 0 : HeroAttributes[index];
        }

        internal int[] HeroAttributes => AttributeSystem.Normalize(Protagonist.attrs).Select((value, index) =>
            System.Math.Max(1, AttributeSystem.Allocated(value) + HeroAttributeBonus(index))).ToArray();

        internal int HeroAttributeBonus(int index)
        {
            int permanent = Protagonist.attributeBonuses?.ElementAtOrDefault(index) ?? 0;
            string key = AttributeSystem.Keys[index];
            int gear = GearAttributeBonus(Protagonist.gear, index);
            int arts = (Protagonist.arts ?? System.Array.Empty<string>()).Distinct()
                .Select(MartialArts.Find).Where(art => art?.attribute == key).Sum(art => art.attributeBonus);
            return permanent + gear + arts;
        }

        internal DerivedStats HeroStats => WithBonuses(AttributeSystem.Derive(HeroAttributes, Protagonist.lines,
            WeaponRankDelta(Protagonist.weapon)));

        /// <summary>v1126b 決定 1: qi-yu (adventure) odds multiplier from 幸運, ×1.04 per point.</summary>
        internal float AdventureFactor => AdventureFactorFor(null);

        internal float AdventureFactorFor(IEnumerable<string> party, string worker = HeroId) =>
            AttributeSystem.FortuneFactor(RealmPartyLuck(party, worker));

        internal static readonly string[] SuggestedSectNames =
        {
            "歸雲劍廬", "聽松劍社", "清溪劍閣", "藏鋒劍館", "青冥劍齋",
            "落梅劍舍", "斷嶽劍坊", "流雲山莊", "望月劍門", "寒梅劍堂"
        };

        internal string SectName => !string.IsNullOrWhiteSpace(Story?.customSectName)
            ? Story.customSectName
            : (string.IsNullOrEmpty(Data?.Start?.sectName) ? "崤山劍門" : Data.Start.sectName);

        internal static string RandomSectName() =>
            SuggestedSectNames[UnityEngine.Random.Range(0, SuggestedSectNames.Length)];

        internal int BuildingLevel(string id) => Buildings != null && Buildings.Where((building, slot) => building?.id == id && !IsUnderConstruction(slot)).Any()
            ? (Story.buildingLevels.FirstOrDefault(entry => entry.id == id)?.value ?? 1) : 0;

        internal static bool IsUpgradeableBuilding(string id) => id is "council" or "quarters" or "library" or "infirmary"
            or "teahouse" or "workshop" or "smithy" or "field" or "mine" or "logging" or "kitchen" or "hall";

        internal (int Ap, int Silver, int Materials) BuildingUpgradePrice(string id)
        {
            bool toLevelThree = BuildingLevel(id) == 2;
            return id switch
            {
                "council" => toLevelThree ? (3, 90, 28) : (2, 30, 10),
                "field" or "logging" or "mine" or "workshop" => toLevelThree ? (1, 28, 12) : (1, 14, 6),
                _ => toLevelThree ? (2, 48, 16) : (1, 18, 8)
            };
        }

        internal (int Ap, Cost Resources) BuildingUpgradeCost(string id, float quality, string worker = null)
        {
            var (ap, silver, materials) = BuildingUpgradePrice(id);
            return (ap, new Cost
            {
                silver = SupervisedBuildSilver(UnroundedBuildSilver(silver), quality, worker),
                materials = materials
            });
        }

        internal bool SectRecordsOrganized =>
            Story.flags.Any(flag => flag.id == "sect_records" && flag.value > 0);

        internal ActionData WithCouncilCost(ActionData action) =>
            action?.id == "council" && !SectRecordsOrganized
                ? new ActionData
                {
                    id = action.id, name = action.name, type = action.type, effect = action.effect,
                    summary = "整理門派紀錄（僅一次），每旬行動力上限 +1",
                    apCost = 2, cost = new Cost { silver = 20, materials = 6 }
                }
                : action;

        internal static string BuildingUpgradeSummary(string id, int nextLevel) => id switch
        {
            "council" when nextLevel == 2 => "解鎖擴建山門「小有規模」與整理門派紀錄",
            "council" => "解鎖擴建山門「一方大派」與「名門正宗」",
            "quarters" => $"升為 {nextLevel} 級：每座弟子廂房床位再 +2",
            "library" => $"升為 {nextLevel} 級：藏經閣每旬額外聲望 +1，門派底蘊更深",
            "infirmary" => $"升為 {nextLevel} 級：藥廬產出 +25%，療傷照護更見起色",
            "hall" => $"升為 {nextLevel} 級：祖師殿香火更盛，聲望產出 +25%",
            _ => $"升為 {nextLevel} 級：此建築每旬產出 +25%"
        };

        internal bool UpgradeBuilding(string id, string worker = HeroId)
        {
            int level = BuildingLevel(id);
            if (!IsUpgradeableBuilding(id) || level is <= 0 or >= 3) return false;
            float quality = AssignmentSystem.Predict(this, "build", worker).Quality;
            var (ap, cost) = BuildingUpgradeCost(id, quality, worker);
            if (AssignmentSystem.Block(this, worker, "build", ap) != null ||
                !CanPay(cost) || !TrySpendAp(ap, "upgrade_" + id)) return false;
            Pay(cost);
            SetValue(ref Story.buildingLevels, id, level + 1, false);
            AssignmentSystem.Commit(this, new[] { worker }, "build", ap);
            AssignmentSystem.Credit(this, worker, 2);
            return true;
        }

        internal void UpgradeCouncil(string worker = HeroId) => UpgradeBuilding("council", worker);

        internal void ToggleDelegate(DiscipleData disciple)
        {
            Story.delegateId = Story.delegateId == disciple.id ? null : disciple.id;
            ActionPoints = System.Math.Min(ActionPoints, ApMax);
        }

        public bool TrySpendAp(int cost, string reason)
        {
            if (cost < 0)
                throw new System.ArgumentOutOfRangeException(nameof(cost), reason);
            if (cost > ActionPoints)
                return false;
            ActionPoints -= cost;
            return true;
        }
        private static readonly string[] XunNames = { "上旬", "中旬", "下旬" };
        public int XunIndex => Day >= 21 ? 2 : Day >= 11 ? 1 : 0;
        public string XunName => XunNames[XunIndex];
        public string Date => $"開元{(Year == 1 ? "元" : ChineseNumber(Year))}年 {Months[Month - 1]}{XunName}";
        public string DateWithDay => Day <= 1 ? Date : $"開元{(Year == 1 ? "元" : ChineseNumber(Year))}年 {Months[Month - 1]}{(Day <= 10 ? "初" : "")}{ChineseNumber(Day)}";

        public GameState(GameData data)
        {
            Data = data;
            Year = data.Start.year;
            Month = data.Start.month;
            Silver = data.Start.silver;
            Food = data.Start.food;
            Reputation = data.Start.reputation;
            Story.materials = data.Start.materials > 0 ? data.Start.materials : 24;
            // Creation base: the sect's sword line starts C / B, every other line D / C; picks then stack on top.
            Protagonist.lines = RankSystem.ProtagonistSeed();
            Disciples = data.Disciples.Where(d => d.startInSect).Select(CloneDisciple).ToList();
            foreach (var disciple in Disciples)
            {
                AssignmentSystem.SetInitialGrade(this, disciple.id, disciple.id is "lin" or "xu" or "du" or "han" ? 2 : 1);
                EnsurePortrait(disciple);
                PortraitPool.Track(Story, disciple.portrait);
            }
            Buildings = new BuildingData[data.Start.slots.Length * CellsPerLot];
            for (int index = 0; index < data.Start.slots.Length; index++)
            {
                string id = data.Start.slots[index].buildingId;
                var building = data.Buildings.FirstOrDefault(b => b.id == id);
                if (building != null && (!building.unique || !Buildings.Contains(building)))
                    Buildings[index] = building;
            }

            foreach (var building in data.Buildings.Where(b => b.startBuilt && !Buildings.Contains(b)))
            {
                int index = System.Array.FindIndex(Buildings, 0, data.Start.slots.Length, placed => placed == null);
                if (index < 0)
                    break;
                Buildings[index] = building;
            }
            ActionPoints = ApMax;
        }

        public bool IsAvailable(BuildingData building) => building != null && building.scale <= SectScale &&
            BuildingCount(building) < BuildingLimit(building) && HasRoomFor(building); // v1129 L: real cell fit
        public bool CanPay(Cost cost, int extraSilver = 0) =>
            Silver >= cost.silver && Silver - cost.silver >= extraSilver && Food >= cost.food && Story.materials >= cost.materials;

        public void Pay(Cost cost, int extraSilver = 0)
        {
            Silver -= cost.silver + extraSilver;
            Food -= cost.food;
            Story.materials = System.Math.Max(0, Story.materials - cost.materials);
        }

        public void Apply(Yield effect) => Apply(effect, ReputationKind.Neutral);

        internal void Apply(Yield effect, ReputationKind kind)
        {
            Silver += effect.silver;
            Food += effect.food;
            GainReputation(effect.reputation, kind);
            Story.materials = System.Math.Max(0, Story.materials + effect.materials);
        }

        public MonthlyReport EndMonth()
        {
            var report = new MonthlyReport();
            bool monthClosing = XunIndex == 2; // 下旬結束時跨月
            report.Lines.Add($"{Date}結算");
            TickConstruction(report);
            TickResearch(report);
            var (mSilver, mFood, mRep, mMat, mUpkeep, mService) = BuildingMonth();
            // v1129: 1 turn = 1 旬 (10 days = 1/3 month). v1129 X: split recurring income/upkeep/rations into exact
            // thirds (XunShare) — the old Max(1, round(x/3)) turned 1/month into 3/month.
            int silver = System.Math.Max(0, XunShare(mSilver));
            int food = System.Math.Max(0, XunShare(mFood));
            int reputation = monthClosing ? mRep : 0;
            int materials = System.Math.Max(0, XunShare(mMat));
            int upkeep = System.Math.Max(0, XunShare(mUpkeep));
            int service = monthClosing ? mService : 0;
            if (service > 0) report.Lines.Add($"建築整修　銀兩 −{service}");
            Story.materials += materials;
            if (materials > 0) report.Lines.Add($"作坊材料　+{materials}");
            if (monthClosing)
            {
                M6MonthIncome(ref silver, ref food, report);
                DiplomacyMonth(report);
                RoutesMonth(report);
                HallsMonth(report);
                SiteMonth(report);
                if (Story.monthlyFood != 0 || Story.monthlySilver != 0)
                {
                    Food += Story.monthlyFood;
                    Silver += Story.monthlySilver;
                    report.Lines.Add($"去留約定　銀兩 {Story.monthlySilver:+0;-0;0}、糧食 {Story.monthlyFood:+0;-0;0}");
                    if (Story.monthlyTermsLeft > 0 && --Story.monthlyTermsLeft == 0)
                    {
                        Story.monthlyFood = Story.monthlySilver = 0;
                        report.Lines.Add("粟特商隊的三年押運之約已滿。");
                    }
                }
            }
            int consumed = System.Math.Max(0, XunShare(MonthlyRations));
            int paid = XunShare(MonthlyStipends);
            Silver += silver - upkeep - service - paid;
            Food += food - consumed;
            int fameBefore = Reputation;
            GainReputation(reputation, ReputationKind.Neutral);
            reputation = Reputation - fameBefore;
            report.Lines.Add($"建築收入　銀兩 {silver}、糧食 {food}、聲望 {reputation}");
            report.Lines.Add($"建築維護　銀兩 −{upkeep}");
            report.Lines.Add($"弟子口糧　糧食 −{consumed}");
            report.Lines.Add($"弟子俸祿　銀兩 −{paid}");
            if (Food < 0)
            {
                Food = 0;
                Reputation--;
                report.Lines.Add("糧食短缺，聲望下降 1。");
            }
            if (Silver < 0)
            {
                Silver = 0;
                Reputation--;
                report.Lines.Add("銀兩不敷，拖欠工錢，聲望下降 1。");
            }

            var previousSeason = Season;
            if (Day < 11) Story.day = 11;
            else if (Day < 21) Story.day = 21;
            else
            {
                Story.day = 1;
                if (++Month > 12)
                {
                    Month = 1;
                    Year++;
                    Protagonist.age++;
                }
            }
            string breakthrough = CheckMartialPath(true);
            if (!string.IsNullOrEmpty(breakthrough))
                report.Lines.Add(breakthrough);
            EvaluateTalentGrowth(report);
            ApplyRegionalResourceTurn(report);
            RecoverInjuries();
            AdvanceDispatches(report);
            SettlePersonLocations(report);
            EvaluateQuestlines();
            ActionPoints = ApMax;
            if (monthClosing)
            {
                TrainSandboxWorld();
                UpdatePrisonerLoyalty(report, () => UnityEngine.Random.value);
                RaidMonth(report);
                FactionMonth(report);
                PatronMonth(report);
                SandboxAiMonth(report);
            }
            SettlePendingShares(report); // v1129 T50: share bags left unassigned over a settlement → fallback
            T42ArtsMonth(report); // v1129 T42B: faction arts earned by seat conquest (full set) / 附庸 (SS only)
            report.Lines.Add($"行動力已恢復 {ActionPoints}／{ApMax}。");
            report.Lines.Add($"本旬結餘　銀兩 {Silver}、糧食 {Food}、聲望 {Reputation}");
            if (previousSeason != Season) SeasonChanged?.Invoke(Season, SeasonDate);
            return report;
        }

        private static string ChineseNumber(int number)
        {
            const string digits = "零一二三四五六七八九";
            if (number < 10)
                return digits[number].ToString();
            if (number < 100)
                return (number < 20 ? "" : digits[number / 10].ToString()) +
                    "十" + (number % 10 == 0 ? "" : digits[number % 10].ToString());
            if (number < 1000)
                return $"{digits[number / 100]}百" +
                    (number % 100 == 0 ? "" : (number % 100 < 10 ? "零" : "") +
                        (number % 100 is >= 10 and < 20 ? "一" : "") + ChineseNumber(number % 100));
            return string.Concat(number.ToString().Select(digit => digits[digit - '0']));
        }
    }
}
