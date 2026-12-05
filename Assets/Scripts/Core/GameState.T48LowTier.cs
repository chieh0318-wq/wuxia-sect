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
        internal const string BookstallId = "road_bookstall", TempleId = "road_old_temple";

        /// <summary>One wired manual: the road event that offers it, its value (silver price or 0 for a check) and its source.</summary>
        internal sealed class Row
        {
            internal string art, channel, copiedFrom, status = Pending;
            internal int value;
        }

        /// <summary>Event weights (also in realms.json); both copied from 江畔琴叟 road_qin_elder weight 6.</summary>
        internal static readonly (string id, int weight, string copiedFrom, string status)[] Weights =
        {
            (BookstallId, 6, "road_qin_elder 江畔琴叟 weight 6（現有唯一給 B 秘笈的巡訪）", Pending),
            (TempleId, 6, "road_qin_elder 江畔琴叟 weight 6（現有唯一給 B 秘笈的巡訪）", Pending),
        };

        /// <summary>Price copied from 落難刀客「贈藥療傷」: the only existing choice that spends silver for a manual.</summary>
        internal const int BookstallPrice = 6;
        internal const string BookstallPriceSource = "road_wounded_swordsman「贈藥療傷」cost silver 6（現有唯一以銀兩換秘笈的選項）";
        /// <summary>破廟舊經 checks copy 江畔琴叟: 悟性 / 內力 checks, failure = 修習進度 0.5.</summary>
        internal const float TempleFailureProgress = .5f;
        internal const string TempleSource = "road_qin_elder「靜心聽曲」wit／「以內力相和」qi，失手 progress 0.5";

        private static Row Shop(string art) => new() { art = art, channel = BookstallId, value = BookstallPrice, copiedFrom = BookstallPriceSource };
        private static Row Temple(string art) => new() { art = art, channel = TempleId, value = 0, copiedFrom = TempleSource };

        /// <summary>
        /// 市集舊書攤 sells 鐵線拳 / 養心訣 (their existing 「秘笈：市集舊書攤」「秘笈：破廟舊經」 copy) and one generic B
        /// creation book per line that otherwise has no ordinary source; 破廟舊經 holds B 勢力絕學 that had no live source.
        /// </summary>
        internal static readonly Row[] Rows =
        {
            Shop("tiexian_quan"), Shop("yangxin_jue"), Shop("hengdao"), Shop("jinchuang"), Shop("fubing_qiang"),
            Shop("bigu_wan"), Shop("feihuang_shi"), Shop("guangang"), Shop("taxue"), Shop("husuan"), Shop("qutian"),
            Shop("sunmao"), Shop("yincai"),
            Temple("art_e59f9995"), Temple("art_8abe665a"), Temple("art_929b5bef"), Temple("art_edc50eb4"),
            Temple("art_c3d8ae35"), Temple("art_f4cfd6f9"),
        };

        internal static Row[] Pool(string roadId) => Rows.Where(row => row.channel == roadId && MartialArts.Find(row.art) != null).ToArray();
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
        /// A source grants a manual: first copy goes to the warehouse; a duplicate stays out and every outing member gets
        /// the on-claim 潛力 XP of its tier on its line (same amount as a claim, no cap／rank +1).
        /// </summary>
        internal string StoreOrConvertManual(string artId, IEnumerable<string> members)
        {
            var art = MartialArts.Find(artId);
            if (art == null) return "";
            if (!SectObtainedManual(artId)) return StoreRealmManual(artId);
            return DuplicateManualXp(art, members);
        }

        internal string DuplicateManualXp(MartialArt art, IEnumerable<string> members)
        {
            var people = (members ?? Array.Empty<string>()).Where(id => !string.IsNullOrEmpty(id)).Distinct().ToArray();
            string head = $"《{art.name}》秘笈門中已有，不再入庫";
            if (people.Length == 0) return $"{head}（此來源沒有出行的人，不發經驗）。";
            int xp = ManualClaimXp(art.tier);
            string lineName = EffectText.LineName(art.category);
            var parts = people.Select(id =>
            {
                var line = Array.Find(MemberLines(id), entry => entry?.id == art.category);
                if (line == null) return $"{SparName(id)}未習{lineName}，無從吸收";
                float applied = xp - RankSystem.AddCapProgress(line, xp, RankSystem.Index(RankSystem.NormalMaxCap));
                return $"{SparName(id)}因重複的《{art.name}》獲得 {applied:0.##} 點{lineName}潛力經驗";
            });
            return $"{head}：{string.Join("、", parts)}。";
        }

        /// <summary>Preview for the 「影響」 line of an outing choice that grants a manual.</summary>
        internal string ManualEffectPreview(string artId, IEnumerable<string> members)
        {
            var art = MartialArts.Find(artId);
            if (art == null || !SectObtainedManual(artId)) return $"《{art?.name ?? artId}》秘笈 ×1 入庫";
            return $"《{art.name}》門中已有：同行者各得{EffectText.LineName(art.category)}潛力經驗 +{ManualClaimXp(art.tier)}";
        }

        /// <summary>Road choices; the 市集舊書攤 / 破廟舊經 events put two pool manuals (rotating each 旬) before their fixed exit.</summary>
        internal RoadChoice[] RoadChoicesFor(RoadEvent road)
        {
            var fixedChoices = road?.choices ?? Array.Empty<RoadChoice>();
            var pool = T48ManualSources.Pool(road?.id);
            if (pool.Length == 0) return fixedChoices;
            int start = Math.Abs(XunStamp) % pool.Length;
            return Enumerable.Range(0, Math.Min(2, pool.Length)).Select(i => PoolChoice(pool[(start + i) % pool.Length], i))
                .Concat(fixedChoices).ToArray();
        }

        internal static RoadChoice PoolChoice(T48ManualSources.Row row, int slot)
        {
            var art = MartialArts.Find(row.art);
            string line = EffectText.LineName(art.category);
            var gain = new[] { new GameEffect { key = "art", @ref = art.id, value = 1 } };
            if (row.channel == T48ManualSources.BookstallId)
                return new RoadChoice
                {
                    label = $"購下《{art.name}》", type = "plain", text = $"{line} {art.tier} 級秘笈，攤主開價銀兩 {row.value}。",
                    cost = new Cost { silver = row.value },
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
