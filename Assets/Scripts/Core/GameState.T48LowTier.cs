using System;
using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    /// <summary>
    /// v1129 T48 central table: low-tier (B) manuals wired into the 山道巡訪 bookstall (the game's only silver → manual
    /// entry point is a road choice) and the 破廟舊經 road visit. Every number is copied from an existing comparable and
    /// is 待裕傑確認; nothing here is a new balance value.
    /// </summary>
    internal static class T48ManualSources
    {
        internal const string Pending = "待裕傑確認";
        internal const string LegacyBookstallId = "road_bookstall";
        internal const string MartialStallId = "road_bookstall_martial", CraftsStallId = "road_bookstall_crafts";
        internal const string TempleId = "road_old_temple";
        internal const int BookstallWeight = 3; // 待裕傑確認：原書攤權重 6 由兩攤均分。

        internal static bool IsBookstall(string id) => id is MartialStallId or CraftsStallId;
        internal static string MigrateRoadId(string id) => id == LegacyBookstallId ? MartialStallId : id;

        /// <summary>One wired manual: the road event that offers it, its value (silver price or 0 for a check) and its source.</summary>
        internal sealed class Row
        {
            internal string art, channel, copiedFrom, status = Pending;
            /// <summary>v1129 T49: bookstall price of this row at a price tier (破廟 rows are a free check, 0).</summary>
            internal int Price(PriceTier pick = SelectedPriceTier) =>
                IsBookstall(channel) ? BookstallPrice(MartialArts.Find(art)?.tier, pick) : 0;
            /// <summary>Silver at the selected tier (what the UI／event text shows); 0 for 破廟.</summary>
            internal int value => Price();
        }

        /// <summary>Effective visit weights applied when the realm catalog loads.</summary>
        internal static readonly (string id, int weight, string copiedFrom, string status)[] Weights =
        {
            (MartialStallId, BookstallWeight, "原書攤權重 6／2", Pending),
            (CraftsStallId, BookstallWeight, "原書攤權重 6／2", Pending),
            (TempleId, 6, "road_qin_elder 江畔琴叟 weight 6（現有唯一給 B 秘笈的巡訪）", Pending),
        };

        /// <summary>Price copied from 落難刀客「贈藥療傷」: the only existing choice that spends silver for a manual.</summary>
        internal const int LegacyBookstallPrice = 6;
        internal const string BookstallPriceSource = "road_wounded_swordsman「贈藥療傷」cost silver 6（現有唯一以銀兩換秘笈的選項）";

        // ---- v1129 T49 書攤定價（待裕傑選）-------------------------------------------------------------------
        // Benchmark (T49PriceProbeV1129, balance-sim styles × 5 seeds, years 1–3): realized silver inflow ≈ 6 兩 per 旬
        // (median 6 each year; mean 6.2／6.2／6.3), recurring ledger gross 6／旬 (= 建築產出 18 per month), net ≈ 0.
        // Every tier is a multiple of that per-旬 income I = 6: price = k × I.
        internal const string PricePending = "待裕傑選";
        internal const int IncomePerXun = 6;
        internal enum PriceTier { Low = 0, Mid = 1, High = 2 }
        /// <summary>The one switch (待裕傑選): every bookstall price reads this tier. Default 中.</summary>
        internal const PriceTier SelectedPriceTier = PriceTier.Mid;
        /// <summary>B: 低 2 旬 (= 招收弟子 recruitCost 12)、中 3 旬 (= one month of 建築產出 18)、高 4 旬 (= 祖師殿 24).</summary>
        internal const int PriceBLow = 2 * IncomePerXun, PriceBMid = 3 * IncomePerXun, PriceBHigh = 4 * IncomePerXun;
        /// <summary>C sits one step under B: 低 1.5 旬 (= 田地／作坊 9)、中 2 旬 (= B 低)、高 3 旬 (= B 中).</summary>
        internal const int PriceCLow = 3 * IncomePerXun / 2, PriceCMid = 2 * IncomePerXun, PriceCHigh = 3 * IncomePerXun;

        /// <summary>Bookstall price for a manual tier: C uses the C table, everything else (B) the B table.</summary>
        internal static int BookstallPrice(string tier, PriceTier pick = SelectedPriceTier) => tier == "C"
            ? pick switch { PriceTier.Low => PriceCLow, PriceTier.High => PriceCHigh, _ => PriceCMid }
            : pick switch { PriceTier.Low => PriceBLow, PriceTier.High => PriceBHigh, _ => PriceBMid };
        internal const string T49PriceSource = "T49：每旬實收 6 兩 × 旬數（T49PriceProbeV1129）";
        /// <summary>破廟舊經 checks copy 江畔琴叟: 悟性 / 內力 checks, failure = 修習進度 0.5.</summary>
        internal const float TempleFailureProgress = .5f;
        internal const string TempleSource = "road_qin_elder「靜心聽曲」wit／「以內力相和」qi，失手 progress 0.5";

        private static Row Martial(string art) => new() { art = art, channel = MartialStallId, copiedFrom = T49PriceSource };
        private static Row Crafts(string art) => new() { art = art, channel = CraftsStallId, copiedFrom = T49PriceSource };
        private static Row Temple(string art) => new() { art = art, channel = TempleId, copiedFrom = TempleSource };

        /// <summary>v1129 T49: the 15 new C-tier 入門冊 (one per line); combat C on 破廟舊經, production C on the bookstall.</summary>
        internal static readonly string[] IntroC =
        {
            "c_changquan", "c_podao", "c_xiaoshan_rumen", "c_danwan", "c_dengshan_bu", "c_zhanzhuang", "c_bailagan", "c_wuyin_tiaoxi",
            "c_bencao", "c_wansan", "c_datie", "c_jizhang", "c_fentian", "c_hangtu_rumen", "c_mengxue",
        };

        /// <summary>
        /// v1129 T50: the second C-tier 入門冊 on each line (15). Placed the inverse of T49 so both pools carry both kinds:
        /// combat second C on the bookstall, production second C in the 破廟. Kept apart from <see cref="IntroC"/> so the
        /// T49 derivation checks stay on the first C.
        /// </summary>
        internal static readonly string[] IntroC2 =
        {
            "c2_duanda", "c2_guntang", "c2_huishen", "c2_jili", "c2_yuejian", "c2_bengqi", "c2_paigun", "c2_jiqing",
            "c2_tuina", "c2_jiantang", "c2_duanchui", "c2_shihuo", "c2_nongyan", "c2_shengmo", "c2_miaohong",
        };

        /// <summary>Any T49／T50 C 入門冊 (kept out of the sandbox NPC fallback kit).</summary>
        internal static bool IsIntroC(string id) => IntroC.Contains(id) || IntroC2.Contains(id);

        /// <summary>v1129 T49: B arts deliberately left out of both pools (story／personal／sect-signature), with the reason.</summary>
        internal static readonly (string art, string reason)[] Excluded =
        {
            ("xiaoshan13", "崤山劍門鎮派劍法；師父褚寒山、聶遠山、林照、許雁的招牌，接師承 SS《崤山十三劍・真解》"),
            ("xiaoshan_tuna", "崤山劍門入門吐納；holders 只有師父褚寒山（師父主線人物），無法判斷能否外流，待裕傑決定"),
            ("art_e5da5947", "劇本弟子羅小滿個人武藝（how：在山野裡學猴子打架）"),
            ("art_2c74da4c", "劇本弟子韓守拙個人武藝（how：藥房搗藥練出的拳勁）"),
            ("art_f34b3cd5", "劇本弟子裴秉個人武藝（how：以書法筆勢化劍）"),
            ("art_33e2bcfe", "劇本弟子裴秉個人武藝（how：讀書養氣的法子）"),
            ("art_ee1ea2e6", "劇本弟子崔鈺個人武藝（how：世家禮劍）"),
            ("art_9220adaa", "劇本弟子許雁個人武藝（how：袖中細針）"),
            ("art_c432cf89", "御史臺宇文嶠的判官筆點穴（NPC 專屬）"),
        };

        /// <summary>
        /// 市集舊書攤 sells 鐵線拳 / 養心訣 (their existing 「秘笈：市集舊書攤」「秘笈：破廟舊經」 copy) and one generic B
        /// creation book per line that otherwise has no ordinary source; 破廟舊經 holds B 勢力絕學 that had no live source.
        /// </summary>
        internal static readonly Row[] Rows =
        {
            Martial("tiexian_quan"), Martial("yangxin_jue"), Martial("hengdao"), Crafts("jinchuang"), Martial("fubing_qiang"),
            Crafts("bigu_wan"), Martial("feihuang_shi"), Crafts("guangang"), Martial("taxue"), Crafts("husuan"), Crafts("qutian"),
            Crafts("sunmao"), Crafts("yincai"),
            Temple("art_e59f9995"), Temple("art_8abe665a"), Temple("art_929b5bef"), Temple("art_edc50eb4"),
            Temple("art_c3d8ae35"), Temple("art_f4cfd6f9"),
            // v1129 T49: remaining generic creation B books → bookstall (通用／創角冊).
            Martial("kaibei_shou"), Martial("jiaodi"), Martial("qingping"), Martial("jinqian_biao"), Martial("zousuo_bu"), Martial("guixi"),
            Martial("qimei_gun"), Crafts("jiedu_san"), Crafts("sangma"),
            // v1129 T49: C 入門冊 — production C on the bookstall, combat C (old martial notes) in the 破廟.
            Crafts("c_bencao"), Crafts("c_wansan"), Crafts("c_datie"), Crafts("c_jizhang"), Crafts("c_fentian"), Crafts("c_hangtu_rumen"),
            Crafts("c_mengxue"),
            Temple("c_changquan"), Temple("c_podao"), Temple("c_xiaoshan_rumen"), Temple("c_danwan"), Temple("c_dengshan_bu"),
            Temple("c_zhanzhuang"), Temple("c_bailagan"), Temple("c_wuyin_tiaoxi"),
            // v1129 T50: second C — combat on the bookstall, production in the 破廟 (inverse of T49).
            Martial("c2_duanda"), Martial("c2_guntang"), Martial("c2_huishen"), Martial("c2_jili"), Martial("c2_yuejian"), Martial("c2_bengqi"),
            Martial("c2_paigun"), Martial("c2_jiqing"),
            Temple("c2_tuina"), Temple("c2_jiantang"), Temple("c2_duanchui"), Temple("c2_shihuo"), Temple("c2_nongyan"),
            Temple("c2_shengmo"), Temple("c2_miaohong"),
        };

        // v1168: 諸勢力 arts (破廟《不良人緝捕術》of 河南府) are left out of every pool.
        internal static Row[] Pool(string roadId) => Rows.Where(row => row.channel == MigrateRoadId(roadId) && MartialArts.Find(row.art) != null &&
            !GameState.IsMinorPowerArt(row.art)).ToArray();
    }

    public sealed partial class GameState
    {
        /// <summary>
        /// v1129 T48 「已有／已取得」: a copy is in the warehouse, or a member learned it in play (掌門 Protagonist.arts,
        /// any 在籍 disciple's learnedArts — claimed manuals, 奇遇／師承／突破 and 竹馬 startArts all land there), or a
        /// faction already issued it. 創角 picks (Protagonist.skills) and authored signatureSkills do not count.
        /// </summary>
        internal bool SectObtainedManual(string artId) =>
            !string.IsNullOrEmpty(artId) && (LegacySystem.GetInventory(Story, StoredManualPrefix + artId) > 0 ||
            (Protagonist.arts ?? Array.Empty<string>()).Contains(artId) ||
            Disciples.Any(member => (member?.learnedArts ?? Array.Empty<string>()).Contains(artId)) ||
            FactionUltimateIssued(artId));

        /// <summary>
        /// A source grants a manual: first copy goes to the warehouse; a duplicate stays out and the on-claim 潛力 XP of its
        /// tier (80／120／180, no cap／rank +1) becomes player-assigned shares (v1129 T50, <see cref="DuplicateManualXp"/>).
        /// </summary>
        internal string StoreOrConvertManual(string artId, string worker, IEnumerable<string> members)
        {
            var art = MartialArts.Find(artId);
            if (art == null || IsMinorPowerArt(art.id)) return ""; // v1168: no copy, no duplicate shares
            if (!SectObtainedManual(artId)) return StoreRealmManual(artId);
            return DuplicateManualXp(art, worker, members);
        }

        /// <summary>
        /// v1129 T50: an outing duplicate → shares for the members who went out AND train the line. With a live UI the bag
        /// waits for the picker; otherwise (sim／AI／audit) it is written at once by the T49 OutingCapRewards even split.
        /// </summary>
        internal string DuplicateManualXp(MartialArt art, string worker, IEnumerable<string> members)
        {
            var people = (members ?? Array.Empty<string>()).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToArray();
            if (people.Length == 0) return $"《{art.name}》秘笈門中已有，不再入庫（此來源沒有出行的人，不發經驗）。";
            return OfferShares(art, NewShareBag(art, ShareOuting, worker, people));
        }

        /// <summary>Preview for the 「影響」 line of an outing choice that grants a manual.</summary>
        internal string ManualEffectPreview(string artId, string worker, IEnumerable<string> members)
        {
            var art = MartialArts.Find(artId);
            if (art == null || !SectObtainedManual(artId)) return $"《{art?.name ?? artId}》秘笈 ×1 入庫";
            int total = ManualClaimXp(art.tier);
            string lineName = EffectText.LineName(art.category);
            return $"《{art.name}》門中已有：{lineName}經驗 {total / ManualShareXp} 份（{ShareText(total)}），由你分給同行且習{lineName}者（未分則平分）";
        }

        /// <summary>Road choices; the two bookstalls and 破廟舊經 put two pool manuals (rotating each 旬) before their fixed exit.</summary>
        internal RoadChoice[] RoadChoicesFor(RoadEvent road)
        {
            var fixedChoices = road?.choices ?? Array.Empty<RoadChoice>();
            var pool = T48ManualSources.Pool(road?.id);
            if (pool.Length == 0) return fixedChoices;
            int start = Math.Abs(XunStamp) % pool.Length;
            return Enumerable.Range(0, Math.Min(2, pool.Length)).Select(i => PoolChoice(pool[(start + i) % pool.Length], i))
                .Concat(fixedChoices).ToArray();
        }

        internal static RoadChoice PoolChoice(T48ManualSources.Row row, int slot,
            T48ManualSources.PriceTier pick = T48ManualSources.SelectedPriceTier)
        {
            var art = MartialArts.Find(row.art);
            string line = EffectText.LineName(art.category);
            var gain = new[] { new GameEffect { key = "art", @ref = art.id, value = 1 } };
            if (T48ManualSources.IsBookstall(row.channel))
                return new RoadChoice
                {
                    label = $"購下《{art.name}》", type = "plain", text = $"{line} {art.tier} 級秘笈，攤主開價銀兩 {row.Price(pick)}。",
                    cost = new Cost { silver = row.Price(pick) },
                    success = $"攤主拍去書上積塵，把《{art.name}》用油紙包好遞了過來。", successEffects = gain
                };
            return new RoadChoice
            {
                label = $"參讀殘經：《{art.name}》", type = "check", attr = slot == 0 ? "wit" : "qi",
                text = slot == 0 ? "撥開香灰，辨認殘頁上的字句。" : "依殘頁所記運氣一周，試其真偽。",
                success = $"殘頁雖缺了幾角，《{art.name}》的要訣卻還完整。你將它收進行囊帶回山門。",
                failure = "殘頁一碰便碎，只記下了零星幾句口訣。", successEffects = gain,
                failureEffects = new[] { new GameEffect { key = "progress", @ref = art.category, value = T48ManualSources.TempleFailureProgress } }
            };
        }
    }
}
