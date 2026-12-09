using System;
using System.Linq;

namespace Wuxia
{
    public sealed partial class GameState
    {
        internal const string StoredManualPrefix = "manual:";
        internal static readonly (string id, int hp, int qi, int injury)[] SectMedicines =
        {
            ("item_jiuzhuan", 120, 60, 99),
            ("item_jinchuang", 90, 0, 1),
        };

        internal string StoreInventoryGear(GearItem item)
        {
            RecordMythicGear(item);
            Story.armoury = (Story.armoury ?? Array.Empty<GearItem>()).Append(item).ToArray();
            MarkNewGear(1);
            return $"【{item.grade}】{item.name}收入庫房。";
        }

        internal string StoreRealmManual(string artId)
        {
            var art = MartialArts.Find(artId);
            // v1168: 諸勢力 arts never reach 本門's warehouse, whatever the source.
            if (art == null || IsMinorPowerArt(art.id)) return "";
            LegacySystem.AddInventory(Story, StoredManualPrefix + artId, 1);
            return $"《{art.name}》秘笈 ×1 收入庫房。";
        }

        internal static string ManualRequiredRank(string tier) => tier switch
        {
            "SSS" => "SS", "SS" or "S+" => "S", "S" or "A+" => "A",
            "A" => "B", "B" => "C", "C" => "D", "D" => "E", _ => null
        };

        internal string StoredManualBlock(string memberId, string artId)
        {
            if (LegacySystem.GetInventory(Story, StoredManualPrefix + artId) <= 0) return "庫房沒有這份秘笈。";
            var art = MartialArts.Find(artId);
            if (ManualReaderBlock(memberId, art) is string refusal) return refusal;
            var line = Array.Find(MemberLines(memberId), entry => entry?.id == art.category);
            // v1129 T48: E/D/C/B manuals have no line-rank threshold (XP only); A and above keep the T-47 table.
            string required = ManualGated(art.tier) ? ManualRequiredRank(art.tier) : null;
            return line != null && required != null && RankSystem.Index(line.rank) < RankSystem.Index(required)
                ? $"{EffectText.LineName(art.category)}需達 {required}（目前 {line.rank}），秘笈仍存庫房。"
                : null;
        }

        /// <summary>
        /// v1129 T48: only A and above are gated by the T-47 line-rank table.
        /// v1168 (裕傑 12/10): no tier grants cap +1 / rank +1 any more — every manual gives only its claim XP.
        /// </summary>
        internal static bool ManualGated(string tier) => RankSystem.Index(tier) >= RankSystem.Index("A");

        /// <summary>On-claim 潛力 XP by tier (T-46): S and above 180, A／A+ 120, everything lower (E/D/C/B) 80.</summary>
        internal static int ManualClaimXp(string tier)
        {
            int index = RankSystem.Index(tier);
            return index >= RankSystem.Index("S") ? 180 : index >= RankSystem.Index("A") ? 120 : 80;
        }

        internal string AssignStoredManual(string memberId, string artId)
        {
            string key = StoredManualPrefix + artId;
            if (StoredManualBlock(memberId, artId) is string block) return block;
            var art = MartialArts.Find(artId);
            bool gated = ManualGated(art.tier);
            // v1129 T48 / v1168: every tier only records the art (no cap／rank +1); the XP below is the whole reward.
            string refusal = "此人已習得此藝，秘笈仍存庫房。";
            if (gated ? !GrantManual(memberId, art, out refusal) : !RecordRewardArt(art, memberId)) return refusal;

            LegacySystem.AddInventory(Story, key, -1);
            SyncProductionMastery(memberId);
            var line = Array.Find(MemberLines(memberId), entry => entry?.id == art.category);
            string learned = $"習得《{art.name}》";
            if (line == null) return learned;
            return learned + ApplyManualClaimXp(memberId, line, art);
        }

        /// <summary>
        /// The on-claim 潛力 XP of a manual (<see cref="ManualClaimXp"/>, unchanged amounts) added to the reader's line;
        /// returns the 「（…上限經驗 +N…）」 note. Shared by warehouse claims and direct learning (v1168).
        /// </summary>
        private string ApplyManualClaimXp(string memberId, SkillLine line, MartialArt art)
        {
            int capXp = ManualClaimXp(art.tier);
            string oldCap = line.cap;
            string oldRank = line.rank;
            if (RankSystem.IsCombat(art.category))
            {
                RankSystem.AddCapProgress(line, capXp, RankSystem.Index(RankSystem.NormalMaxCap));
            }
            else
            {
                RankSystem.AddLifeCapProgress(line, capXp);
                FlushLifeBank(memberId, art.category);
            }
            string lineName = EffectText.LineName(art.category);
            string capNote = line.cap != oldCap ? $"，上限升至 {line.cap}" : "";
            string burstNote = line.rank != oldRank ? $"（厚積薄發，逕升至 {line.rank} 階！）" : "";
            return $"（{lineName}上限經驗 +{capXp}{capNote}{burstNote}）";
        }
    }
}
