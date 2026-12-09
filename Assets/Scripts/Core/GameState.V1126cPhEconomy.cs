using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    internal enum ResourceBreakdownKind
    {
        Flow,
        Count,
        Label
    }

    public sealed partial class GameState
    {
        private int MonthlyRations => Disciples.Count * Data.Start.foodPerDisciple;
        private int MonthlyStipends => Disciples.Sum(d => AssignmentSystem.RankOf(this, d.id).MonthlyStipend);
        private (int silver, int food) MonthlyHoldingIncome =>
            (ConqueredNodeCount * 4, ConqueredNodeCount * 2);

        private int MonthlyTradeIncome(MapFaction faction) =>
            HasTie(faction.id, Diplomacy.Trade) && !HasTie(faction.id, Diplomacy.Merged) &&
            MonthStamp >= RouteFlag("trade_first_" + faction.id) ? TradeIncomeOf(faction) : 0;

        private string TradeFirstDate(MapFaction faction)
        {
            int stamp = System.Math.Max(MonthStamp, RouteFlag("trade_first_" + faction.id));
            int year = (stamp - 1) / 12;
            return $"開元{(year == 1 ? "元" : ChineseNumber(year))}年 {Months[(stamp - 1) % 12]}";
        }

        private int TributeIncomeOf(MapFaction faction) =>
            Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp(faction.money / 600, 5, 30) *
                (100 + (Tie(faction.id)?.tributePct ?? 0)) / 100f), 5, 30);

        internal (string source, int value, ResourceBreakdownKind kind)[] MonthlyResourceBreakdown(int resource, bool includePatron = true)
        {
            var rows = new List<(string source, int value, ResourceBreakdownKind kind)>();
            var (silver, food, reputation, materials, upkeep, service) = BuildingMonth();
            int techSilver = silver, techFood = food;
            M6MonthIncome(ref techSilver, ref techFood, null);
            var (heldSilver, heldFood) = MonthlyHoldingIncome;
            if (resource == 0)
            {
                AddFlow("建築產出", silver);
                AddNonzeroFlow("藏經閣工藝", techSilver - silver - heldSilver);
                AddNonzeroFlow("據點上繳", heldSilver);
                foreach (var faction in WorldMapData.Load().Factions)
                {
                    if (HasTie(faction.id, Diplomacy.Trade) && !HasTie(faction.id, Diplomacy.Merged))
                    {
                        int trade = MonthlyTradeIncome(faction);
                        AddFlow(trade == 0 ? $"通商・{faction.Label}（{TradeFirstDate(faction)}起）" : $"通商・{faction.Label}", trade);
                    }
                    if (HasTie(faction.id, Diplomacy.Vassal) && !HasTie(faction.id, Diplomacy.Merged))
                        AddNonzeroFlow($"朝貢・{faction.Label}", TributeIncomeOf(faction));
                }
                AddHallEffects("silver");
                AddNonzeroFlow("山門地利", SiteMonthly.silver);
                AddNonzeroFlow("去留約定", Story.monthlySilver);
                AddFlow("建築維護", -upkeep);
                AddNonzeroFlow("建築整修", -service);
                AddFlow("弟子俸祿", -MonthlyStipends);
            }
            if (resource == 1)
            {
                AddFlow("建築產出", food);
                AddNonzeroFlow("藏經閣工藝", techFood - food - heldFood);
                AddNonzeroFlow("據點上繳", heldFood);
                AddHallEffects("food");
                AddNonzeroFlow("山門地利", SiteMonthly.food);
                AddNonzeroFlow("去留約定", Story.monthlyFood);
                AddFlow("弟子口糧", -MonthlyRations);
            }
            if (resource == 2)
            {
                int bMat = Mathf.Max(0, XunShare(materials));
                AddFlow("建築每旬產出", bMat);
                int resMat = RegionalResources.Where(r => PlayerOwnsResource(r.id)).Sum(r => r.materialsPerXun);
                AddNonzeroFlow("附屬資源點", resMat);
                rows.Add(("用途：營造屋舍・升級建築・擴建山門・鍛造兵甲", 0, ResourceBreakdownKind.Label));
            }
            if (resource == 3)
            {
                AddFlow("建築中立名氣", XunIndex == 2 ? ReputationEffect(reputation) : 0);
                AddNonzeroFlow("銀兩不足", Silver + MonthlyResourceBreakdown(0, false).Sum(row => row.value) < 0 ? -1 : 0);
                AddNonzeroFlow("糧食不足", Food + MonthlyResourceBreakdown(1, false).Sum(row => row.value) < 0 ? -1 : 0);
            }
            if (resource == 4)
            {
                int beds = Beds;
                int shigao = StrongholdPopulationBonus();
                int available = beds - AssignmentSystem.RankedCount(this);
                rows.Add(("現有門人（含軍師）", Disciples.Count, ResourceBreakdownKind.Count));
                rows.Add(("全門弟子廂房床位", beds - shigao, ResourceBreakdownKind.Count));
                if (shigao > 0)
                    rows.Add(($"轄下分城石高編制（{OwnedStrongholds().Length - 1}座）", shigao, ResourceBreakdownKind.Count));
                rows.Add((available < 0 ? "外門以上床位超編" : "外門以上床位尚餘",
                    Mathf.Abs(available), ResourceBreakdownKind.Count));
            }
            if (resource == 5)
            {
                AddFlow("旬末重置當旬餘額", -ActionPoints);
                rows.Add(("次旬行動力上限", ApMax, ResourceBreakdownKind.Count));
            }
            if (includePatron && resource is 0 or 1 && Patron is { } patron && Patronage(patron) is { } terms)
            {
                int delta = rows.Sum(row => row.value);
                int silverOnHand = Silver + (resource == 0 ? delta : MonthlyResourceBreakdown(0, false).Sum(row => row.value));
                int foodOnHand = Food + (resource == 1 ? delta : MonthlyResourceBreakdown(1, false).Sum(row => row.value));
                if (CanPayPatron(patron, terms, Mathf.Max(0, silverOnHand), Mathf.Max(0, foodOnHand)))
                    AddNonzeroFlow($"上繳・{patron.Label}", resource == 0 ? -terms.silver : -terms.food);
            }
            return rows.ToArray();

            void AddHallEffects(string key)
            {
                foreach (var (hall, _, effects) in MonthlyHallEffects())
                    AddNonzeroFlow(hall.name, effects.Where(effect => effect.key == key).Sum(effect => Mathf.RoundToInt(effect.value)));
            }

            void AddFlow(string source, int value) => rows.Add((source, value, ResourceBreakdownKind.Flow));

            void AddNonzeroFlow(string source, int value)
            {
                if (value != 0) AddFlow(source, value);
            }
        }
    }
}
