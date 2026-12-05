using System;
using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    /// <summary>
    /// v1129 T50: a duplicate manual's claim XP (80／120／180) turned into shares the player assigns. Persisted in the save
    /// (old saves: missing field = nothing pending). <see cref="eligible"/> and <see cref="assigned"/> are parallel arrays.
    /// </summary>
    [Serializable]
    public sealed class ManualShareBag
    {
        /// <summary>Art id; "outing" (同行且習該路者) or "faction" (征服／附庸／併入: 門中習該路者); the outing worker.</summary>
        public string art, source, worker, lastAssignee;
        /// <summary>Claim XP total of the tier, XP per share, number of whole shares (total / share).</summary>
        public int total, share, shares;
        /// <summary>Settlements this bag has already waited through (resolved by the fallback at the second).</summary>
        public int settlements;
        public string[] eligible = Array.Empty<string>();
        public int[] assigned = Array.Empty<int>();
    }

    public sealed partial class StoryProgress
    {
        /// <summary>v1129 T50: duplicate-manual XP shares waiting for the player (empty in old saves).</summary>
        public ManualShareBag[] manualShareBags = Array.Empty<ManualShareBag>();
    }

    public sealed partial class GameState
    {
        internal const string ShareOuting = "outing", ShareFaction = "faction";
        internal const string SharePending = "待裕傑確認";

        /// <summary>
        /// XP per share (待裕傑確認): the existing smallest 潛力 step, <see cref="RankSystem.CapProgressMaxFor"/>(E→D) = 40.
        /// No existing 20 was found in code／data. 80 → 2 shares, 120 → 3, 180 → 4 with a remainder of 20 that rides on the
        /// last share (or joins the fallback if the last share is not assigned).
        /// </summary>
        internal static int ManualShareXp => RankSystem.CapProgressMaxFor(0);
        internal const string ManualShareSource = "RankSystem.CapProgressMaxFor(0)：潛力上限 E→D 所需 40（遊戲現有最小的一階潛力經驗）";

        /// <summary>True only when a live game UI can host the share picker; sims, audits and captures stay false → fallback.</summary>
        internal static bool ShareUiLive;

        internal ManualShareBag[] PendingShareBags => Story.manualShareBags ??= Array.Empty<ManualShareBag>();

        internal static int ShareRemainder(ManualShareBag bag) => bag.total - bag.shares * bag.share;
        internal static int RemainingShares(ManualShareBag bag) => bag.shares - (bag.assigned ?? Array.Empty<int>()).Sum();

        internal static string ShareText(int total)
        {
            int share = ManualShareXp, rest = total % share;
            return $"每份 {share}，共 {total}" + (rest > 0 ? $"；末一份另含餘數 {rest}" : "");
        }

        /// <summary>A bag for a duplicate: eligible = members of <paramref name="pool"/> who train the art's line (lineless excluded).</summary>
        internal ManualShareBag NewShareBag(MartialArt art, string source, string worker, IEnumerable<string> pool)
        {
            int total = ManualClaimXp(art.tier), share = ManualShareXp;
            var eligible = (pool ?? Array.Empty<string>()).Where(id => !string.IsNullOrEmpty(id)).Distinct()
                .Where(id => Array.Exists(MemberLines(id), line => line?.id == art.category)).ToArray();
            return new ManualShareBag
            {
                art = art.id, source = source, worker = worker, total = total, share = share, shares = total / share,
                eligible = eligible, assigned = new int[eligible.Length]
            };
        }

        /// <summary>征服／附庸／併入 recipients: every 在籍 member (掌門 first, then the roster — the 庫房 picker's order).</summary>
        internal IEnumerable<string> SectShareMembers() => new[] { HeroId }.Concat(Disciples.Where(d => d != null).Select(d => d.id));

        /// <summary>
        /// A duplicate from a faction (conquest／附庸／併入): shares for any in-sect member who trains the line. Without a
        /// live picker the default goes to the member highest on that line (see <see cref="ShareDefaultRecipient"/>).
        /// </summary>
        internal string FactionDuplicateXp(MartialArt art) => OfferShares(art, NewShareBag(art, ShareFaction, null, SectShareMembers()));

        /// <summary>Queues the bag for the picker (live UI) or settles it at once with the fallback (sim／AI／audit).</summary>
        private string OfferShares(MartialArt art, ManualShareBag bag)
        {
            string head = $"《{art.name}》秘笈門中已有，不再入庫";
            string lineName = EffectText.LineName(art.category);
            if (bag.eligible.Length == 0)
                return $"{head}：{(bag.source == ShareOuting ? "同行者" : "門中")}無人習{lineName}，{bag.total} 點經驗無人可得。";
            if (!ShareUiLive) return ResolveShareBag(bag);
            Story.manualShareBags = PendingShareBags.Append(bag).ToArray();
            string who = bag.source == ShareOuting ? "同行且習" + lineName + "者" : "門中習" + lineName + "者";
            return $"{head}：改得{lineName}經驗 {bag.shares} 份（{ShareText(bag.total)}），待你分給{who}（{string.Join("、", bag.eligible.Select(SparName))}）。";
        }

        internal bool AssignShare(ManualShareBag bag, string id)
        {
            int index = Array.IndexOf(bag.eligible, id);
            if (index < 0 || RemainingShares(bag) <= 0) return false;
            bag.assigned[index]++;
            bag.lastAssignee = id;
            return true;
        }

        internal static void ResetShares(ManualShareBag bag)
        {
            bag.assigned = new int[bag.eligible.Length];
            bag.lastAssignee = null;
        }

        /// <summary>
        /// Faction default (待裕傑確認): the eligible member whose line rank is highest — the 「依技能階位排序」 order of the
        /// 專才 picker — ties keep the 庫房 order (掌門 first, then the roster). No new scoring.
        /// </summary>
        internal string ShareDefaultRecipient(ManualShareBag bag)
        {
            string category = MartialArts.Find(bag.art)?.category;
            return bag.eligible.Select((id, order) => (id, order, rank: RankSystem.Index(Array.Find(MemberLines(id), l => l?.id == category)?.rank)))
                .OrderByDescending(entry => entry.rank).ThenBy(entry => entry.order).Select(entry => entry.id).FirstOrDefault();
        }

        /// <summary>
        /// Writes the bag: assigned shares (the last share carries the remainder), then every unassigned share via the
        /// fallback — outing: the T49 OutingCapRewards even split (<see cref="OutingShare"/>) among the eligible; faction: all
        /// to <see cref="ShareDefaultRecipient"/>. Same ceilings as T49 (掌門 SS, disciple A+). Removes the bag from pending.
        /// </summary>
        internal string ResolveShareBag(ManualShareBag bag)
        {
            Story.manualShareBags = PendingShareBags.Where(entry => entry != bag).ToArray();
            var art = MartialArts.Find(bag.art);
            if (art == null) return "";
            string lineName = EffectText.LineName(art.category);
            string head = $"《{art.name}》秘笈門中已有，不再入庫";
            if (bag.eligible == null || bag.eligible.Length == 0)
                return $"{head}：{(bag.source == ShareOuting ? "同行者" : "門中")}無人習{lineName}，{bag.total} 點經驗無人可得。";
            var assigned = bag.assigned != null && bag.assigned.Length == bag.eligible.Length ? bag.assigned : new int[bag.eligible.Length];
            int remaining = bag.shares - assigned.Sum(), remainder = ShareRemainder(bag);
            bool remainderAssigned = remaining == 0 && remainder > 0 && bag.eligible.Contains(bag.lastAssignee);
            int pot = remaining * bag.share + (remainderAssigned ? 0 : remainder);

            var parts = new List<string>();
            if (assigned.Any(n => n > 0))
            {
                int assignedXp = assigned.Sum() * bag.share + (remainderAssigned ? remainder : 0);
                var given = bag.eligible.Select((id, i) => (id, n: assigned[i])).Where(entry => entry.n > 0).Select(entry =>
                {
                    int xp = entry.n * bag.share + (remainderAssigned && entry.id == bag.lastAssignee ? remainder : 0);
                    string extra = remainderAssigned && entry.id == bag.lastAssignee ? $"，含餘數 {remainder}" : "";
                    string note = Grant(entry.id, xp);
                    return $"{SparName(entry.id)} {entry.n} 份（{xp} 點{extra}{(note.Length > 0 ? "，" + note : "")}）";
                });
                parts.Add($"玩家將 {assigned.Sum()} 份{lineName}經驗（每份 {bag.share}，共 {assignedXp}）分給 {string.Join("、", given)}");
            }
            if (pot > 0)
            {
                string count = remaining > 0 ? $" {remaining} 份" : "末份餘數";
                if (bag.source == ShareFaction)
                {
                    string top = ShareDefaultRecipient(bag);
                    var line = Array.Find(MemberLines(top), l => l?.id == art.category);
                    parts.Add($"未分配的{count}（共 {pot} 點）依門規給門中{lineName}階位最高的 {SparName(top)}（{line?.rank}）{Paren(Grant(top, pot))}");
                }
                else if (bag.eligible.Length == 1)
                    parts.Add($"未分配的{count}（共 {pot} 點）依門規全數給 {SparName(bag.eligible[0])}{Paren(Grant(bag.eligible[0], pot))}");
                else
                    parts.Add($"未分配的{count}（共 {pot} 點）依門規平分給同行且習{lineName}者：" + string.Join("、", bag.eligible.Select(id =>
                    {
                        int share = OutingShare(pot, bag.worker, bag.eligible, id);
                        return $"{SparName(id)} {share}{Paren(Grant(id, share))}";
                    })));
            }
            return $"{head}：{string.Join("；", parts)}。";

            // Writes the XP (T49 ceilings) and returns a note only when the ceiling ate part of it.
            string Grant(string id, int xp)
            {
                var line = Array.Find(MemberLines(id), l => l?.id == art.category);
                if (line == null || xp <= 0) return "";
                float applied = xp - RankSystem.AddCapProgress(line, xp, RankSystem.Index(OutingCeiling(id)));
                return applied < xp ? $"可用 {applied:0.##}" : "";
            }
            static string Paren(string note) => string.IsNullOrEmpty(note) ? "" : $"（{note}）";
        }

        /// <summary>旬 settlement: a bag that already waited through one settlement is written by the fallback.</summary>
        internal void SettlePendingShares(MonthlyReport report)
        {
            foreach (var bag in PendingShareBags.ToArray())
            {
                if (bag == null) continue;
                if (bag.settlements++ < 1) continue;
                report.Lines.Add("（逾旬未分配）" + ResolveShareBag(bag));
            }
            Story.manualShareBags = PendingShareBags.Where(bag => bag != null).ToArray();
        }
    }
}
