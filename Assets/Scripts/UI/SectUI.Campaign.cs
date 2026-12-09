using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        internal void ShowCampaign(SectCampaign battle, string title, MonoBehaviour runner, GameState state,
            MapFaction faction, int apCost, Func<bool> begin, Action<bool> finish, Action back, bool capturing)
        {
            var board = Panel("SectCampaign", canvas, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var layer = board.GetComponent<Image>();
            layer.color = new Color(.12f, .17f, .16f);
            Canvas.ForceUpdateCanvases();
            bool fighting = false;
            bool closing = false;
            int allyPage = 0, enemyPage = 0;
            string message = "場上各四人，其餘依名冊順序補位。";
            void Exit(bool won)
            {
                if (closing) return;
                closing = true;
                UiBack.Pop(board);
                UnityEngine.Object.Destroy(board.gameObject);
                if (fighting) finish(won);
                else back?.Invoke();
            }

            void Draw()
            {
                AudioManager.Music("siege");
                for (int i = board.childCount - 1; i >= 0; i--)
                {
                    var old = board.GetChild(i);
                    old.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(old.gameObject);
                }
                var stage = MapUi.Rect(board, "戰場", 0, 0, 1400, 740);
                stage.anchorMin = stage.anchorMax = new Vector2(.5f, .5f);
                stage.pivot = new Vector2(.5f, .5f);
                stage.anchoredPosition = Vector2.zero;
                stage.localScale = Vector3.one * Mathf.Min(board.rect.width * .95f / 1400, board.rect.height * .94f / 740);
                var backdrop = Resources.Load<Texture2D>("Campaign/Pass");
                if (backdrop != null)
                {
                    var image = stage.gameObject.AddComponent<RawImage>();
                    image.texture = backdrop;
                    image.color = new Color(.62f, .64f, .57f);
                    image.raycastTarget = false;
                }
                SeasonArt.Layer(stage, state.Season, .55f);
                var header = MapUi.Kit(stage, "軍令", 15, 12, 1370, 85, "Lacquer");
                MapUi.Text(header, title, 20, 4, 980, 44, 32, MapUi.Gold);
                string status = battle.Surprise ? "突襲・無法選陣" : $"守備加成 {battle.Prepared}";
                MapUi.Text(header, $"第 {battle.Round} 回合　士氣 {battle.Morale:+0;-0;0}　{status}",
                    20, 48, 1000, 27, 19, Color.white);
                MapUi.Button(header, fighting ? "撤退" : "返回", 1205, 21, 142, 43,
                    () => Exit(battle.Won), MapUi.Red);
                DrawArmy(battle.Allies, true);
                DrawArmy(battle.Enemies, false);
                var orders = MapUi.Docket(stage, "軍帳", 15, 525, 1370, 200);
                MapUi.Text(orders, message, 22, 15, 1315, 42, 20, MapUi.Ink);
                if (!fighting)
                {
                    if (!battle.Surprise)
                    {
                        for (int i = 0; i < SectCampaign.FormationNames.Length; i++)
                        {
                            var formation = (WarFormation)i;
                            MapUi.Button(orders, SectCampaign.FormationNames[i], 22 + i * 226, 126, 211, 48,
                                () => { battle.Formation = formation; Draw(); },
                                battle.Formation == formation ? MapUi.Red : (Color?)null);
                        }
                    }
                    MapUi.Button(orders, apCost > 0 ? $"開戰　行動力 {apCost}" : "開戰", 1108, 126, 228, 48, () =>
                    {
                        if (!begin()) { message = "出戰條件有變，請返回調整。"; Draw(); return; }
                        battle.Deploy();
                        fighting = true;
                        message = "出令後雙方按速度交鋒。強攻消耗內力，整軍恢復內力並加強防守。";
                        Draw();
                    }, MapUi.Red);
                    return;
                }
                if (battle.Finished)
                {
                    MapUi.Button(orders, "收兵", 1178, 110, 158, 48, () => Exit(battle.Won), MapUi.Red);
                    return;
                }
                MapUi.Button(orders, "強攻", 22, 110, 156, 48, () => Turn(false), MapUi.Red);
                MapUi.Button(orders, "整軍", 194, 110, 156, 48, () => Turn(true));
                if (battle.CanDuel)
                    MapUi.Button(orders, "主將對決 ›", 366, 110, 190, 48, Duel);
                void Turn(bool rally)
                {
                    message = battle.Advance(rally);
                    Draw();
                }

                void DrawArmy(WarUnit[] army, bool allies)
                {
                    float x = allies ? 23 : 713;
                    string name = allies ? "本門出戰名冊" : faction.Label;
                    MapUi.Text(stage, name, x, 103, 655, 35, 27, Color.white, TextAnchor.MiddleCenter);
                    const int pageSize = 16;
                    int page = allies ? allyPage : enemyPage;
                    var onField = battle.Field(allies);
                    var pageUnits = army.Skip(page * pageSize).Take(pageSize).ToArray();
                    for (int i = 0; i < pageUnits.Length; i++)
                    {
                        var unit = pageUnits[i];
                        float y = 148 + i / 4 * 78;
                        var tile = MapUi.Panel(stage, "人物", x + i % 4 * 163, y, 159, 74,
                            allies ? new Color(.15f, .27f, .22f, .97f) : new Color(.34f, .19f, .16f, .97f));
                        if (!string.IsNullOrEmpty(unit.Portrait))
                        {
                            var portrait = PortraitService.Resolve(unit.Portrait);
                            if (portrait != null) MapUi.Portrait(tile, portrait, 4, 4, 24, 26);
                        }
                        var label = MapUi.Text(tile, unit.Name, 30, 0, 124, 31, 16, Color.white, TextAnchor.MiddleCenter);
                        label.resizeTextForBestFit = true;
                        label.resizeTextMinSize = 12;
                        string position = !fighting ? (onField.Contains(unit) ? "先發" : "後備")
                            : !unit.Alive ? "退場" : onField.Contains(unit) ? "場上" : "後備";
                        MapUi.Text(tile, $"{unit.Rank}　{(unit.Guest ? "外援・" : "")}{position}",
                            4, 31, 150, 27, 16, Color.white, TextAnchor.MiddleCenter);
                        if (fighting && unit.Alive)
                        {
                            MapUi.Panel(tile, "氣血底", 6, 62, 147, 4, MapUi.Ink);
                            MapUi.Panel(tile, "氣血", 6, 62, 147f * unit.Health / unit.MaxHealth, 4, new Color(.65f, .26f, .21f));
                        }
                    }
                    if (army.Length > pageSize)
                    {
                        void Page(int direction)
                        {
                            if (allies) allyPage += direction;
                            else enemyPage += direction;
                            Draw();
                        }
                        MapUi.Button(stage, "上一頁", x + 170, 470, 125, 38, () => Page(-1)).interactable = page > 0;
                        MapUi.Button(stage, "下一頁", x + 360, 470, 125, 38, () => Page(1)).interactable = (page + 1) * pageSize < army.Length;
                    }
                }
            }

            void Duel()
            {
                board.gameObject.SetActive(false);
                StartTurnBattle(state, new BattleRequest
                {
                    ground = BattleGround.Fortification, expeditionParty = new[] { battle.Allies[0].Id },
                    enemyCount = 1, gateFaction = faction, enemyLeadName = battle.Enemies[0].Name,
                    enemyLeadPortrait = battle.Enemies[0].Portrait, leadAsStandee = true, commanderDuel = true,
                    onComplete = won =>
                    {
                        battle.ResolveDuel(won);
                        state.RecordCommanderDuel(faction, battle.Allies[0].Id, won); // v1126b 決定 3: 天下第一
                        message = won ? "主將對決得勝，全軍士氣上揚。" : "主將對決失利，全軍士氣下降。";
                        board.gameObject.SetActive(true);
                        RegisterBack();
                        Draw();
                    }
                }, runner, captureRound: capturing ? _ => { } : null);
            }

            void RegisterBack() => UiBack.Push(() =>
            {
                if (!fighting || battle.Finished) Exit(battle.Won);
                else Exit(false);
            }, () => board != null && board.gameObject.activeSelf, board);
            RegisterBack();
            Draw();
        }
    }
}
