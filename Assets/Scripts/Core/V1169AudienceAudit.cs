#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class V1169AudienceAudit
    {
        public static void Run()
        {
            var data = GameData.Load();
            var faction = GameState.FindFaction("wulong");
            string key = DiplomacyAudience.SettingKey;
            bool hadPreference = PlayerPrefs.HasKey(key);
            int previous = PlayerPrefs.GetInt(key, 1);
            var root = new GameObject("Audience audit", typeof(RectTransform));
            try
            {
                PlayerPrefs.DeleteKey(key);
                Check(DiplomacyAudience.Enabled, "an old preferences file defaults to enabled");

                foreach (var action in Diplomacy.Data.actions)
                {
                    Check(DiplomacyDialogue.Data.actions.Any(scene => scene.id == action.id && scene.options.Length > 0),
                        "dispatch entry for " + action.id);
                    foreach (bool success in new[] { true, false })
                    {
                        var state = new GameState(data);
                        var opponent = GameState.FindFaction("wulong");
                        int attitude = state.Attitude(opponent);
                        string result = state.DiploResolve(action, opponent, new TalkModifiers(), .5f, success);
                        string reply = Diplomacy.Fill(success ? action.success : action.failure, opponent);
                        var scene = DiplomacyAudience.Compose(state, opponent, action.name, false,
                            "「本派前來商議" + action.name + "。」", reply, DiplomacyAudience.Stamp(success), attitude);
                        CheckScene(scene);
                        Check(scene.Lines.Last() == reply && result.Contains(reply), "same settled reply for " + action.id);
                        Check(scene.Stamp == (success ? "成" : "拒"), "settlement seal for " + action.id);
                    }
                }

                foreach (var incident in Diplomacy.Data.events)
                {
                    var state = new GameState(data);
                    state.Story.diploEvent = incident.id;
                    state.Story.diploEventTarget = faction.id;
                    string result = state.ResolveDiploEvent(0, prepaid: true);
                    var scene = DiplomacyAudience.Compose(state, faction, incident.title, true,
                        Diplomacy.Fill(incident.text, faction), result.Split('\n')[0], DiplomacyAudience.Replied, 0);
                    CheckScene(scene);
                    Check(scene.Stamp == "已覆" && state.PendingDiploEvent == null, "resolved incident " + incident.id);
                }

                foreach (string kind in new[] { "trade", "aid", "peace", "ultimatum", "submission", "foreign_aid", "league" })
                {
                    var state = new GameState(data);
                    state.FactionWorld.envoy = new FactionEnvoy { faction = faction.id, kind = kind, due = state.MonthStamp + 1 };
                    var answer = kind == "ultimatum" ? "reject" : "accept";
                    string title = GameState.OfferLabel(kind);
                    string result = state.AnswerFactionEnvoy(answer, out var outcome);
                    string stamp = DiplomacyAudience.Stamp(outcome);
                    if (outcome == GameState.EnvoyOutcome.Blocked)
                    {
                        Check(stamp == null && !string.IsNullOrWhiteSpace(result), "blocked offer " + kind);
                        continue;
                    }
                    var scene = DiplomacyAudience.Compose(state, faction, title, true, "奉命來議" + title, result, stamp, 0);
                    CheckScene(scene);
                    Check(scene.Lines.Last() == result, "actual offer result for " + kind);
                    Check(stamp == (outcome == GameState.EnvoyOutcome.Hostile ? "交惡" :
                        outcome == GameState.EnvoyOutcome.Accepted ? "成" : "拒"), "offer seal for " + kind);
                }

                PlayerPrefs.SetInt(key, 0);
                bool played = DiplomacyAudience.Show((RectTransform)root.transform, null, () => { });
                Check(!played && root.transform.childCount == 0, "disabled preference bypasses the audience");
                Debug.Log("V1169 Audience PASS");
            }
            finally
            {
                if (hadPreference) PlayerPrefs.SetInt(key, previous);
                else PlayerPrefs.DeleteKey(key);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CheckScene(DiplomacyAudience.Scene scene)
        {
            Check(scene.Background != null && scene.EnvoyPortrait != null && scene.HostPortrait != null,
                "venue and both portraits for " + scene.Title);
            Check(scene.Lines.Length is >= 2 and <= 4 && scene.Lines.All(line => !string.IsNullOrWhiteSpace(line)),
                "dialogue for " + scene.Title);
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("V1169 Audience: " + message);
        }
    }
}
#endif
