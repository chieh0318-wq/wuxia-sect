#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Wuxia
{
    public static class BatfixAuditV1129
    {
        public static void Run()
        {
            var random = UnityEngine.Random.state;
            var ui = new SectUI(() => { });
            var root = GameObject.Find("Sect UI");
            var events = new GameObject("BATFIX Events", typeof(EventSystem));
            try
            {
                var data = GameData.Load();
                BattleCards(ui, root.transform, events.GetComponent<EventSystem>(), data);
                Pickers(ui, root, data);
                Seats(data);
                Debug.Log("BATFIX PASS");
            }
            finally
            {
                ui.CloseBattle();
                ui.CloseModal(force: true);
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(events);
                UnityEngine.Random.state = random;
            }
        }

        private static void BattleCards(SectUI ui, Transform root, EventSystem events, GameData data)
        {
            var state = new GameState(data);
            string book = SkillMastery.Skills.Values.First(skill => skill.category == "music").id;
            state.Protagonist.skillLevels = new[] { new SkillProgress { id = book, level = 10, mastered = true } };
            var commands = new List<string>();
            Action<string> inspect = null;
            ui.StartTurnBattle(state, new BattleRequest { expeditionParty = new[] { GameState.HeroId } },
                null, captureRound: _ => { }, captureInspect: select => inspect = select, captureSeed: 1129,
                auditAdvance: commands.Add);
            var screen = root.Find("TurnBattle");
            var panel = screen.Find("Commands");
            var first = panel.Find("Action_skill");
            var fourth = panel.Find("Action_moveSlot4");
            var heal = panel.Find("Action_ultimate");
            var description = panel.Find("ActionDescription").GetComponent<Text>();
            inspect("skill");
            Check(first.Find("Title").GetComponent<Text>().text == "清角破音・群", "first music move");
            Check(fourth.Find("Title").GetComponent<Text>().text == "廣陵絕響", "fourth music move");
            Check(Regex.IsMatch(fourth.Find("Effect").GetComponent<Text>().text, @"^總傷害 \d+–\d+$"), "AoE card numeric range");
            string recovery = heal.Find("Effect").GetComponent<Text>().text;
            Check(Regex.IsMatch(recovery, @"可回復 [1-9]\d*.*已滿"), "full health recovery preview");

            var pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left, clickCount = 1 };
            ExecuteEvents.Execute(first.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(fourth.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(first.gameObject, pointer, ExecuteEvents.pointerExitHandler);
            Check(description.text.StartsWith("廣陵絕響") && description.text.Contains("消耗 30 內力"),
                "fourth-slot hover survives earlier exit: " + description.text);
            ExecuteEvents.Execute(fourth.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            ExecuteEvents.Execute(fourth.gameObject, pointer, ExecuteEvents.pointerExitHandler);
            Check(description.text.StartsWith("廣陵絕響") && !description.text.Contains("清角破音") &&
                description.text.Contains("（非暴擊）"), "fourth-slot selected description");
            Check(commands.Count == 0, "single click only selects");

            var confirm = screen.GetComponentsInChildren<Button>().Single(button =>
                button.GetComponentInChildren<Text>()?.text == "確認\n出招");
            Check(confirm.interactable, "fourth-slot command is usable with a live target");
            confirm.onClick.Invoke();
            pointer.clickCount = 2;
            ExecuteEvents.Execute(fourth.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Check(commands.Count == 2 && commands[0] == commands[1] &&
                commands[0].EndsWith("_music_lv10"), "double-click dispatches the same command as confirm");
            ExecuteEvents.Execute(heal.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Check(commands.Count == 3 && commands[2].EndsWith("_music_lv4"), "auto-target heal double-click");
            var interrupt = panel.Find("Action_interrupt");
            ExecuteEvents.Execute(interrupt.gameObject, pointer, ExecuteEvents.pointerClickHandler);
            Check(!confirm.interactable && description.text.Contains("目標未蓄勢") && commands.Count == 3,
                "double-click rejects the same unavailable command as confirm");
        }

        private static void Pickers(SectUI ui, GameObject root, GameData data)
        {
            var state = new GameState(data);
            state.Disciples.Clear();
            state.Disciples.Add(new DiscipleData { id = "batfix_weak", name = "甲弱", rank = "F" });
            state.Disciples.Add(new DiscipleData { id = "batfix_strong", name = "乙強", rank = "A", cap = "A",
                lines = RankSystem.Seed(null, "A", "A", RankSystem.BaseCap, RankSystem.BaseRank) });
            var roster = SectUI.AssignmentMembers(state, false).ToArray();
            var byPower = roster.OrderByDescending(state.SparPower).ToArray();
            Check(!roster.SequenceEqual(byPower) && roster.Select(state.SparPower).Distinct().Count() == roster.Length, "power fixture order");

            foreach (string action in new[] { "explore", "secret_realm", "map_party", "campaign", "combat" })
            {
                ui.ChooseAssignment(state, "BATFIX", action, 3, _ => { });
                Check(Order().SequenceEqual(byPower), $"{action} first paint by power");
                ClickHeader("戰力 ↓");
                Check(Order().SequenceEqual(byPower.Reverse()), $"{action} ascending power");
                ClickHeader("姓名");
                Check(Order().SequenceEqual(roster.OrderByDescending(state.SparName)), $"{action} switches to name sort");
                _ = Header("姓名 ↓");
            }
            ui.CloseModal(force: true);

            string[] Order() => root.GetComponentsInChildren<RectTransform>()
                .Where(row => row.name == "門人")
                .Select(row => row.GetComponentsInChildren<Text>().First(text =>
                    roster.Any(id => text.text.StartsWith(state.SparName(id)))))
                .Select(text => roster.Single(id => text.text.StartsWith(state.SparName(id)))).ToArray();

            Button Header(string caption) => root.GetComponentsInChildren<Button>().Single(button =>
                button.transform.parent.name == "門人欄目" && button.GetComponentInChildren<Text>()?.text == caption);

            void ClickHeader(string caption) => Header(caption).onClick.Invoke();
        }

        private static void Seats(GameData data)
        {
            var state = new GameState(data);
            int[,] expected = { { 7, 5, 2, 1 }, { 10, 7, 3, 2 }, { 13, 9, 4, 3 }, { 17, 11, 6, 4 } };
            for (int scale = 0; scale < expected.GetLength(0); scale++)
            {
                // Legacy save story payload has sectScale and no seat fields.
                JsonUtility.FromJsonOverwrite($"{{\"sectScale\":{scale}}}", state.Story);
                for (int grade = 1; grade <= expected.GetLength(1); grade++)
                    Check(AssignmentSystem.SeatLimit(state, grade) == expected[scale, grade - 1],
                        $"legacy save caps at scale {scale}, grade {grade}");
            }
            Check(AssignmentSystem.Ladder[2].MonthlyStipend == 1, "inner stipend");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("BATFIX: " + message);
        }
    }
}
#endif
