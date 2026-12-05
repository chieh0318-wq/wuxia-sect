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
            return $"【{item.grade}】{item.name}收入庫房。";
        }

        internal string StoreRealmManual(string artId)
        {
            var art = MartialArts.Find(artId);
            if (art == null) return "";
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

        /// <summary>v1129 T48: only A and above are gated by the T-47 line-rank table and grant cap +1 / rank +1.</summary>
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
            // v1129 T48: low-tier manuals only record the art (no cap／rank +1); the XP below is their whole reward.
            string refusal = "此人已習得此藝，秘笈仍存庫房。";
            if (gated ? !GrantManual(memberId, art, out refusal) : !RecordRewardArt(art, memberId)) return refusal;

            LegacySystem.AddInventory(Story, key, -1);
            SyncProductionMastery(memberId);
            var line = Array.Find(MemberLines(memberId), entry => entry?.id == art.category);
            string learned = $"習得《{art.name}》";
            if (line == null) return learned;

            int capXp = ManualClaimXp(art.tier);
            float applied = capXp - RankSystem.AddCapProgress(line, capXp, RankSystem.Index(RankSystem.NormalMaxCap));
            string lineName = EffectText.LineName(art.category);
            if (!gated)
                return $"{learned}（{lineName}潛力 +{applied:0.##}；低階秘笈只加經驗，潛力上限與品級不變）";
            return applied > 0 ? $"{learned}（{lineName}潛力 +{applied:0.##}）" : learned;
        }
    }
}
