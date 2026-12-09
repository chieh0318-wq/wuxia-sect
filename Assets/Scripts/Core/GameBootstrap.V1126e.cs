using System;
using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    internal readonly struct AdvisorTodo
    {
        public readonly string Text;
        public readonly bool FreeAction;
        public readonly bool Urgent;
        public readonly Action Jump;

        public AdvisorTodo(string text, bool freeAction, bool urgent, Action jump)
        {
            Text = text;
            FreeAction = freeAction;
            Urgent = urgent;
            Jump = jump;
        }
    }

    public sealed partial class GameBootstrap
    {
        internal List<AdvisorTodo> CollectTurnTodos()
        {
            var list = new List<AdvisorTodo>();
            if (state == null) return list;

            if (state.Story.sectRaid != null)
                list.Add(new AdvisorTodo("敵派來犯山門，速往地圖佈防", false, true, ToggleWorldMap));

            if (state.PendingDiploEvent != null)
                list.Add(new AdvisorTodo(
                    $"【外交急報】{state.PendingDiploEvent.title}（{state.PendingDiploTarget?.Label ?? "他派"}）待決",
                    true, true, OpenPendingDiploEvent));

            int prisoners = state.GatePrisoners.Count(p => p.Available);
            if (prisoners > 0)
                list.Add(new AdvisorTodo($"山門俘虜 {prisoners} 人待發落", true, false, ShowGatePrisoners));

            int vacant = state.UnassignedSpecialistCount();
            if (vacant > 0)
                list.Add(new AdvisorTodo($"尚有 {vacant} 項專職空缺未派人", true, false, ShowSpecialistOverview));

            int canPromote = state.Disciples.Count(d => AssignmentSystem.CanPromote(state, d.id));
            int canElevate = AssignmentSystem.ElevationCapacityBlock(state) == null
                ? AssignmentSystem.ElevationCandidates(state).Length : 0;
            int rankReady = canPromote + canElevate;
            if (state.UnseenPendingHeroTalents.Length > 0)
                list.Add(new AdvisorTodo($"有 {state.UnseenPendingHeroTalents.Length} 項新悟天賦待取捨", false, false,
                    () => ui.ShowTalentGrowth(state, ShowProtagonist, state.UnseenPendingHeroTalents.LastOrDefault())));

            if (rankReady > 0)
                list.Add(new AdvisorTodo($"{rankReady} 名弟子可升階或拔擢", true, false, () => ui.ShowRankLadder(state, null)));

            int storedManuals = (state.Story.inventory ?? Array.Empty<StoryValue>())
                .Count(entry => entry != null && entry.value > 0 && entry.id.StartsWith(GameState.StoredManualPrefix, StringComparison.Ordinal));
            int shareBags = state.PendingShareBags.Length;
            int manualTotal = storedManuals + shareBags;
            if (manualTotal > 0)
                list.Add(new AdvisorTodo($"庫房有 {manualTotal} 件秘笈／經驗待分配", true, false, () => ShowSectInventory(2)));

            int storedGear = (state.Story.armoury ?? Array.Empty<GearItem>()).Count(item => item != null);
            int unseenGear = Math.Min(state.UnseenGearCount, storedGear);
            if (unseenGear > 0)
                list.Add(new AdvisorTodo($"庫房有 {unseenGear} 件新裝備待分配", false, false, () => ShowSectInventory(0)));

            int readyHalls = HallCatalog.Data.halls.Count(hall => state.HallLevel(hall.id) == 0 && state.HallUnlocked(hall));
            if (readyHalls > 0)
                list.Add(new AdvisorTodo($"{readyHalls} 處山門堂口已達興建條件", false, false, OpenHalls));

            if (state.ExpansionBlock() == null)
                list.Add(new AdvisorTodo("門派擴建條件已達標，可擴建山門", false, false, ShowSectExpansion));

            if (state.FactionWorld?.envoy != null)
                list.Add(new AdvisorTodo("他派使者來訪，尚未接見", true, false, ShowFactionEnvoy));

            return list;
        }

        /// <summary>
        /// v1126e #5 + v1144 pre-flight: warns on leftover AP or unresolved urgent/free turn todos before advancing.
        /// </summary>
        private void RequestEndMonth()
        {
            if (state == null) return;
            var todos = CollectTurnTodos();
            var critical = todos.Where(t => t.FreeAction || t.Urgent).ToList();
            if ((state.ActionPoints <= 0 || state.AutoDelegateEnabled) && critical.Count == 0)
            {
                EndMonth();
                return;
            }

            var lines = new List<string>();
            if (state.ActionPoints > 0 && !state.AutoDelegateEnabled)
            {
                lines.Add($"尚餘 {state.ActionPoints} 點行動力（用剩不保留，結算後補回 {state.ApMax} 點）。");
            }
            else if (state.ActionPoints > 0 && state.AutoDelegateEnabled)
            {
                lines.Add($"尚餘 {state.ActionPoints} 點行動力，結束本旬時將依【{AutoDelegatePolicyName(state.AutoDelegatePolicy)}】自動代辦。");
            }
            if (critical.Count > 0)
            {
                lines.Add("以下為本旬尚未處理的緊急／免行動力事項：");
                foreach (var todo in critical.Take(5))
                    lines.Add($"・{(todo.Urgent ? "[緊急]" : "[免行動]")} {todo.Text}");
            }

            var buttons = new List<(string, Action)>();
            if (critical.Count > 0)
            {
                var first = critical[0];
                string shortLabel = first.Text.Length > 10 ? first.Text.Substring(0, 10) + "…" : first.Text;
                buttons.Add(($"前往：{shortLabel}", () => { ui.CloseModal(); first.Jump?.Invoke(); }));
            }
            if (state.ActionPoints > 0 && !state.AutoDelegateEnabled)
                buttons.Add(("依委任用完行動力 ›", () => { ui.CloseModal(); OpenAutoDelegateModal(fromEndTurn: true); }));
            buttons.Add(("先留下辦事", () => ui.CloseModal()));
            buttons.Add(("仍結束本旬", () => { ui.CloseModal(); EndMonth(); }));

            ui.ShowModal("結束本旬（過 10 天）", lines.ToArray(), buttons.ToArray());
        }
    }
}