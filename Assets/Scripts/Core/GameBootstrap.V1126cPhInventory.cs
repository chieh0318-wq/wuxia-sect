using System;
using System.Linq;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private void ShowSectInventory(int category = 0)
        {
            string[] categories = { "裝備", "丹藥", "秘笈", "雜物" };
            var buttons = categories.Select((label, index) =>
                (index == category ? "【" + label + "】" : label, (Action)(() => ShowSectInventory(index))))
                .Append(("關閉", (Action)(() => ui.CloseModal(force: true)))).ToArray();
            ui.ShowCreation("庫房", new[] { categories[category] }, buttons, null);
            if (category == 0)
            {
                var gear = (state.Story.armoury ?? Array.Empty<GearItem>()).Where(item => item != null).ToArray();
                if (gear.Length == 0) Empty();
                foreach (var item in gear)
                    ui.CreationChoice($"【{item.grade}】{item.name}", $"{item.slot}・{item.Stats}　由掌門換上", null, () =>
                    {
                        Equip(item);
                        Finish();
                    }, icon: GearSlotIcon(item.slot));
            }
            else if (category == 1)
            {
                foreach (var medicine in GameState.SectMedicines)
                {
                    int count = LegacySystem.GetInventory(state.Story, medicine.id);
                    ui.CreationChoice($"{EffectText.ItemName(medicine.id)} ×{count}",
                        $"上陣時氣血 +{medicine.hp}、內力 +{medicine.qi}；平日療傷最多 {medicine.injury}", null,
                        count > 0 && state.Protagonist.injury > 0 ? () =>
                        {
                            LegacySystem.AddInventory(state.Story, medicine.id, -1);
                            state.Protagonist.injury = Math.Max(0, state.Protagonist.injury - medicine.injury);
                            Finish();
                        } : null, icon: medicine.id == "item_jiuzhuan" ? "item_pill_hp" : "act_item");
                }
            }
            else if (category == 2)
            {
                var manuals = (state.Story.inventory ?? Array.Empty<StoryValue>()).Where(entry => entry != null &&
                    entry.value > 0 && entry.id.StartsWith(GameState.StoredManualPrefix, StringComparison.Ordinal)).ToArray();
                // v1129 T50: duplicate-manual XP shares still waiting for the player.
                foreach (var bag in state.PendingShareBags.Where(entry => entry != null).ToArray())
                {
                    var owed = MartialArts.Find(bag.art);
                    ui.CreationChoice($"待分配：《{owed?.name ?? bag.art}》{EffectText.LineName(owed?.category)}經驗 {GameState.RemainingShares(bag)}／{bag.shares} 份",
                        $"{GameState.ShareText(bag.total)}；逾一旬未分配則交由門規。", null,
                        () => ShowShareBag(bag, () => ShowSectInventory(2)), icon: owed == null ? null : UiKit.SkillIcon(owed.category));
                }
                if (manuals.Length == 0 && state.PendingShareBags.Length == 0) Empty();
                foreach (var entry in manuals)
                {
                    string artId = entry.id.Substring(GameState.StoredManualPrefix.Length);
                    var art = MartialArts.Find(artId);
                    string name = art?.name ?? "佚名秘笈";
                    ui.CreationChoice($"《{name}》 ×{entry.value}", art?.desc, null,
                        () => ChooseManualReader(artId, name), icon: art == null ? null : UiKit.SkillIcon(art.category),
                        hoverTip: art == null ? null : () => ui.MartialArtTip(art, null));
                }
            }
            else ui.CreationChoice($"作坊材料 ×{state.Story.materials}", "用於營造與坊間工事。", null, null, icon: "skill_construction");

            void Empty() => ui.CreationChoice("庫中暫無此物", "", null, null);
            string GearSlotIcon(string slot) => slot switch
            {
                "武器" => "item_sword",
                "護腕" => "item_bracer",
                "飾品" => "item_trinket",
                "冠帽" => "item_robe",
                "衣袍" => "item_robe",
                "履靴" => "item_boots",
                _ => "item_sword"
            };
            void Finish()
            {
                if (!capturing) state.Save();
                ui.Refresh(state);
                ShowSectInventory(category);
            }
        }

        private void ChooseManualReader(string artId, string name)
        {
            ui.ShowCreation($"傳授《{name}》", Array.Empty<string>(),
                new (string, Action)[] { ("返回庫房", () => ShowSectInventory(2)) }, null);
            Add(state.Protagonist.name, GameState.HeroId);
            foreach (var member in state.Disciples) Add(member.name, member.id);

            void Add(string label, string id)
            {
                string block = state.StoredManualBlock(id, artId);
                ui.CreationChoice(label, block ?? "領用秘笈", null, block != null ? null : () =>
                {
                    string result = state.AssignStoredManual(id, artId);
                    if (!capturing) state.Save();
                    ShowSectInventory(2);
                    ui.Message(result);
                });
            }
        }
    }
}
