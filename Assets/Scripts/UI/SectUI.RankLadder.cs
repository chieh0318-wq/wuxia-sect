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
            string Seats(int grade)
            {
                int used = state.Disciples.Count(d => AssignmentSystem.Grade(state, d.id) == grade);
                return $"{AssignmentSystem.Ladder[grade].Name} {used}／{AssignmentSystem.SeatLimit(state, grade)}";
            }

            ShowCreation("門中位階", new[]
            {
                "各位階每人每旬行動與建設各 1 次。兼程者各 2 次。",
                "晉升所需累積貢獻　" + string.Join("　", AssignmentSystem.Ladder.Select(r => $"{r.Name} {r.Contribution}")),
                "位階能力加成　" + string.Join("　", AssignmentSystem.Ladder.Where(r => r.Ability > 0).Select(r => $"{r.Name} +{r.Ability}")) + "。升階後保留貢獻。",
                "現有名額　" + string.Join("　", Enumerable.Range(1, 4).Select(Seats)) + "　記名弟子不限",
                $"外門以上床位 {AssignmentSystem.RankedCount(state)}／{state.Beds}"
            }, new[] { ("返回", (Action)Close) }, null);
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
