using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    // v1129 S2ECON: 經濟優勢勢力（粟特商團・揚州鹽幫・錢塘弄潮幫・博陵崔氏）、資源點歸屬與 AI 收入、客卿（具名受僱高手）。
    // Data: StreamingAssets/Data/economy.json. Notes: C:\Dev\wuxia-ops\v1129_notes_S2ECON.md.

    [Serializable] internal sealed class EconomyHouse
    {
        public string id;
        public int silverCap = 9000, baseIncome, tradeAccordSilver = 6, troopUpkeepDiv = 145, growthSilver = 18,
            maxKeqing, reserveMonths = 18, musterSilver, musterTroops, musterFloor = 600;
    }

    [Serializable] internal sealed class KeqingRules
    {
        public int hireFeeXun = 6, unpaidLeaveXun = 2, rehireCooldownXun = 12, employerFallCooldownXun = 18, aiPowerPerTier = 8;
    }

    [Serializable] internal sealed class KeqingProfile
    {
        public string id, name, title, rank, line, portrait, gender, desc;
        public int wage;
        internal int Tier => Mathf.Max(0, RankSystem.Index(rank));
        internal string LineName => MapSkillLine.Combat.TryGetValue(line ?? "", out var label) ? label : "武學";
    }

    [Serializable] internal sealed class EconomyCatalog
    {
        public int defaultSilverCap = 9000, aiMaterialsToSilverPct = 50, prestigeSectIncome = 12;
        public EconomyHouse[] houses;
        public KeqingRules keqingRules;
        public KeqingProfile[] keqing;
        public PatronageTerms[] courtExchange;
        public FrontierRule frontier;
    }

    /// <summary>邊防牽制: armies tied to the Tang frontier commit only <c>marchPct</c>% against 江湖 realms (AI vs AI).</summary>
    [Serializable] internal sealed class FrontierRule
    {
        public string[] factions;
        public int marchPct = 100;
    }

    /// <summary>A named 客卿 on an AI house's payroll (saved in <see cref="FactionCampaign.keqing"/>).</summary>
    [Serializable] public sealed class HiredKeqing
    {
        public string id, employer;
        public int hiredXun, unpaid, paidTotal;
    }

    /// <summary>"kq:&lt;keqing id&gt;" (may not be rehired yet) or "employer:&lt;faction id&gt;" (may not hire yet), until a 旬 stamp.</summary>
    [Serializable] public sealed class KeqingCooldown
    {
        public string id;
        public int until;
    }

    /// <summary>An AI realm that occupied a 無主 resource point (id = resource node id).</summary>
    [Serializable] public sealed class ResourceClaim
    {
        public string id, owner;
    }

    /// <summary>A 客卿 standing with the enemy in a turn battle (<see cref="BattleRequest.keqingFoes"/>).</summary>
    internal sealed class KeqingFoe
    {
        public string name, portrait, gender, line;
        public int tier;
    }

    public sealed partial class GameState
    {
        private static EconomyCatalog economyCatalog;
        internal static EconomyCatalog Economy => economyCatalog ??= M2Data.Load<EconomyCatalog>("economy");
        private static KeqingRules KeqingRule => Economy.keqingRules ?? new KeqingRules();
        internal static EconomyHouse EconomyHouseOf(string id) => Economy.houses?.FirstOrDefault(h => h != null && h.id == id);
        internal static bool IsEconomyHouse(string id) => EconomyHouseOf(id) != null;
        internal static KeqingProfile KeqingProfileOf(string id) => Economy.keqing?.FirstOrDefault(k => k != null && k.id == id);

        /// <summary>Monthly silver ceiling of an AI realm: 9000 for everyone except the four economy houses.</summary>
        internal static int SilverCap(string id) => EconomyHouseOf(id)?.silverCap ?? Mathf.Max(1, Economy.defaultSilverCap);

        /// <summary>名門香火／莊園: a small monthly income for prestige-minded 門派 (they stay rich in 名宿, not in 客卿).</summary>
        internal static int PrestigeIncome(MapFaction faction) =>
            faction != null && faction.type == "sect" && faction.aiPrimary == "prestige" ? Economy.prestigeSectIncome : 0;

        /// <summary>v1129 S2ECON: troops an AI realm marches against another AI realm (frontier armies send only part).</summary>
        internal static int JianghuMarch(FactionRealm realm)
        {
            var rule = Economy.frontier;
            int pct = rule?.factions != null && rule.factions.Contains(realm.id) ? Mathf.Clamp(rule.marchPct, 10, 100) : 100;
            return Mathf.Max(1, MarchingStrength(realm) * pct / 100);
        }

        // ── 資源點歸屬 ──

        /// <summary>
        /// Who collects a resource point: "player", an AI faction id, or "" (無主). Player raids win first, then an AI
        /// claim on a 無主 point, then the authored parent faction while it still holds the parent node, then whichever
        /// living realm holds that node now (an AI conquest carries the point with the city).
        /// </summary>
        internal string ResourceHolder(RegionalResourceNode res)
        {
            if (res == null) return "";
            if (PlayerOwnsResource(res.id)) return "player";
            var realms = FactionWorld.realms;
            if (realms == null) return res.parentFaction ?? "";
            var claim = FactionWorld.resourceClaims?.FirstOrDefault(c => c != null && c.id == res.id);
            if (claim != null && Active(Realm(claim.owner))) return claim.owner;
            if (!string.IsNullOrEmpty(res.parentFaction) && Realm(res.parentFaction)?.holdings?.Contains(res.parentNode) == true)
                return res.parentFaction;
            var occupier = realms.Where(r => Active(r) && r.holdings.Contains(res.parentNode))
                .OrderBy(r => FindFaction(r.id)?.Court == true ? 1 : 0).FirstOrDefault();
            return occupier?.id ?? "";
        }

        internal MapFaction ResourceHolderFaction(RegionalResourceNode res) => FindFaction(ResourceHolder(res));

        internal string ResourceHolderLabel(RegionalResourceNode res)
        {
            string holder = ResourceHolder(res);
            return holder == "player" ? "本門掌控" : holder == "" ? "無主" : NameOf(holder);
        }

        internal int ResourcePointsHeldBy(string factionId) => RegionalResources.Count(r => ResourceHolder(r) == factionId);

        // ── 每旬：AI 資源收入、無主資源點、客卿 ──

        /// <summary>Called every 旬 (from <see cref="ApplyRegionalResourceTurn"/>), after the player's own resource income.</summary>
        internal void EconomyXun(MonthlyReport report)
        {
            MigrateEconomyV1129(report);
            if (FactionWorld.realms == null) return;
            int matPct = Mathf.Clamp(Economy.aiMaterialsToSilverPct, 0, 100);
            foreach (var res in RegionalResources)
            {
                string holder = ResourceHolder(res);
                if (holder is "" or "player") continue;
                var realm = Realm(holder);
                if (!Active(realm)) continue;
                int silver = res.silverPerXun + res.materialsPerXun * matPct / 100;
                realm.silver += silver;
                realm.food += res.foodPerXun;
                FactionWorld.aiResourceSilver += silver;
            }
            ClaimOpenResources(report);
            KeqingXun(report);
        }

        private void ClaimOpenResources(MonthlyReport report)
        {
            foreach (var res in RegionalResources.Where(r => ResourceHolder(r) == ""))
            {
                if (UnityEngine.Random.value >= .05f) continue;
                var taker = FactionWorld.realms.Where(r => Active(r) && FindFaction(r.id) is { Court: false } &&
                        !HoldsNode(res.parentNode))
                    .Select(r => (realm: r, days: FactionMap.Route(FindFaction(r.id).seat, res.parentNode)?.Days ?? 999))
                    .Where(e => e.days <= 14).OrderBy(e => e.days).FirstOrDefault();
                if (taker.realm == null) continue;
                FactionWorld.resourceClaims = (FactionWorld.resourceClaims ?? Array.Empty<ResourceClaim>())
                    .Where(c => c != null && c.id != res.id)
                    .Append(new ResourceClaim { id = res.id, owner = taker.realm.id }).ToArray();
                report?.Lines.Add(Bulletin(taker.realm.id, $"{NameOf(taker.realm.id)}派人佔了無主的「{res.name}」。"));
            }
        }

        // ── 經濟勢力月結（由 FactionMonth 呼叫） ──

        /// <summary>Monthly silver change of an AI realm (replaces the flat seats×20 − troops/145 + 6×通商 of v1129 S).</summary>
        internal int RealmMonthlySilver(FactionRealm realm, int tradeAccords)
        {
            var faction = FindFaction(realm.id);
            var house = EconomyHouseOf(realm.id);
            int upkeep = realm.troops / Mathf.Max(1, house?.troopUpkeepDiv ?? 145);
            int trade = (house?.tradeAccordSilver ?? 6) * tradeAccords;
            int extra = house?.baseIncome ?? PrestigeIncome(faction);
            return realm.holdings.Length * 20 - upkeep + trade + extra;
        }

        /// <summary>Silver an AI growth step (defenses / martial / troops) costs; the economy houses build and pay dearer.</summary>
        internal static int GrowthSilver(string id) => EconomyHouseOf(id)?.growthSilver ?? 18;

        /// <summary>Economy houses turn spare silver into 養兵 (hired guards) once their 客卿 payroll reserve is covered.</summary>
        internal void EconomyMuster(FactionRealm realm, MapFaction faction)
        {
            var house = EconomyHouseOf(realm.id);
            if (house == null || house.musterSilver <= 0 || !Active(realm)) return;
            // 養兵 ceiling: twice the authored 門人, but at least musterFloor so a small 世家 can buy real guards.
            int ceiling = Mathf.Max(house.musterFloor, faction.disciples * 2);
            if (realm.troops >= ceiling || realm.silver < KeqingReserve(realm.id, 0) + house.musterSilver * 4) return;
            realm.silver -= house.musterSilver;
            realm.troops += house.musterTroops;
            FactionWorld.econMusters++;
        }

        // ── 客卿 ──

        internal HiredKeqing[] KeqingOf(string employer) =>
            (FactionWorld.keqing ?? Array.Empty<HiredKeqing>()).Where(k => k != null && k.employer == employer).ToArray();

        private int KeqingWages(string employer) => KeqingOf(employer).Sum(k => KeqingProfileOf(k.id)?.wage ?? 0);

        /// <summary>Silver an economy house keeps back before hiring more: <c>reserveMonths</c> of the payroll (3 旬 a month).</summary>
        private int KeqingReserve(string employer, int extraWage) =>
            (KeqingWages(employer) + extraWage) * XunPerMonth * Mathf.Max(1, EconomyHouseOf(employer)?.reserveMonths ?? 18);

        /// <summary>AI-vs-AI weight of a house's 客卿 (each tier step counts like 8 points of leader martial).</summary>
        internal int KeqingPower(string employer) =>
            KeqingOf(employer).Sum(k => (KeqingProfileOf(k.id)?.Tier ?? 0) * KeqingRule.aiPowerPerTier);

        private bool OnCooldown(string id) =>
            (FactionWorld.keqingCooldowns ?? Array.Empty<KeqingCooldown>()).Any(c => c != null && c.id == id && c.until > XunStamp);

        private void SetCooldown(string id, int xun)
        {
            FactionWorld.keqingCooldowns = (FactionWorld.keqingCooldowns ?? Array.Empty<KeqingCooldown>())
                .Where(c => c != null && c.id != id && c.until > XunStamp)
                .Append(new KeqingCooldown { id = id, until = XunStamp + xun }).ToArray();
        }

        private void RemoveKeqing(HiredKeqing hired)
        {
            FactionWorld.keqing = FactionWorld.keqing.Where(k => k != hired).ToArray();
            SetCooldown("kq:" + hired.id, KeqingRule.rehireCooldownXun);
        }

        /// <summary>The employer's 掌門 fell (seat lost, realm gone, master beaten, or its commander fell at a 山門): every 客卿 scatters.</summary>
        internal string KeqingEmployerFell(string employer, string why)
        {
            var list = KeqingOf(employer);
            SetCooldown("employer:" + employer, KeqingRule.employerFallCooldownXun);
            if (list.Length == 0) return null;
            foreach (var hired in list) RemoveKeqing(hired);
            FactionWorld.keqingScattered += list.Length;
            string names = string.Join("、", list.Select(k => KeqingProfileOf(k.id)?.name ?? k.id));
            return $"{NameOf(employer)}{why}，客卿{names}見勢不妙，各自散去。";
        }

        private void KeqingXun(MonthlyReport report)
        {
            var world = FactionWorld;
            world.keqing ??= Array.Empty<HiredKeqing>();
            var rules = KeqingRule;
            // 1. 雇主倒下 → 散去
            foreach (string employer in world.keqing.Select(k => k.employer).Distinct().ToArray())
            {
                var realm = Realm(employer);
                var faction = FindFaction(employer);
                string why = !Active(realm) ? "基業盡失"
                    : faction != null && (HoldsNode(faction.seat) || !realm.holdings.Contains(faction.seat)) ? "總舵失守"
                    : MasterDefeated(employer) && RouteFlag("keqing_fall_" + employer) == 0 ? "首領敗陣" : null;
                if (why == null) continue;
                if (why == "首領敗陣") SetRouteFlag("keqing_fall_" + employer, 1);
                string line = KeqingEmployerFell(employer, why);
                if (line != null) report?.Lines.Add(Bulletin(employer, line));
            }
            // 2. 每旬發餉；欠餉 unpaidLeaveXun 旬即離去
            foreach (var hired in world.keqing.OrderBy(k => k.hiredXun).ToArray())
            {
                var profile = KeqingProfileOf(hired.id);
                var realm = Realm(hired.employer);
                if (profile == null || realm == null) { world.keqing = world.keqing.Where(k => k != hired).ToArray(); continue; }
                if (realm.silver >= profile.wage)
                {
                    realm.silver -= profile.wage;
                    hired.paidTotal += profile.wage;
                    hired.unpaid = 0;
                    world.keqingWagesPaid += profile.wage;
                    continue;
                }
                if (++hired.unpaid < Mathf.Max(1, rules.unpaidLeaveXun)) continue;
                RemoveKeqing(hired);
                world.keqingLeftUnpaid++;
                report?.Lines.Add(Bulletin(hired.employer, $"{NameOf(hired.employer)}拖欠餉銀，客卿{profile.name}拂袖而去。"));
            }
            // 3. 經濟勢力雇用（每旬至多一家一人）
            foreach (var house in Economy.houses ?? Array.Empty<EconomyHouse>())
            {
                var realm = Realm(house.id);
                var seat = FindFaction(house.id)?.seat;
                if (!Active(realm) || !realm.holdings.Contains(seat) || HoldsNode(seat) || // 總舵 lost: nobody signs on
                    OnCooldown("employer:" + house.id) || KeqingOf(house.id).Length >= house.maxKeqing) continue;
                var taken = new HashSet<string>(world.keqing.Select(k => k.id));
                var pick = (Economy.keqing ?? Array.Empty<KeqingProfile>())
                    .Where(p => p != null && !taken.Contains(p.id) && !OnCooldown("kq:" + p.id))
                    .Where(p => realm.silver >= KeqingReserve(house.id, p.wage) + p.wage * rules.hireFeeXun)
                    .OrderBy(_ => UnityEngine.Random.value).FirstOrDefault(); // whoever is free and affordable
                if (pick == null) continue;
                realm.silver -= pick.wage * rules.hireFeeXun;
                world.keqing = world.keqing.Append(new HiredKeqing { id = pick.id, employer = house.id, hiredXun = XunStamp }).ToArray();
                world.keqingHired++;
                report?.Lines.Add(Bulletin(house.id,
                    $"{NameOf(house.id)}重金禮聘客卿{pick.name}（{pick.title}・{pick.LineName} {pick.rank}），每旬餉銀 {pick.wage}。"));
                break;
            }
        }

        /// <summary>A house's 客卿 as named front-line units of the 門派戰役 (山門 defence) — individual masters, not +N troops.</summary>
        internal WarUnit[] KeqingWarUnits(MapFaction foe)
        {
            if (foe == null) return Array.Empty<WarUnit>();
            return KeqingOf(foe.id).Select(k => KeqingProfileOf(k.id)).Where(p => p != null).Select(p =>
            {
                int t = p.Tier;
                return new WarUnit
                {
                    Id = "keqing:" + p.id, Name = "客卿　" + p.name, Portrait = p.portrait, Kind = TroopKind.Disciples,
                    Rear = false, Commander = false, Troops = 0, Capacity = 0,
                    BaseHealth = 90 + 15 * t, Attack = 18 + 4 * t, Defense = 4 + t, Speed = 15 + t
                };
            }).ToArray();
        }

        /// <summary>The same 客卿 for a turn battle at the house's own gate (they take the escort slots).</summary>
        internal KeqingFoe[] KeqingFoes(MapFaction foe)
        {
            if (foe == null) return Array.Empty<KeqingFoe>();
            return KeqingOf(foe.id).Select(k => KeqingProfileOf(k.id)).Where(p => p != null).Select(p => new KeqingFoe
            {
                name = "客卿・" + p.name, portrait = p.portrait, gender = p.gender, line = p.line, tier = p.Tier
            }).ToArray();
        }

        /// <summary>One-line roster for faction cards: "客卿：康六郎（A 刀）、…　銀庫 52000".</summary>
        internal string KeqingSummary(MapFaction faction)
        {
            if (faction == null) return null;
            var list = KeqingOf(faction.id);
            bool house = IsEconomyHouse(faction.id);
            if (!house && list.Length == 0) return null;
            string roster = list.Length == 0 ? "暫無" : string.Join("、", list.Select(k => KeqingProfileOf(k.id))
                .Where(p => p != null).Select(p => $"{p.name}（{FighterRank(FactionFighter(null, "客卿・" + p.name, p.portrait, p.gender, p.rank, p.line))} {p.LineName}）"));
            var realm = Realm(faction.id);
            return $"客卿　{roster}" + (house && realm != null ? $"　銀庫 {realm.silver}" : "");
        }

        // ── 舊存檔遷移 ──

        /// <summary>
        /// Once per save: economy-house treasuries that the old monthly clamp cut to 9000 get their authored 銀兩 back, and an
        /// old 外邦借兵 / 黑山 patronage (no longer 朝廷) is released with a notice.
        /// </summary>
        internal void MigrateEconomyV1129(MonthlyReport report)
        {
            if (RouteFlag("s2econ_v1") > 0) return;
            SetRouteFlag("s2econ_v1", 1);
            foreach (var realm in FactionWorld.realms ?? Array.Empty<FactionRealm>())
            {
                var faction = FindFaction(realm.id);
                if (faction != null && IsEconomyHouse(realm.id) && Active(realm)) realm.silver = Mathf.Max(realm.silver, faction.money);
            }
            if (!string.IsNullOrEmpty(Story.patronFaction) && Patronage(Patron) == null)
            {
                string label = Patron?.Label ?? Story.patronFaction;
                Story.patronFaction = null;
                report?.Lines.Add($"{label}已不屬朝廷，舊約書（借兵）作廢；朝廷今以互市換取資源與技術。");
            }
        }
    }
}
