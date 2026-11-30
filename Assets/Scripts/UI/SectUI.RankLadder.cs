using System;
using System.Linq;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        internal void ShowRankLadder(GameState state, Action back)
        {
            void Close()
            {
                AssignmentBack = null;
                CloseModal(force: true);
                back?.Invoke();
            }
            ShowCreation("門中位階", new[] { "派遣、生產與戰鬥可累積貢獻。升階由玩家決定，貢獻保留。" },
                new[] { ("返回", (Action)Close) }, null);
            foreach (var rank in AssignmentSystem.Ladder)
                CreationChoice(rank.Name, $"累積貢獻 {rank.Contribution}　能力 +{rank.Ability}", null, null);
            CreationChoice(AssignmentSystem.Head.Name, "每人每旬行動與建設各 1 次，兼程者各 2 次。", null, null);
            foreach (var member in state.Disciples.OrderByDescending(d => AssignmentSystem.Contribution(state, d.id)))
            {
                string id = member.id;
                var rank = AssignmentSystem.RankOf(state, id);
                int grade = AssignmentSystem.Grade(state, id);
                string next = grade + 1 < AssignmentSystem.Ladder.Length
                    ? $"　升{AssignmentSystem.Ladder[grade + 1].Name}須 {AssignmentSystem.Ladder[grade + 1].Contribution}" : "";
                CreationChoice($"{member.name}　{rank.Name}", $"貢獻 {AssignmentSystem.Contribution(state, id)}{next}　{AssignmentSystem.PromotionBlock(state, id)}", null,
                    AssignmentSystem.CanPromote(state, id) ? (Action)(() =>
                    {
                        AssignmentSystem.Promote(state, id);
                        ShowRankLadder(state, back);
                    }) : null);
            }
            AssignmentBack = Close;
        }
    }
}
