using System;
using System.Linq;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private (string filename, Action show)[] V1169CaptureSteps() => new (string, Action)[]
        {
            ("V1169_01_title.png", () => { }),
            ("V1169_01b_options.png", ui.ShowAudioOptions),
            ("V1169_02_hall.png", () =>
            {
                EnsureCaptureCourtyard();
                OpenHalls();
            }),
            ("V1169_03_map.png", () =>
            {
                ui.Scene.Close();
                OpenCaptureMap();
            }),
            ("V1169_04_diplomacy.png", () =>
            {
                state.SeedDiplomacyDemo();
                map.OpenDiplomacy(GameState.FindFaction("wulong"));
            }),
            ("V1169_05_recruit.png", () =>
            {
                map.Close();
                ui.Canvas.enabled = true;
                OpenRecruitment(data.Actions.First(action => action.type == "recruit"));
            }),
            ("V1169_06_people.png", () =>
            {
                AssignmentSystem.Commit(state, new[] { GameState.HeroId }, "capture");
                ShowSectRoster();
            }),
            ("V1169_07_manuals.png", ShowManuals),
            ("V1169_08_inventory.png", () => ShowSectInventory()),
            ("V1169_09_build.png", () =>
            {
                ui.CloseModal(force: true);
                RunAction(data.Actions.First(action => action.type == "build"));
            }),
            ("V1169_10_realm.png", () =>
            {
                if (choosingBuilding) CancelBuild();
                ui.CloseModal(force: true);
                EnterSecretRealm("遊歷");
            }),
            ("V1169_11_report.png", () =>
            {
                if (ui.SceneOpen) ui.Scene.Close();
                var report = state.EndMonth();
                ui.ShowMonthScroll("門派月報", report.Lines, report.Net, null);
            }),
            ("V1169_12_save.png", () =>
            {
                CaptureSaveSlots(true);
            }),
            ("V1169_12b_load.png", () => CaptureSaveSlots(false)),
            ("V1169_13_outgoing.png", () =>
            {
                ui.CloseModal(force: true);
                var faction = GameState.FindFaction("wulong");
                var action = GameState.DiploActionById("gift");
                int attitude = state.Attitude(faction);
                string result = state.DiploResolve(action, faction, new TalkModifiers(), .5f, true);
                ShowFactionAudience(DiplomacyAudience.Compose(state, faction, action.name, false,
                    "「薄禮聊表敬意，還望笑納。」", result.Split('\n')[0], DiplomacyAudience.Accepted, attitude), () => { });
            }),
            ("V1169_14_incoming.png", () =>
            {
                if (envoyCurtain != null)
                {
                    envoyCurtain.gameObject.SetActive(false);
                    Destroy(envoyCurtain.gameObject);
                    envoyCurtain = null;
                }
                var faction = GameState.FindFaction("huayue");
                state.FactionWorld.envoy = new FactionEnvoy { faction = faction.id, kind = "ultimatum", due = state.MonthStamp + 1 };
                int attitude = state.Attitude(faction);
                string result = state.AnswerFactionEnvoy("reject", out var outcome);
                ShowFactionAudience(DiplomacyAudience.Compose(state, faction, "最後通牒", true,
                    "「本派來此索取答覆。」", result, DiplomacyAudience.Stamp(outcome), attitude), () => { });
            })
        };
        private void CaptureSaveSlots(bool saving)
        {
            ui.ShowSaveSlots(saving, slot => new SaveSlotInfo
            {
                label = GameState.SlotLabel(slot), exists = slot == 1, dateText = state.Date,
                heroName = state.Protagonist.name, savedAt = "2026-12-10 02:05",
                silver = state.Silver, food = state.Food, disciples = state.Disciples.Count
            }, null, null, null);
        }
    }
}
