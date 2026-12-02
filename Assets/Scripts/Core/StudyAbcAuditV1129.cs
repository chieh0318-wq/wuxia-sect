#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public static class StudyAbcAuditV1129
    {
        public static void Run()
        {
            var random = UnityEngine.Random.state;
            var sound = UiSfx.Handler;
            try
            {
                UnityEngine.Random.InitState(1129);
                UiSfx.Handler = null;
                var data = GameData.Load();
                AuditTiming(data);
                AuditCancel(data);
                AuditLineChoice(data);
                AuditWithdraw();
                Debug.Log("STUDYABC PASS");
            }
            finally
            {
                UiSfx.Handler = sound;
                UnityEngine.Random.state = random;
            }
        }

        private static GameState Fixture(GameData data)
        {
            var state = new GameState(data);
            if (state.BuildingLevel("library") == 0)
                state.Buildings[Array.FindIndex(state.Buildings, b => b == null)] = data.Buildings.Single(b => b.id == "library");
            state.Apply(new Yield { silver = 1000, food = 100, reputation = 500 });
            return state;
        }

        private static void AuditTiming(GameData data)
        {
            var state = Fixture(data);
            var node = GameState.Tech("inner1");
            var other = GameState.Tech("outer1");
            int silver = state.Silver, ap = state.ActionPoints, qi = state.HeroStats.MaxQi;
            Check(state.CanResearch(node) && state.CanResearch(other), "tier one nodes initially available");
            Check(state.Research(node).Contains("2 旬（20 天）"), "start message shows duration");
            Check(state.ActiveResearch is { xunLeft: 2, totalXun: 2 } active && active.silverPaid == node.silver &&
                state.Silver == silver - node.silver && state.ActionPoints == ap - node.ap &&
                !state.HasTech(node.id) && state.HeroStats.MaxQi == qi, "start pays once without effects");
            Check(!state.CanResearch(other) && state.TechStatus(other) == "已有功法在研習" &&
                state.Research(other) == "已有功法在研習" && !state.CanResearch(node), "one research at a time");

            var progress = state.EndMonth();
            Check(state.ActiveResearch?.xunLeft == 1 && !state.HasTech(node.id) && state.HeroStats.MaxQi == qi &&
                state.TechStatus(node).Contains("1 旬（10 天）") &&
                progress.Lines.Any(line => line.StartsWith("【研習進度】") && line.Contains("1 旬（10 天）")), "first tick reports progress");
            var completed = state.EndMonth();
            Check(state.ActiveResearch == null && state.HasTech(node.id) && state.HeroStats.MaxQi == qi + node.value &&
                completed.Lines.Any(line => line.StartsWith("【研習功成】") && line.Contains(node.name)), "second tick applies effects and reports completion");
        }

        private static void AuditCancel(GameData data)
        {
            var state = Fixture(data);
            state.Story.patronFaction = WorldMapData.Load().Factions.First(f => f.Court && f.type == "court").id;
            var node = GameState.Tech("inner1");
            // Fixture price exercises an odd discounted payment (18 less 20% rounds up to 15).
            var priced = new TechNode { id = node.id, name = node.name, silver = 18, ap = node.ap, durationXun = node.durationXun };
            int silver = state.Silver, ap = state.ActionPoints, qi = state.HeroStats.MaxQi;
            state.Research(priced);
            Check(state.ActiveResearch?.silverPaid == 15 && state.Silver == silver - 15, "odd actual discounted payment");
            state.CancelResearch();
            Check(state.ActiveResearch == null && state.Silver == silver - 15 + 7 && state.ActionPoints == ap - node.ap &&
                !state.HasTech(node.id) && state.HeroStats.MaxQi == qi && state.CanResearch(node) &&
                state.TechStatus(node) == "[可研習]", "cancel refunds seven silver, preserves AP spent, and reopens the node");
            state.Research(node);
            Check(state.ActiveResearch?.techId == node.id, "cancelled node can restart");
        }

        private static void AuditLineChoice(GameData data)
        {
            var state = Fixture(data);
            JsonUtility.FromJsonOverwrite(@"{""flags"":[{""id"":""tech_inner1"",""value"":1}]}", state.Story);
            var inner1 = GameState.Tech("inner1");
            var inner2 = GameState.Tech("inner2");
            Check(state.HasTech(inner1.id) && state.ActiveResearch == null && state.TechStatus(inner1) == "[已研習]",
                "old tier-one completion survives without a research field");

            SkillLine Line(GameState s, string id) => s.Protagonist.lines.Single(line => line.id == id);
            int Cap(GameState s, string id) => RankSystem.Index(Line(s, id).cap);
            int music = Cap(state, "music"), inner = Cap(state, "neigong");
            var before = state.HeroStats;
            state.Research(inner2, line: "music");
            state.Story.researchPb = JsonUtility.FromJson<ResearchPb>(JsonUtility.ToJson(state.ActiveResearch));
            Check(state.ResearchLine(inner2) == "music" && state.ActiveResearch.xunLeft == 3 && !state.HasTech(inner2.id),
                "in-progress choice and duration survive serialization");
            for (int xun = 0; xun < 3; xun++) state.EndMonth();

            Check(state.HasTech(inner2.id) && state.ResearchLine(inner2) == "music" && Cap(state, "music") == music + 1 &&
                Cap(state, "neigong") == inner && state.HeroStats.MaxHp == before.MaxHp + inner2.value &&
                state.HeroStats.MaxQi == before.MaxQi + inner2.value2, "music receives tier-two cap; hero receives body stats");
            var stored = JsonUtility.FromJson<StoryProgress>(JsonUtility.ToJson(state.Story));
            Check(stored.flags.Any(flag => flag.id == "techline_inner2" && flag.value == 1), "completed choice is saved");

            var legacy = Fixture(data);
            RankSystem.Raise(Line(legacy, "neigong"), 0, 1);
            JsonUtility.FromJsonOverwrite(@"{""flags"":[{""id"":""tech_inner1"",""value"":1},{""id"":""tech_inner2"",""value"":1}]}", legacy.Story);
            legacy.EndMonth();
            Check(legacy.ActiveResearch == null && legacy.HasTech(inner2.id) && legacy.ResearchLine(inner2) == "neigong" &&
                Cap(legacy, "music") == music && Cap(legacy, "neigong") == inner + 1, "legacy cap remains on inner line");
        }

        private static void AuditWithdraw()
        {
            var canvas = new GameObject("STUDYABC audit canvas", typeof(Canvas));
            try
            {
                var stage = new SceneStage(canvas.GetComponent<Canvas>());
                stage.Begin("秘境", "", null);
                int exits = 0;
                stage.Choose(null, null, null, "撤出秘境", () => exits++);
                var original = stage.Page;
                var button = original.Find("場景離開").GetComponent<Button>();
                var rect = (RectTransform)button.transform;
                Check(rect.anchoredPosition == new Vector2(1700, -100) && rect.sizeDelta == new Vector2(180, 42),
                    "withdraw is below the header, away from Continue");
                button.onClick.Invoke();
                Check(exits == 0 && original.Find("撤出確認") != null, "withdraw opens confirmation before exiting");
                original.Find("撤出確認/確認/取消").GetComponent<Button>().onClick.Invoke();
                Check(exits == 0 && stage.Page == original && stage.IsOpen && original.Find("撤出確認") == null &&
                    button.IsInteractable(), "cancel preserves choice page and restores input");
                button.onClick.Invoke();
                original.Find("撤出確認/確認/確定撤出").GetComponent<Button>().onClick.Invoke();
                Check(exits == 1, "confirm invokes the exit exactly once");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("STUDYABC FAIL: " + message);
        }
    }
}
#endif
