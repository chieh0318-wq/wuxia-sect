using System;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        internal Action OpenSaveSlotsMenu;
        internal Action OpenLoadSlotsMenu;

        /// <summary>Koei Shinsei style multi-slot Save / Load screen (1 Auto-Save + 5 Manual Slots).</summary>
        internal void ShowSaveSlots(bool saveMode, Func<int, SaveSlotInfo> readSlot, Action<int> onPick, Action<int> onDelete, Action back)
        {
            string title = saveMode ? "儲存遊戲・選擇存檔格" : "讀取存檔・選擇存檔格";
            string sub = saveMode
                ? "請選擇 1～5 號手動存檔格儲存進度；自動存檔槽由每旬結算自動更新，不會覆蓋您的手動存檔。"
                : "請選擇要讀取的存檔格（含自動存檔與 5 組手動存檔）。";
            ShowCreation(title, new[] { sub }, new[] { ("返回", back) }, null);

            for (int slot = 0; slot <= GameState.ManualSaveSlots; slot++)
            {
                var info = readSlot(slot);
                bool isAuto = slot == 0;
                int captured = slot;

                var row = CreationRow("存檔格_" + slot, 96);
                var bg = row.gameObject.AddComponent<Image>();
                bg.color = isAuto ? new Color(0.11f, 0.14f, 0.21f, 0.94f) : KoeiUiKit.IndigoButton;
                KoeiUiKit.AddKoeiCorners(row, 10, 1.6f, info.exists ? KoeiUiKit.GoldAntique : KoeiUiKit.GoldLine);
                if (isAuto) UiKit.AccentStripe(row, KoeiUiKit.GoldBright, 5);

                string tag = isAuto ? "【自動】" : $"【{info.label}】";
                string head = info.exists
                    ? $"{tag} {info.heroName}　・　{info.dateText}"
                    : $"{tag} （空存檔格）";
                string detail = info.exists
                    ? $"銀兩 {info.silver}　｜　糧食 {info.food}　｜　門人 {info.disciples}\n存檔時間 {info.savedAt}"
                    : (isAuto ? "每旬結算後會自動寫入此槽。" : "尚未儲存進度，可隨時存入。");

                var tLbl = Label(row, head, 21, TextAnchor.MiddleLeft);
                tLbl.font = UiKit.Font("Names", font);
                tLbl.color = info.exists ? KoeiUiKit.GoldBright : KoeiUiKit.IvoryMuted;
                Anchor(tLbl.rectTransform, new(0, 1), new(1, 1), new(18, -42), new(-270, -8));

                var dLbl = Label(row, detail, 17, TextAnchor.MiddleLeft);
                dLbl.color = info.exists ? KoeiUiKit.Ivory : KoeiUiKit.GoldMuted;
                Anchor(dLbl.rectTransform, Vector2.zero, Vector2.one, new(18, 8), new(-270, -42));

                void Confirm(string action, string effect, Action<int> commit)
                {
                    if (commit == null) return;
                    void ReturnToSlots() => ShowSaveSlots(saveMode, readSlot, onPick, onDelete, back);
                    ShowModal(action, new[] { head, effect },
                        new (string, Action)[] { ("取消", ReturnToSlots), ("確認" + action, () => commit(captured)) },
                        closed: ReturnToSlots);
                }

                if (saveMode)
                {
                    if (isAuto)
                    {
                        var autoTag = Label(row, "自動專用", 18, TextAnchor.MiddleCenter);
                        autoTag.color = KoeiUiKit.GoldMuted;
                        Anchor(autoTag.rectTransform, new(1, 0.5f), new(1, 0.5f), new(-148, -22), new(-16, 22));
                    }
                    else
                    {
                        var saveBtn = Button(row, info.exists ? "覆蓋存檔" : "存入此格", () =>
                        {
                            if (info.exists) Confirm("覆蓋存檔", "原有進度將由目前進度取代。", onPick);
                            else onPick?.Invoke(captured);
                        });
                        StyleKoeiButton(saveBtn, true);
                        Anchor(saveBtn, new(1, 0.5f), new(1, 0.5f), new(-246, -24), new(-116, 24));
                        if (info.exists)
                        {
                            var delBtn = Button(row, "刪除", () => Confirm("刪除存檔", "此格的已存進度將被刪除。", onDelete));
                            StyleKoeiButton(delBtn, false);
                            Anchor(delBtn, new(1, 0.5f), new(1, 0.5f), new(-106, -24), new(-14, 24));
                        }
                    }
                }
                else
                {
                    if (info.exists)
                    {
                        var loadBtn = Button(row, "讀取此檔", () => onPick?.Invoke(captured));
                        StyleKoeiButton(loadBtn, true);
                        Anchor(loadBtn, new(1, 0.5f), new(1, 0.5f), new(-246, -24), new(-116, 24));
                        var delBtn = Button(row, "刪除", () => Confirm("刪除存檔", "此格的已存進度將被刪除。", onDelete));
                        StyleKoeiButton(delBtn, false);
                        Anchor(delBtn, new(1, 0.5f), new(1, 0.5f), new(-106, -24), new(-14, 24));
                    }
                }
            }
        }
    }
}
