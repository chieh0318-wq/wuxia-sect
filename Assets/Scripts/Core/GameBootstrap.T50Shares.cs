using System;
using System.Linq;

namespace Wuxia
{
    /// <summary>
    /// v1129 T50: the duplicate-manual share picker. It reuses the 庫房 list page (ShowCreation + CreationChoice, the same
    /// page as 傳授秘笈): one row per eligible person showing their current shares; buttons confirm, reset, or leave it to
    /// the fallback. Opened after an outing result closes, after the 旬 report, and from 庫房 → 秘笈.
    /// </summary>
    public sealed partial class GameBootstrap
    {
        /// <summary>Walks every pending bag, then runs <paramref name="done"/>.</summary>
        private void ShowPendingShares(Action done)
        {
            var bag = state.PendingShareBags.FirstOrDefault(entry => entry != null);
            if (bag == null || capturing)
            {
                if (ui.ModalOpen) ui.CloseModal(force: true);
                done?.Invoke();
                return;
            }
            ShowShareBag(bag, () => ShowPendingShares(done));
        }

        private void ShowShareBag(ManualShareBag bag, Action next)
        {
            var art = MartialArts.Find(bag.art);
            if (art == null)
            {
                state.ResolveShareBag(bag);
                next?.Invoke();
                return;
            }
            string line = EffectText.LineName(art.category);
            bool outing = bag.source == GameState.ShareOuting;
            int left = GameState.RemainingShares(bag);
            var lines = new[]
            {
                $"《{art.name}》秘笈門中已有，不再入庫；改得{line}經驗 {bag.shares} 份（{GameState.ShareText(bag.total)}）。",
                outing ? $"可分給這趟同行、且習{line}的人。" : $"可分給門中任何習{line}的人。",
                $"尚未分配 {left}／{bag.shares} 份。未分配的份數" +
                    (outing ? $"由同行且習{line}者平分。" : $"依門規給門中{line}階位最高者。")
            };
            ui.ShowCreation($"分配{line}經驗", lines, new (string, Action)[]
            {
                ("確認分配", () => Finish()),
                ("重新分配", () => { GameState.ResetShares(bag); ShowShareBag(bag, next); }),
                ("不分配（交由門規）", () => { GameState.ResetShares(bag); Finish(); })
            }, null);
            for (int i = 0; i < bag.eligible.Length; i++)
            {
                string id = bag.eligible[i];
                int n = bag.assigned != null && i < bag.assigned.Length ? bag.assigned[i] : 0;
                var skill = Array.Find(state.MemberLines(id), entry => entry?.id == art.category);
                ui.CreationChoice($"{state.SparName(id)}　已分 {n} 份（{n * bag.share} 點）",
                    $"{line} {skill?.rank}／潛力上限 {skill?.cap}　" + (left > 0 ? "點此再分 1 份" : "份數已分完"), null,
                    left > 0 ? () => { state.AssignShare(bag, id); ShowShareBag(bag, next); } : null,
                    icon: UiKit.SkillIcon(art.category));
            }

            void Finish()
            {
                string result = state.ResolveShareBag(bag);
                if (!capturing) state.Save();
                ui.Refresh(state);
                ui.Message(result);
                next?.Invoke();
            }
        }
    }
}
