#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class T52AuditV1129
    {
        public static void RarePill()
        {
            var data = GameData.Load();
            bool doubled = true;
            foreach (var (rank, level) in new[] { ("C", 1), ("B", 1), ("C", 2) })
            {
                var plain = Craft(rank, level, false);
                var manual = Craft(rank, level, true);
                Debug.Log($"T52 alchemy rank={rank} hall={level} plain={plain} manual={manual}");
                Check(plain.rare == (rank == "B" || level == 2 ? 1 : 0), "existing rare pill threshold");
                Check(manual.common == plain.common && manual.secondCommon == plain.secondCommon, "common yields unchanged");
                Check(plain.rare == plain.secondRare && manual.rare == manual.secondRare, "second craft has same yield");
                doubled &= manual.rare == plain.rare * 2;
            }

            Check(doubled, "manual doubles only qualified rare yield");

            (int rare, int common, int secondRare, int secondCommon) Craft(string rank, int level, bool knows)
            {
                var state = new GameState(data);
                state.Protagonist.lines = new[] { new SkillLine { id = "alchemy", rank = rank, cap = rank } };
                if (knows) state.Protagonist.arts = new[] { "ss_jindan" };
                var hall = HallCatalog.Data.halls.Single(h => h.functions.Any(f => f.id == "alchemy"));
                state.Story.flags = new[] { new StoryValue { id = "hall_" + hall.id, value = level } };
                var action = new HallFunction { id = "alchemy" };
                var first = Run();
                state.EndMonth();
                var second = Run();
                return (first.rare, first.common, second.rare, second.common);

                (int rare, int common) Run()
                {
                    state.Story.inventory = Array.Empty<StoryValue>();
                    state.RunHallFunction(hall, action, null, GameState.HeroId);
                    return (LegacySystem.GetInventory(state.Story, "item_jiuzhuan"),
                        LegacySystem.GetInventory(state.Story, "item_jinchuang"));
                }
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("T52: " + message);
        }
    }
}
#endif
