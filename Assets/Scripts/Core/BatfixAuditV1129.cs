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
                AllyClicks(ui, root.transform, data);
                CatalogScopes();
                Debug.Log("GROUPLABEL PASS");
                Pickers(ui, root, data);
                Seats(data);
                ActedRows(ui, root, data);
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
            var commands = new List<(string move, BattleCombatant target)>();
            Action<string> inspect = null;
            ui.StartTurnBattle(state, new BattleRequest { expeditionParty = new[] { GameState.HeroId }, minionNames = new[] { "BATFIX 乙", "BATFIX 丙" } },
                null, captureRound: _ => { }, captureInspect: select => inspect = select, captureSeed: 1129,
                auditAdvance: (move, target) => commands.Add((move, target)));
            var screen = root.Find("TurnBattle");
            var panel = screen.Find("Commands");
            inspect("skill");
            var first = FindMoveCard(panel, "清角破音");
            var fourth = FindMoveCard(panel, "廣陵絕響");
            var description = panel.Find("ActionDescription").GetComponent<Text>();
            inspect(first.name.Substring("Action_".Length));
            Check(first.Find("Title").GetComponent<Text>().text == "清角破音〔群體〕", "first music move");
            Check(fourth.Find("Title").GetComponent<Text>().text == "廣陵絕響〔群體〕", "fourth music move");
            Check(Regex.IsMatch(fourth.Find("Effect").GetComponent<Text>().text, @"^總傷害 \d+–\d+(?: |$)"), "AoE card numeric range");
            Check(panel.Find("Action_interrupt/Title").GetComponent<Text>().text.EndsWith("〔單體〕"), "interrupt scope");

            var pointer = new PointerEventData(events) { button = PointerEventData.InputButton.Left, clickCount = 1 };
            ExecuteEvents.Execute(first.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(fourth.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(first.gameObject, pointer, ExecuteEvents.pointerExitHandler);
            Check(description.text.StartsWith("廣陵絕響") && description.text.Contains("消耗 30 內力"),
                "fourth-slot hover survives earlier exit: " + description.text);
            fourth.GetComponent<Button>().onClick.Invoke();
            ExecuteEvents.Execute(fourth.gameObject, pointer, ExecuteEvents.pointerExitHandler);
            Check(description.text.StartsWith("廣陵絕響") && !description.text.Contains("清角破音") &&
                description.text.Contains("（非暴擊）"), "fourth-slot selected description");
            Check(commands.Count == 0, "single click only selects");

            var confirm = screen.GetComponentsInChildren<Button>().Single(button =>
                button.GetComponentInChildren<Text>()?.text == "確認\n出招");
            Check(confirm.interactable, "fourth-slot command is usable with a live target");
            fourth.GetComponent<Button>().onClick.Invoke();
            Check(commands.Count == 1 && commands[0].move.EndsWith("_music_lv10"), "two card clicks dispatch once");
            var enemies = screen.GetComponentsInChildren<Button>().Where(button => button.name.StartsWith("Unit_") &&
                button.name != "Unit_" + state.SparName(GameState.HeroId)).ToArray();
            Check(enemies.Length > 1, "multiple live targets");
            var enemy = enemies.First(button => button.name != "Unit_" + commands[0].target.name);
            var other = enemies.Single(button => button.name == "Unit_" + commands[0].target.name);
            other.onClick.Invoke();
            enemy.onClick.Invoke();
            Check(commands.Count == 1, "single click on a different enemy only retargets");
            enemy.onClick.Invoke();
            Check(commands.Count == 2 && commands[1].move == commands[0].move &&
                enemy.name == "Unit_" + commands[1].target.name, "enemy double-click dispatches at that enemy");
            confirm.onClick.Invoke();
            Check(commands.Count == 3 && commands[2] == commands[1], "confirm remains available");
            panel.Find("MoveCategory_1").GetComponent<Button>().onClick.Invoke();
            var heal = FindMoveCard(panel, "清心普善咒");
            Check(heal.Find("Title").GetComponent<Text>().text == "清心普善咒〔群體〕", "heal scope");
            string recovery = heal.Find("Effect").GetComponent<Text>().text;
            Check(Regex.IsMatch(recovery, @"可回復 [1-9]\d*.*已滿"), "full health recovery preview");
            var healButton = heal.GetComponent<Button>();
            healButton.onClick.Invoke();
            Check(commands.Count == 3, "first heal click only selects");
            healButton.onClick.Invoke();
            Check(commands.Count == 4 && commands[3].move.EndsWith("_music_lv4"), "auto-target heal double-click");
            panel.Find("MoveCategory_0").GetComponent<Button>().onClick.Invoke();
            var interrupt = panel.Find("Action_interrupt").GetComponent<Button>();
            interrupt.onClick.Invoke();
            interrupt.onClick.Invoke();
            Check(!confirm.interactable && description.text.Contains("目標未蓄勢") && commands.Count == 4,
                "double-click rejects the same unavailable command as confirm");
            Debug.Log("DBLCLICK PASS");
        }

        internal static Transform FindMoveCard(Transform panel, string name) =>
            panel.Cast<Transform>().Single(child => child.gameObject.activeSelf &&
                child.name.StartsWith("Action_", StringComparison.Ordinal) &&
                child.Find("Title")?.GetComponent<Text>().text.StartsWith(name + "〔", StringComparison.Ordinal) == true);

        private static void AllyClicks(SectUI ui, Transform root, GameData data)
        {
            var state = new GameState(data);
            state.Protagonist.name = "BATFIX 醫師";
            string book = SkillMastery.Skills.Values.First(skill => skill.category == "medicine").id;
            state.Protagonist.skillLevels = new[] { new SkillProgress { id = book, level = 7, mastered = true } };
            var ally = new DiscipleData { id = "batfix_ally", name = "BATFIX 同門", rank = "F" };
            state.Disciples.Add(ally);
            var commands = new List<(string move, BattleCombatant target)>();
            Action<string> inspect = null;
            ui.StartTurnBattle(state, new BattleRequest { expeditionParty = new[] { GameState.HeroId, ally.id } },
                null, captureRound: _ => { }, captureInspect: select => inspect = select, captureSeed: 1129,
                auditAdvance: (move, target) => commands.Add((move, target)));
            var screen = root.Find("TurnBattle");
            var buttons = screen.GetComponentsInChildren<Button>().Where(b => b.name.StartsWith("Unit_")).ToArray();
            var friendly = buttons.Single(b => b.name == "Unit_" + ally.name);
            var enemy = buttons.First(b => b != friendly && b.name != "Unit_" + state.Protagonist.name);
            var panel = screen.Find("Commands");
            panel.Find("MoveCategory_1").GetComponent<Button>().onClick.Invoke();
            inspect(FindMoveCard(panel, "金創急救").name.Substring("Action_".Length));
            enemy.onClick.Invoke();
            enemy.onClick.Invoke();
            Check(commands.Count == 0, "enemy double-click cannot spend a heal");
            friendly.onClick.Invoke();
            Check(commands.Count == 0, "first ally click only selects");
            friendly.onClick.Invoke();
            Check(commands.Count == 1 && commands[0].move.EndsWith("_medicine_lv1") &&
                commands[0].target?.memberId == ally.id, "two ally clicks dispatch the single heal at that ally");
            inspect("attack");
            friendly.onClick.Invoke();
            friendly.onClick.Invoke();
            Check(commands.Count == 1, "ally double-click cannot dispatch an attack");
            panel.Find("MoveCategory_1").GetComponent<Button>().onClick.Invoke();
            inspect(FindMoveCard(panel, "甘霖普濟").name.Substring("Action_".Length));
            friendly.onClick.Invoke();
            friendly.onClick.Invoke();
            Check(commands.Count == 2 && commands[1].move.EndsWith("_medicine_lv7"), "ally double-click dispatches group heal");

            var catalog = new BattleCatalog();
            SkillMoveCatalog.RegisterCombatantMoves(catalog, "hero", state.Protagonist.skillLevels, state.Protagonist.lines, false);
            var caster = new BattleCombatant { name = "醫師", isPlayer = true, hp = 1, maxHp = 100, speed = 100, qi = 100, maxQi = 100 };
            var patient = new BattleCombatant { name = "同門", isPlayer = true, hp = 40, maxHp = 100 };
            var target = new BattleCombatant { name = "敵手", hp = 100, maxHp = 100, enemyProfile = "scout" };
            BattleModel Battle() => new(new List<BattleCombatant> { caster, patient }, new List<BattleCombatant> { target },
                catalog, 1129, () => false, () => ("", 0, 0));
            var model = Battle();
            Check(model.Step("attack", patient).Count == 0 && target.hp == 100 && patient.hp == 40, "hostile command rejects friendly target");
            model.Step(commands[0].move, patient);
            Check(caster.hp == 1 && patient.hp > 40, "single heal respects the selected recipient over the most wounded ally");
            patient.hp = 40;
            Battle().Step(commands[1].move, patient);
            Check(caster.hp > 1 && patient.hp > 40, "group heal applies to all living allies");
            Debug.Log("ALLYCLICK PASS");
        }

        private static void CatalogScopes()
        {
            var catalog = new BattleCatalog();
            var labels = new HashSet<string>(catalog.Skills.Values.Select(move => move.label));
            Check(labels.Count == catalog.Skills.Count, "distinct authored move names");
            foreach (string category in RankSystem.Categories.Select(entry => entry.id))
            {
                var definitions = SkillMoveCatalog.MovesFor(category);
                if (definitions.Count == 0) continue;
                foreach (var def in definitions)
                    Check(labels.Add(def.label), $"distinct move label {def.label}");
                string book = SkillMastery.Skills.Values.First(skill => skill.category == category).id;
                for (int level = 1; level <= SkillMastery.MaxLevel; level++)
                {
                    var ids = SkillMoveCatalog.RegisterCombatantMoves(catalog, category,
                        new[] { new SkillProgress { id = book, level = level } }, null, false);
                    var expected = definitions.Where(def => def.unlockLv <= level).ToArray();
                    Check(ids.Length == expected.Length, $"{category} unlock count at level {level}");
                    for (int i = 0; i < ids.Length; i++)
                    {
                        var def = expected[i];
                        var move = catalog.Skills[ids[i]];
                        Check(move.label == def.label && move.all ==
                            (def.all || (def.evolveAllAtLv > 0 && level >= def.evolveAllAtLv)), $"{def.label} scope and name at level {level}");
                        if (move.label == "金創急救") Check(move.allyTarget && !move.all, "single-target heal");
                    }
                }
            }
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

        private static void ActedRows(SectUI ui, GameObject root, GameData data)
        {
            var state = new GameState(data);
            state.Disciples.Clear();
            var used = new DiscipleData { id = "batfix_used", name = "已用甲", rank = "F" };
            var ready = new DiscipleData { id = "batfix_ready", name = "待命乙", rank = "F" };
            state.Disciples.AddRange(new[] { used, ready });
            var people = state.Disciples.Select(d => new StoryCharacter { id = d.id, name = d.name }).ToArray();
            Check(AssignmentSystem.Commit(state, new[] { used.id }), "commit ordinary attendance for roster fixture");
            ShowAndCheck(true);
            state.Story.day = 11;
            ShowAndCheck(false);
            Debug.Log("ACTED PASS");

            void ShowAndCheck(bool acted)
            {
                ui.ShowDirectory(new[] { "本門全員" }, 0, _ => { }, people, new[] { 0, 0 },
                    null, -1, _ => { }, null, "本門", rosterState: state);
                CheckRow(RosterButton(used.name), acted);
                CheckRow(RosterButton(ready.name), false);
                ui.ChooseAssignment(state, "BATFIX", "train", 1, _ => { });
                CheckRow(PickerButton(used.name), acted);
                CheckRow(PickerButton(ready.name), false);
                ui.CloseModal(force: true);
            }

            Button RosterButton(string name) => root.GetComponentsInChildren<Button>().Single(b => b.name == name);
            Button PickerButton(string name) => root.GetComponentsInChildren<Button>().Single(b =>
                b.transform.parent.name == "門人" && b.GetComponentsInChildren<Text>().Any(t => t.text == name));

            void CheckRow(Button row, bool acted)
            {
                bool hasTag = row.GetComponentsInChildren<Text>().Any(t => t.text.Contains("已行動"));
                bool dimmed = row.TryGetComponent<CanvasGroup>(out var group) && group.alpha < 1f;
                Check(hasTag == acted && dimmed == acted, row.name + " acted tag and dim");
            }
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
