using System;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private RectTransform envoyCurtain;

        private void ShowFactionEnvoy()
        {
            var offer = state.FactionWorld.envoy;
            if (offer == null) return;
            if (offer.kind == "league") // v1129 S2C: 別人來請你助陣 — join the league against another realm
            {
                string leader = GameState.FindFaction(offer.faction).Label, target = GameState.FindFaction(offer.target)?.Label ?? offer.target;
                ui.ShowCreation($"{leader}來使・{GameState.OfferLabel(offer.kind)}",
                    new[] { $"限 {(offer.due - 1) % 12 + 1} 月答覆。", LeagueText.InviteSpeech(leader, target),
                        $"答應後，攻打{target}山門時，盟中各派各遣至多三名非掌門高手助陣；盟約一年為期。拒絕則{leader}態度 −5。" },
                    new (string, Action)[]
                    {
                        ("答應", () => Answer("accept")),
                        ("拒絕", () => Answer("reject")),
                        ("稍候", () => ui.CloseModal(force: true))
                    }, null);
                return;
            }
            string terms = offer.silver == 0 && offer.food == 0 ? "無須交付銀糧。" :
                $"對價　銀兩 {offer.silver}、糧食 {offer.food}。";
            string consequence = offer.kind == "ultimatum" ? "拒絕或逾期，對方將發兵。" : "議約不成，兩月後方可再議。";
            if ((offer.kind is "submission" or "foreign_aid") &&
                GameState.Patronage(GameState.FindFaction(offer.faction)) is PatronageTerms duties)
                terms += "\n" + duties.Benefit + duties.Cost;
            ui.ShowCreation($"{GameState.FindFaction(offer.faction).Label}來使・{GameState.OfferLabel(offer.kind)}",
                new[] { $"限 {(offer.due - 1) % 12 + 1} 月答覆。", terms, consequence },
                new (string, Action)[]
                {
                    ("答應", () => Answer("accept")),
                    ("還價", () => Answer("counter")),
                    ("拒絕", () => Reply("reject")),
                    ("稍候", () => ui.CloseModal(force: true))
                }, null);

            void Reply(string answer)
            {
                if (offer.kind != "ultimatum")
                {
                    Answer(answer);
                    return;
                }
                ui.ShowModal("確認拒絕最後通牒", new[] { consequence },
                    new (string, Action)[] { ("返回", ShowFactionEnvoy), ("確認拒絕", () => Answer(answer)) },
                    closed: ShowFactionEnvoy);
            }

            void Answer(string answer)
            {
                var faction = GameState.FindFaction(offer.faction);
                int attitude = faction == null ? 0 : state.Attitude(faction);
                string result = state.AnswerFactionEnvoy(answer, out var outcome);
                if (state.FactionWorld.envoy == null) ui.CloseModal(force: true);
                ui.Refresh(state);
                if (!capturing) state.Save();
                if (!capturing && faction != null && DiplomacyAudience.Enabled && outcome != GameState.EnvoyOutcome.Blocked)
                {
                    string title = GameState.OfferLabel(offer.kind);
                    var scene = DiplomacyAudience.Compose(state, faction, title, true, $"「奉命來議{title}。」",
                        result, DiplomacyAudience.Stamp(outcome), attitude);
                    ShowFactionAudience(scene, () => ui.Message(result));
                    return;
                }
                ui.Message(result);
            }
        }

        private void ShowFactionAudience(DiplomacyAudience.Scene scene, Action finished)
        {
            envoyCurtain = MapUi.Panel(ui.Canvas.transform, "使節接見", 0, 0, 1920, 1080,
                new Color(.02f, .02f, .02f, .95f));
            envoyCurtain.anchorMin = Vector2.zero;
            envoyCurtain.anchorMax = Vector2.one;
            envoyCurtain.offsetMin = envoyCurtain.offsetMax = Vector2.zero;
            var stage = MapUi.Rect(envoyCurtain, "接見舞臺", 0, 0, 1600, 900);
            stage.anchorMin = stage.anchorMax = stage.pivot = Vector2.one * .5f;
            stage.anchoredPosition = Vector2.zero;
            void Close()
            {
                envoyCurtain.gameObject.SetActive(false);
                Destroy(envoyCurtain.gameObject);
                envoyCurtain = null;
                finished();
            }

            if (!DiplomacyAudience.Show(stage, scene, Close)) Close();
        }
    }
}
