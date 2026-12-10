using System;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        // V1170: storeroom painting check. Seeds a few capture-only items so every tab shows real cards.
        private (string filename, Action show)[] V1170CaptureSteps() => new (string, Action)[]
        {
            ("V1170_01_storeroom_gear.png", () =>
            {
                EnsureCaptureCourtyard();
                ui.CloseModal(force: true);
                if ((state.Story.armoury?.Length ?? 0) == 0)
                    state.Story.armoury = new[]
                    {
                        GameState.MakeGear("武器", 2, weaponKind: "sword"), GameState.MakeGear("衣袍", 1),
                        GameState.MakeGear("護腕", 1), GameState.MakeGear("履靴", 0)
                    };
                foreach (var medicine in GameState.SectMedicines)
                    if (LegacySystem.GetInventory(state.Story, medicine.id) <= 0)
                        LegacySystem.AddInventory(state.Story, medicine.id, 2);
                if (LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + "tiedan_dao") <= 0)
                    state.StoreRealmManual("tiedan_dao");
                if (state.Protagonist.injury <= 0) state.Protagonist.injury = 2;
                ui.Refresh(state);
                ShowSectInventory(0);
            }),
            ("V1170_02_storeroom_pills.png", () => ShowSectInventory(1)),
            ("V1170_03_storeroom_manuals.png", () => ShowSectInventory(2)),
            ("V1170_04_storeroom_misc.png", () => ShowSectInventory(3)),
            ("V1170_05_manuals_pills.png", ShowManuals),
            ("V1170_06_manual_handover.png", () =>
            {
                var art = MartialArts.Find("tiedan_dao");
                ChooseManualReader("tiedan_dao", art?.name ?? "佚名秘笈");
            }),
        };
    }
}
