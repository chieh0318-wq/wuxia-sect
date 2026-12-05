using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        internal void ChooseAssignment(GameState state, string title, string actionId, int limit,
            Action<string[]> onConfirm, Action onBack = null, Func<string, float> chance = null, Func<string, string> preview = null,
            Func<string, (string Label, float Chance, string Success, string Failure)[]> outcomes = null, int apCost = 0, bool townTravel = false,
            Func<string, string> extraBlock = null, Func<string, string> rowDetail = null)
        {
            var picked = new List<string>();
            bool powerSort = UsesCombatPower(actionId);
            bool outing = IsOutingPicker(actionId);
            var sort = new PickerSort { column = powerSort ? 6 : -1 };
            void Back()
            {
                AssignmentBack = null;
                CloseModal(force: true);
                onBack?.Invoke();
            }
            void Draw()
            {
                var buttons = new List<(string, Action)> { ("返回", Back) };
                if (picked.Count > 0) buttons.Add((actionId == AssignmentSystem.MoveAction ? "選擇目的地" : "確認派遣", () =>
                {
                    AssignmentBack = null;
                    CloseModal(force: true);
                    onConfirm(picked.ToArray());
                }));
                string lead = picked.FirstOrDefault() ?? GameState.HeroId;
                string prompt = actionId == AssignmentSystem.MoveAction ? "選擇一位或多位門人。調動不消耗行動力。"
                    : outing ? $"可派 1～{limit} 人。首選者領隊，每關由該屬性最高者出手。"
                    : limit == 1 ? "挑選一位執行此事。"
                    : actionId == "campaign" ? $"可派 1～{limit} 人，首選者為主將。"
                    : $"可派 1～{limit} 人。首選者領隊，戰鬥與途中判定使用此次隊伍。";
                var previewLines = preview?.Invoke(lead)?.Split('\n') ?? Array.Empty<string>();
                ShowCreation(title, new[] { prompt }.Concat(previewLines), buttons, null,
                    keepLinesWhole: actionId == "campaign" && previewLines.Length > 1);
                var ids = AssignmentMembers(state, townTravel);
                float width = PickerWidth();
                AssignmentOutcomeTable(state, actionId, lead, outcomes?.Invoke(lead), picked);
                if (outing)
                {
                    var band = CreationRow("目前隊伍", 88);
                    var strip = MapUi.Kit(band, "隊伍摘要", 2, 1, width - 4, 86, "Wood", false);
                    MapUi.Text(strip, OutingPartySummary(state, picked, lead), 12, 3, width - 28, 80, 19,
                        MapUi.Gold, TextAnchor.MiddleLeft);
                }
                PickerHeader(CreationRow("門人欄目", 42), width, sort, Draw, false, combatPower: powerSort, outing: outing);
                var rows = ids.Select(id =>
                {
                    int index = picked.IndexOf(id);
                    string mark = index < 0 ? "" : actionId == "campaign"
                        ? (index == 0 ? "主將" : "將領") : (index == 0 ? "領隊" : "同行");
                    var row = PickerMember(state, id, actionId, mark, AssignmentSystem.Block(state, id, actionId, apCost) ?? extraBlock?.Invoke(id), chance?.Invoke(id), () =>
                    {
                        if (index >= 0) picked.RemoveAt(index);
                        else if (limit == 1) { picked.Clear(); picked.Add(id); }
                        else if (picked.Count < limit) picked.Add(id);
                        Draw();
                    }, apCost);
                    if (rowDetail?.Invoke(id) is string detail) row.cells[6] += "\n" + detail;
                    return row;
                });
                float height = outing ? 76 : actionId == "build_plot" ? 68 : 62;
                foreach (var row in SortRows(rows, sort))
                    PickerBody(CreationRow("門人", height), width, height, row, outing);
            }
            Draw();
            AssignmentBack = Back;
        }

        internal static IEnumerable<string> AssignmentMembers(GameState state, bool townTravel) =>
            new[] { GameState.HeroId }.Concat(state.Disciples
                .Where(member => member != null && (!townTravel || AssignmentSystem.Grade(state, member.id) > 0))
                .Select(member => member.id));

        internal void ChooseDiplomaticAssignment(GameState state, DiploAction action, MapFaction faction, Action<string> selected)
        {
            ChooseAboveMap(state, action.name, "diplomacy", 1,
                party => selected(party[0]), id => state.DiploChance(action, faction, id),
                id => state.DiplomaticAssignmentOutcomes(action, faction, id));
        }

        internal void ChoosePatronEnvoy(GameState state, string title, MapFaction faction, Action<string> send) =>
            ChooseAboveMap(state, title, "patronage", 1, party => send(party[0]), state.PatronChance, id =>
            {
                var terms = GameState.Patronage(faction);
                return new[] { (title, state.PatronChance(id), terms.Benefit + terms.Cost, "未結約，已用行動力與出勤照扣") };
            });

        internal void ChooseCampaignAssignment(GameState state, string title, Action<string[]> selected) =>
            ChooseAboveMap(state, title, "campaign", 10, selected);

        internal void ChooseMapAssignment(GameState state, string title, Action<string[]> selected, string opposition = null)
        {
            bool assaultOrMarch = !string.IsNullOrEmpty(title) &&
                (title.Contains("攻") || title.Contains("討") || title.Contains("征") || title.Contains("舉派") || title.Contains("前往") || title.Contains("行軍"));
            bool march = title?.StartsWith("行軍前往・", StringComparison.Ordinal) == true;
            ChooseAboveMap(state, title, assaultOrMarch ? "campaign" : "secret_realm", assaultOrMarch ? 20 : 4, selected,
                preview: opposition, townTravel: march,
                extraBlock: assaultOrMarch && (!march || !state.HoldsNode(state.PartyNode))
                    ? id => state.PersonNode(id) == state.PartyNode ? null : "尚未抵達出發地" : null,
                rowDetail: march ? state.LocationStatus : null);
        }

        private void ChooseAboveMap(GameState state, string title, string actionId, int limit,
            Action<string[]> selected, Func<string, float> chance = null,
            Func<string, (string Label, float Chance, string Success, string Failure)[]> outcomes = null, string preview = null, bool townTravel = false, Func<string, string> extraBlock = null, Func<string, string> rowDetail = null)
        {
            var layer = canvas.GetComponent<Canvas>();
            int order = layer.sortingOrder;
            layer.sortingOrder = 60;
            void Restore() => layer.sortingOrder = order;
            ChooseAssignment(state, title, actionId, limit,
                party => { Restore(); selected(party); }, Restore, chance, preview: _ => preview, outcomes: outcomes, townTravel: townTravel, extraBlock: extraBlock, rowDetail: rowDetail);
        }

        private Action AssignmentBack
        {
            set
            {
                UiBack.Pop(assignmentBackOwner);
                if (value != null) UiBack.Push(value, () => ModalOpen, assignmentBackOwner);
            }
        }

        private readonly object assignmentBackOwner = new();

        internal void TrackPanelBack(Action back) => AssignmentBack = back;
    }
}
