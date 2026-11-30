using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 L capture shots (muted, part of -wuxiaCapture; run alone with "-wuxiaCaptureOnly V1129L_"):
    /// 01 a fresh 草創 courtyard with the build menu open (用地 = occupied cells／36, every empty cell lit);
    /// 02 the same courtyard filled to 36／36, so the menu shows the 「用地不足…擴建山門可再開 N 塊地」 reason.
    /// </summary>
    public sealed partial class GameBootstrap
    {
        private (string filename, Action show)[] V1129LandCaptureSteps() => new (string, Action)[]
        {
            ("V1129L_01_build_menu_start.png", () => V1129LandCourtyard(fill: false)),
            ("V1129L_02_build_menu_full.png", () => V1129LandCourtyard(fill: true)),
        };

        private void V1129LandCourtyard(bool fill)
        {
            CleanupV1125PaCapture();
            ui.CloseStoryBeat();
            ui.CloseModal(force: true);
            var next = new GameState(data);
            next.Protagonist.name = "蕭寒舟";
            if (fill)
            {
                var filler = data.Buildings.First(b => b.id == "vegetable");
                for (int i = 0; i < next.Buildings.Length; i++)
                    if (next.CanPlaceInCells(i, filler)) next.Buildings[i] = filler;
            }
            next.Apply(new Yield { silver = 500, food = 200 });
            next.GrantAp(5);
            EnterCourtyard(next, false);
            controls.enabled = false;
            int empty = Enumerable.Range(0, state.Buildings.Length).Count(i => state.PlotUnlocked(i)) - state.LandUsed;
            Debug.Log($"[Capture] V1129 L fill={fill} land {state.LandUsed}/{state.LandCapacity} emptyCells={empty} " +
                $"available=[{string.Join(",", data.Buildings.Where(state.IsAvailable).Select(b => b.name))}]");
            if (state.LandCapacity != 36 || (fill ? state.LandUsed != 36 : empty <= 0))
                throw new InvalidOperationException("v1129 L land numbers unexpected.");
            if (fill)
            {
                // BeginBuild refuses a full courtyard; show the menu directly so the reasons are visible.
                choosingBuilding = true;
                buildAction = data.Actions.First(action => action.type == "build");
                buildChoice = null;
                ShowBuildMenu();
            }
            else BeginBuild(data.Actions.First(action => action.type == "build"));
        }
    }
}
