using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>v1124 C18 山門堂口: found, upgrade and use the halls; unlocks follow reputation, resources and story.</summary>
    public sealed partial class GameBootstrap
    {
        private string hallMessage;

        private string focusedHall;

        private void PlaceFoundedHalls()
        {
            var halls = HallCatalog.Data.halls;
            for (int i = 0; i < halls.Length; i++)
                if (state.HallLevel(halls[i].id) > 0) world?.PlaceFoundedHall(halls[i].id, halls[i].name, i);
        }

        private void OpenHalls() => OpenHallScene(null);

        private void OpenHallScene(string id)
        {
            if (state == null) return;
            LeaveCourtyardForScene();
            ui.CloseModal(force: true);
            hallMessage = null;
            focusedHall = id;
            ui.Scene.Begin("山門堂口", $"{state.SectLabel}　{state.DateWithDay}", "sect_halls");
            ShowHalls();
        }

        private void ShowHalls()
        {
            var cards = HallCatalog.Data.halls.Where(hall => focusedHall == null || hall.id == focusedHall).Select(hall =>
            {
                int level = state.HallLevel(hall.id);
                var card = new HallCard
                {
                    id = hall.id, name = hall.name, icon = hall.icon, art = hall.art, desc = hall.desc, summary = hall.summary,
                    founded = level > 0,
                    level = level > 0 ? $"{level}／{hall.maxLevel} 級" : state.HallUnlocked(hall) ? "可興建" : "未解鎖",
                    requirements = state.HallRequirements(hall).ToList()
                };
                if (level > 0)
                    foreach (var function in hall.functions)
                    {
                        string block = state.HallFunctionBlock(function);
                        string cost = string.Join("・", new[]
                        {
                            function.ap > 0 ? $"行動力 {function.ap}" : null, function.silver > 0 ? $"銀 {function.silver}" : null,
                            function.food > 0 ? $"糧 {function.food}" : null
                        }.Where(part => part != null));
                        card.functions.Add(($"{function.name}　{cost}", block ?? function.desc,
                            block == null ? () => UseHall(hall, function) : null));
                    }
                if (level < hall.maxLevel)
                {
                    var price = state.HallCost(hall);
                    string block = state.HallBuildBlock(hall);
                    foreach (string worker in SectUI.AssignmentMembers(state, false))
                    {
                        if (AssignmentSystem.Block(state, worker, "build", hall.ap) != null ||
                            state.HallBuildBlock(hall, worker) != null) continue;
                        block = null;
                        var quote = state.SupervisedHallCost(hall, worker);
                        if (quote.silver < price.silver) price = quote;
                    }
                    string cost = $"銀 {price.silver}" + (price.food > 0 ? $"・糧 {price.food}" : "") + $"・行動力 {hall.ap}";
                    string diff = level > 0 ? HallUpgradeDiff(hall, level) : "";
                    string tip = (block == null ? cost : $"{cost}　{block}") + (string.IsNullOrEmpty(diff) ? "" : $"\n{diff}");
                    card.build = (level > 0 ? $"擴建為 {level + 1} 級" : $"興建{hall.name}", tip,
                        block == null ? () => BuildHall(hall) : null);
                }
                return card;
            }).ToList();
            int founded = HallCatalog.Data.halls.Count(hall => state.HallLevel(hall.id) > 0);
            string header = $"已建堂口 {founded}／{HallCatalog.Data.halls.Length}　聲望 {state.Reputation}　銀兩 {state.Silver}　糧食 {state.Food}" +
                $"　行動力 {state.ActionPoints}／{state.ApMax}　　堂口隨聲望、資源與劇情逐步開放；每月結算時依等級生效。";
            ui.ShowHalls(cards, header, hallMessage, () => CloseScene(hallMessage));
        }

        private static string HallUpgradeDiff(HallData hall, int level)
        {
            int next = level + 1;
            return hall.id switch
            {
                "training_hall" => $"升級變化：每月主修 +{0.4f * level:0.#}→+{0.4f * next:0.#}・閉關 +{2.5f + level:0.#}→+{2.5f + next:0.#}",
                "forge_hall" => $"升級變化：每月銀 +{4 * level}→+{4 * next}・打造精品／神兵機率提升（{level}級→{next}級）",
                "pharmacy_hall" => $"升級變化：每月療傷 +{level}→+{next}" + (next == 2 ? "・開爐解鎖九轉回元丹×1" : ""),
                "guest_hall" => $"升級變化：每月銀 +{3 * level}→+{3 * next}・聲望 +{level}→+{next}",
                "scripture_tower" => $"升級變化：每月全體弟子進度 +{0.5f * level:0.#}→+{0.5f * next:0.#}",
                _ => $"升級變化：堂口等級 {level} 級 → {next} 級"
            };
        }

        private void BuildHall(HallData hall) =>
            ui.ChooseAssignment(state, hall.name, "build", 1, party => BuildHall(hall, party[0]), ShowHalls,
                preview: id => $"銀 {state.SupervisedHallCost(hall, id).silver}", apCost: hall.ap,
                extraBlock: id => state.HallBuildBlock(hall, id));

        private void BuildHall(HallData hall, string worker)
        {
            hallMessage = state.BuildHall(hall, worker);
            PlaceFoundedHalls();
            AudioManager.Play(state.HallLevel(hall.id) > 0 ? "complete" : "page");
            ui.Refresh(state);
            ShowHalls();
        }

        private void UseHall(HallData hall, HallFunction function)
        {
            switch (function.target)
            {
                case "person":
                    ui.ChooseAssignment(state, function.name, function.id, 1, party => RunHall(hall, function, party[0]), ShowHalls);
                    return;
                case "slot":
                    void OpenSlotPicker()
                    {
                        ui.ShowHallTargets(function.name, function.desc, HallCatalog.Data.slots.Select(slot =>
                        {
                            var worn = state.Equipped(slot);
                            string sub = slot == "武器"
                                ? (worn == null ? "目前未裝備・點選後可挑選兵器種類" : $"現有：【{worn.grade}】{worn.name}・點選挑選兵器")
                                : (worn == null ? "目前未裝備" : $"現有：【{worn.grade}】{worn.name}");
                            return (slot, slot, sub, UiKit.Icon(UiKit.SlotIcon(slot)));
                        }).ToList(), slot =>
                        {
                            if (slot != "武器") { RunHall(hall, function, slot); return; }
                            var kindTargets = new List<(string id, string label, string sub, Texture2D image)>
                            {
                                ("武器:random", "隨機兵器", "不限種類，由鑄造匠師依爐火機緣鍛打", UiKit.Icon("item_sword"))
                            };
                            foreach (string wk in GameState.WeaponKinds)
                            {
                                string lbl = GearItem.WeaponKindLabel(wk);
                                kindTargets.Add(($"武器:{wk}", $"{lbl}兵器",
                                    $"稱手契合：{lbl}招式威力 +15%・命中 +5%（基礎屬性通用）",
                                    UiKit.Icon(wk == "music" ? "item_guqin" : wk == "blade" ? "item_blade" : wk == "sword" ? "item_sword" : "skill_" + wk)));
                            }
                            ui.ShowHallTargets("選擇兵器種類",
                                "打造對應武學稱手兵器（基礎屬性全門通用，對應武學額外 +15% 威力）",
                                kindTargets, picked => RunHall(hall, function, picked), OpenSlotPicker);
                        }, ShowHalls);
                    }
                    OpenSlotPicker();
                    return;
                default:
                    RunHall(hall, function, null);
                    return;
            }
        }

        private void RunHall(HallData hall, HallFunction function, string target)
        {
            if (function.target != "person")
            {
                ui.ChooseAssignment(state, function.name, function.id, 1,
                    party => CompleteHallFunction(hall, function, target, party[0]), ShowHalls);
                return;
            }
            CompleteHallFunction(hall, function, target, target);
        }

        private void CompleteHallFunction(HallData hall, HallFunction function, string target, string worker)
        {
            var before = ActionSnapshot();
            hallMessage = state.RunHallFunction(hall, function, target, worker);
            AudioManager.Play(function.id == "forge" ? "complete" : "page");
            ui.Refresh(state);
            ShowActionResult(function.name, before, hallMessage, ShowHalls);
        }
    }
}
