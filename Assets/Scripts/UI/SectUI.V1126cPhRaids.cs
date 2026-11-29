using System;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        private RectTransform raidAlert;
        private Text raidAlertLabel;

        internal void BindRaidAlert(Action open)
        {
            if (raidAlert != null) return;
            raidAlert = Button(canvas, "", open);
            var anchorRef = canvas.Find("門派資源") ?? canvas.Find("Top left crest");
            if (anchorRef != null)
                raidAlert.SetSiblingIndex(anchorRef.GetSiblingIndex() + 1);
            Anchor(raidAlert, new Vector2(.5f, 1), new Vector2(.5f, 1),
                new Vector2(-320, -142), new Vector2(320, -92));
            StyleKoeiButton(raidAlert, true);
            raidAlertLabel = raidAlert.GetComponentInChildren<Text>();
            raidAlert.gameObject.SetActive(false);
        }

        private void RefreshRaidAlert(GameState state)
        {
            if (raidAlert == null) return;
            var raid = state.Story.sectRaid;
            bool active = raid != null && raid.troops > 0 && !string.IsNullOrEmpty(raid.faction);
            raidAlert.gameObject.SetActive(active);
            if (!active) return;
            string foe = GameState.FindFaction(raid.faction)?.Label ?? raid.faction;
            string eta = state.RaidReady ? "已抵山門" : $"距抵達尚有 {raid.due - state.MonthStamp} 月";
            string next = state.RaidReady ? "迎戰" : raid.guards?.Length > 0 ? "查看守備" : "指派守將";
            raidAlertLabel.text = $"軍情｜{foe}・兵力 {raid.troops}・{eta}　{next} ›";
        }
    }
}
