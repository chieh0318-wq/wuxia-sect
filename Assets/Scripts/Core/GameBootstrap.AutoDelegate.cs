using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private static readonly (string name, string desc)[] AutoDelegatePolicies =
        {
            ("均衡補短板（智能調配）", "負傷先義診 → 糧少(<30)耕作 → 銀少(<40)營商 → 材少(<20)採集 → 充裕則督促操練／研讀"),
            ("武學精進（練武優先）", "優先消耗 1 行動力「督促操練／研讀拳譜」，持續拉高全門武學進度與聲望"),
            ("生財籌銀（銀兩優先）", "優先消耗 2 行動力「茶寮營生／經營作坊」賺銀；餘 1 點時補跑「江湖聽風／研讀拳譜」"),
            ("屯糧備荒（糧食優先）", "優先消耗 2 行動力「耕作」補充糧食；餘 1 點時補跑「督促操練／施藥義診」"),
            ("採集建材（材料優先）", "優先消耗 2 行動力「採集材料」備齊木料礦料；餘 1 點時補跑「督促操練／江湖聽風」")
        };

        internal static string AutoDelegatePolicyName(int policy) =>
            AutoDelegatePolicies[Mathf.Clamp(policy, 0, AutoDelegatePolicies.Length - 1)].name;

        private void OpenAutoDelegateModal(bool fromEndTurn = false)
        {
            if (state == null) return;
            bool enabled = state.AutoDelegateEnabled;
            int policy = state.AutoDelegatePolicy;
            bool skipHero = state.AutoDelegateSkipHero;
            string statusLine = $"自動委任狀態：{(enabled ? "【已開啟】結束本旬時自動代辦剩餘行動力" : "【未開啟】僅於手動關閉／開啟設定，不會立即耗費行動力")}";
            string resLine = $"目前剩餘行動力：{state.ActionPoints}／{state.ApMax}　｜　銀兩 {state.Silver}・糧食 {state.Food}・材料 {state.Materials}";

            var buttons = new List<(string, Action)>
            {
                ("返回", () => ui.CloseModal(force: true)),
                (enabled ? "關閉自動委任" : "開啟自動委任", () =>
                {
                    state.AutoDelegateEnabled = !enabled;
                    if (!capturing) state.Save();
                    ShowCommands();
                    OpenAutoDelegateModal(fromEndTurn);
                }),
                ("立即代辦本旬 ›", state.ActionPoints > 0 ? () => RunAutoDelegate(endMonthAfter: fromEndTurn) : null)
            };

            ui.ShowCreation("委任內政（自動代辦設定）",
                new[] { statusLine, resLine, "開啟後，每旬結束結算時會依下方方針自動指派未行動門人用完剩餘行動力（不會擅自招人、蓋房、鍛造或進戰鬥）。" },
                buttons.ToArray(), null);

            for (int i = 0; i < AutoDelegatePolicies.Length; i++)
            {
                int idx = i;
                var (pName, pDesc) = AutoDelegatePolicies[i];
                ui.CreationChoice(pName, pDesc, null, () =>
                {
                    state.AutoDelegatePolicy = idx;
                    if (!capturing) state.Save();
                    OpenAutoDelegateModal(fromEndTurn);
                }, picked: i == policy);
            }

            ui.CreationChoice(
                skipHero ? "人選規則：僅派閒置弟子（保留主角行動）" : "人選規則：優先派閒置弟子（無弟子可用再派主角）",
                "點擊切換是否保留主角本旬行動次數（已累積之生活經驗與歷練照常計算）",
                null, () =>
                {
                    state.AutoDelegateSkipHero = !skipHero;
                    if (!capturing) state.Save();
                    OpenAutoDelegateModal(fromEndTurn);
                });

            ui.SizeModal(1280, 740);
            ui.FitModalButtons(1280);
        }

        private bool HasBuildingAction(string actionId) =>
            state.Data.Buildings.Any(b => b != null && state.BuildingLevel(b.id) > 0 &&
                b.actions != null && Array.IndexOf(b.actions, actionId) >= 0);

        private string PickDelegateWorker(ActionData action, ActionData terms, bool skipHero)
        {
            var disciples = state.Disciples
                .Where(d => d != null && AssignmentSystem.Block(state, d.id, action.id, terms.apCost) == null)
                .OrderByDescending(d => AssignmentSystem.Predict(state, action.id, d.id).Quality)
                .ToArray();
            if (disciples.Length > 0) return disciples[0].id;
            if (!skipHero && AssignmentSystem.Block(state, GameState.HeroId, action.id, terms.apCost) == null)
                return GameState.HeroId;
            return null;
        }

        private IEnumerable<string> CandidateActionsForPolicy(int policy)
        {
            var list = new List<string>();
            if (policy == 0)
            {
                bool injured = state.Protagonist.injury > 0 || state.Disciples.Any(d => d != null && d.injury > 0);
                if (injured) list.Add("medicine");
                if (state.Food < 30) list.Add("farming");
                if (state.Silver < 40) { list.Add("teahouse_trade"); list.Add("commerce"); }
                if (state.Materials < 20) list.Add("gather_materials");
                list.AddRange(new[] { "train", "study", "gather_rumors", "teahouse_trade", "commerce", "farming", "gather_materials", "feast", "decree", "council" });
                return list.Distinct();
            }
            return policy switch
            {
                1 => new[] { "train", "study", "gather_rumors", "medicine", "feast", "decree", "council" },
                2 => new[] { "teahouse_trade", "commerce", "gather_rumors", "study", "train", "decree", "council" },
                3 => new[] { "farming", "train", "medicine", "study", "feast", "gather_rumors", "council" },
                _ => new[] { "gather_materials", "train", "gather_rumors", "study", "decree", "council" }
            };
        }

        internal string[] ExecuteAutoDelegateForEndTurn()
        {
            if (state == null || !state.AutoDelegateEnabled || state.ActionPoints <= 0)
                return Array.Empty<string>();
            var stepLogs = ExecuteAutoDelegateSteps(out int spent, out int silverDelta, out int foodDelta, out int matDelta, out int repDelta);
            if (spent <= 0) return Array.Empty<string>();
            var lines = new List<string>
            {
                $"【委任內政・{AutoDelegatePolicyName(state.AutoDelegatePolicy)}】自動代辦耗 {spent} 點行動力（銀 {silverDelta:+0;-0;0}・糧 {foodDelta:+0;-0;0}・材 {matDelta:+0;-0;0}・聲望 {repDelta:+0;-0;0}）"
            };
            lines.AddRange(stepLogs.Take(6));
            if (stepLogs.Count > 6) lines.Add($"…其餘 {stepLogs.Count - 6} 項委任已一併完成。");
            return lines.ToArray();
        }

        private List<string> ExecuteAutoDelegateSteps(out int spent, out int silverDelta, out int foodDelta, out int matDelta, out int repDelta)
        {
            int policy = state.AutoDelegatePolicy;
            bool skipHero = state.AutoDelegateSkipHero;

            int apBefore = state.ActionPoints;
            int silverBefore = state.Silver, foodBefore = state.Food, matBefore = state.Materials, repBefore = state.Reputation;
            var stepLogs = new List<string>();

            for (int guard = 0; guard < 20 && state.ActionPoints > 0; guard++)
            {
                string pickedWorker = null;
                ActionData pickedAction = null;
                ActionData pickedTerms = null;

                foreach (string id in CandidateActionsForPolicy(policy))
                {
                    if (!HasBuildingAction(id)) continue;
                    var act = state.Data.Actions.FirstOrDefault(a => a != null && a.id == id);
                    if (act == null) continue;
                    var terms = state.WithCouncilCost(act);
                    if (terms.apCost <= 0 || state.ActionPoints < terms.apCost || !state.CanPay(terms.cost)) continue;
                    string worker = PickDelegateWorker(act, terms, skipHero);
                    if (worker == null) continue;
                    pickedAction = act;
                    pickedTerms = terms;
                    pickedWorker = worker;
                    break;
                }

                if (pickedAction == null || pickedWorker == null)
                {
                    stepLogs.Add("・其餘行動力暫無合適未行動門人或資源／建築條件，已保留。");
                    break;
                }

                if (!SpendActionAp(pickedTerms)) break;
                var prediction = AssignmentSystem.Predict(state, pickedAction.id, pickedWorker);
                var output = AssignedYield(pickedAction, prediction.Quality, commit: true);
                AssignmentSystem.Commit(state, new[] { pickedWorker }, pickedAction.id, pickedTerms.apCost, recordWork: false);
                state.RecordTalentActivity(new[] { pickedWorker }, pickedAction.id);
                state.Pay(pickedTerms.cost);
                AssignmentSystem.Credit(state, pickedWorker, 1);

                string extra = "";
                switch (pickedAction.id)
                {
                    case "train":
                        var drilled = DrillSect(pickedWorker).Take(2).ToArray();
                        if (drilled.Length > 0) extra = $"（{string.Join("；", drilled)}）";
                        break;
                    case "study":
                        extra = "（" + state.TrainMartial(pickedWorker) + "）";
                        break;
                    case "medicine":
                        state.RecoverInjuries(pickedWorker);
                        if (state.HasTech("craft1"))
                        {
                            state.RecoverInjuries(pickedWorker);
                            state.GainReputation(Mathf.RoundToInt(GameState.Tech("craft1")?.value2 ?? 1), ReputationKind.Good);
                        }
                        extra = "（全門療傷）";
                        break;
                    case "gather_rumors":
                        bool foundRealm = state.GatherRumors(pickedWorker);
                        extra = foundRealm ? "（意外打聽到秘境消息！）" : "";
                        break;
                    case "feast":
                        state.Feast();
                        extra = "（忠誠提升、傷勢加速恢復）";
                        break;
                    case "decree":
                        state.Decree();
                        break;
                    case "council":
                        if (!state.SectRecordsOrganized)
                            state.ApplyEffects(new[] { new GameEffect { key = "flag", @ref = "sect_records", value = 1 } });
                        break;
                }

                state.Apply(output, pickedAction.id == "medicine" ? ReputationKind.Good : ReputationKind.Neutral);
                state.PracticeWork(pickedWorker, AssignmentSystem.Relevance(pickedAction.id).Skill);

                var deltas = new List<string>();
                if (output.silver != 0) deltas.Add($"銀 {output.silver:+0;-0}");
                if (output.food != 0) deltas.Add($"糧 {output.food:+0;-0}");
                if (output.materials != 0) deltas.Add($"材 {output.materials:+0;-0}");
                string gainText = deltas.Count > 0 ? "　" + string.Join("・", deltas) : "";
                stepLogs.Add($"・【{pickedAction.name}】派 {state.SparName(pickedWorker)}（耗 {pickedTerms.apCost} 行動力）{gainText}{extra}");
            }

            spent = apBefore - state.ActionPoints;
            silverDelta = state.Silver - silverBefore;
            foodDelta = state.Food - foodBefore;
            matDelta = state.Materials - matBefore;
            repDelta = state.Reputation - repBefore;
            return stepLogs;
        }

        private void RunAutoDelegate(bool endMonthAfter)
        {
            if (state == null) return;
            ui.CloseModal(force: true);
            int policy = state.AutoDelegatePolicy;
            var stepLogs = ExecuteAutoDelegateSteps(out int spent, out int silverDelta, out int foodDelta, out int matDelta, out int repDelta);

            AudioManager.Play("complete");
            ui.Refresh(state);
            ShowCommands();
            if (!capturing) state.Save();

            var summary = new List<string>
            {
                $"委任方針：{AutoDelegatePolicyName(policy)}　｜　共消耗 {spent} 點行動力（尚餘 {state.ActionPoints} 點）",
                $"總計變化：銀兩 {silverDelta:+0;-0;0}・糧食 {foodDelta:+0;-0;0}・" +
                    $"材料 {matDelta:+0;-0;0}・聲望 {repDelta:+0;-0;0}"
            };
            summary.AddRange(stepLogs.Take(10));
            if (stepLogs.Count > 10) summary.Add($"…其餘 {stepLogs.Count - 10} 項已一併完成。");

            var reportButtons = endMonthAfter
                ? new (string, Action)[]
                {
                    ("委任完成・留在山門", () => ui.CloseModal()),
                    ("進入結束本旬 ›", () => { ui.CloseModal(); RequestEndMonth(); })
                }
                : new (string, Action)[]
                {
                    ("確定", () => ui.CloseModal())
                };
            ui.ShowModal("本旬委任戰報", summary.ToArray(), reportButtons);
        }
    }
}
