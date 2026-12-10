using System;
using System.Linq;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        // V1170: every storeroom / manual page shares the storeroom painting (owner's pick, version A).
        private const string StoreroomArt = "Story/v1170_storeroom";

        private void ShowSectInventory(int category = 0)
        {
            if (category == 0 && state.UnseenGearCount > 0)
            {
                state.ClearUnseenGear();
                ui.Refresh(state);
            }
            string[] categories = { "裝備", "丹藥", "秘笈", "雜物" };
            var buttons = categories.Select((label, index) =>
                (index == category ? "【" + label + "】" : label, (Action)(() => ShowSectInventory(index))))
                .Append(("關閉", (Action)(() => ui.CloseModal(force: true)))).ToArray();
            var gear = (state.Story.armoury ?? Array.Empty<GearItem>())
                .Where(item => item != null)
                .OrderByDescending(item => item.Power)
                .ToArray();
            var manuals = (state.Story.inventory ?? Array.Empty<StoryValue>()).Where(entry => entry != null &&
                entry.value > 0 && entry.id.StartsWith(GameState.StoredManualPrefix, StringComparison.Ordinal)).ToArray();
            // V1169B: the heading says what this tab holds and how to use it; an empty tab says so in the heading
            // instead of a greyed-out card that read like a disabled button.
            string heading = category switch
            {
                0 => gear.Length == 0 ? "裝備　庫中暫無裝備。" : $"裝備　共 {gear.Length} 件。點選一件，分配給門人。",
                1 => state.Protagonist.injury > 0 ? $"丹藥　掌門目前傷勢 {state.Protagonist.injury}，點選有存量的丹藥服用。"
                    : "丹藥　掌門目前無傷，暫不需服用。",
                2 => manuals.Length == 0 && state.PendingShareBags.Length == 0 ? "秘笈　庫中暫無秘笈。"
                    : "秘笈　點選一部，交給門人領用（滑鼠停留可看武學說明）。",
                _ => "雜物"
            };
            ui.ShowCreation("庫房", new[] { heading }, buttons, null, backdropArt: StoreroomArt);
            if (category == 0)
            {
                foreach (var item in gear)
                {
                    var captured = item;
                    ui.CreationChoice($"[{item.slot}]【{item.grade}】{item.name}", $"{item.Stats}　（點選分配給門人）", null,
                        () => ChooseGearRecipient(captured), icon: GameState.GearIconFor(captured, captured.slot));
                }
            }
            else if (category == 1)
            {
                foreach (var medicine in GameState.SectMedicines)
                {
                    int count = LegacySystem.GetInventory(state.Story, medicine.id);
                    string unusable = count <= 0 ? "　（庫存已空）" : state.Protagonist.injury <= 0 ? "　（掌門無傷，暫不需服用）" : "";
                    ui.CreationChoice($"{EffectText.ItemName(medicine.id)} ×{count}",
                        $"上陣時氣血 +{medicine.hp}、內力 +{medicine.qi}；平日療傷最多 {medicine.injury}{unusable}", null,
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
                // v1129 T50: duplicate-manual XP shares still waiting for the player.
                foreach (var bag in state.PendingShareBags.Where(entry => entry != null).ToArray())
                {
                    var owed = MartialArts.Find(bag.art);
                    ui.CreationChoice($"待分配：《{owed?.name ?? bag.art}》{EffectText.LineName(owed?.category)}經驗 {GameState.RemainingShares(bag)}／{bag.shares} 份",
                        $"{GameState.ShareText(bag.total)}；逾一旬未分配則交由門規。", null,
                        () => ShowShareBag(bag, () => ShowSectInventory(2)), icon: owed == null ? null : UiKit.SkillIcon(owed.category));
                }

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


            void Finish()
            {
                if (!capturing) state.Save();
                ui.Refresh(state);
                ShowSectInventory(category);
            }
        }

        private void ChooseGearRecipient(GearItem item)
        {
            if (item == null) { ShowSectInventory(0); return; }

            string itemKind = item.EffectiveWeaponKind;
            string itemKindLabel = GearItem.WeaponKindLabel(itemKind);
            (int tier, string badge) MatchFor(string id, DiscipleData d)
            {
                if (string.IsNullOrEmpty(itemKind)) return (0, null);
                var lines = state.MemberLines(id);
                string major = id == GameState.HeroId ? state.Protagonist.major : RankSystem.BestCombat(lines)?.id;
                string study = state.CurrentStudyLine(id)?.id;
                if (major == itemKind || study == itemKind)
                    return (2, $"★稱手・{itemKindLabel}+15%");
                if (major == "qinggong" || study == "qinggong")
                    return (1, "★百搭・輕功+8%");
                if (major == "neigong" || study == "neigong")
                    return (1, "★百搭・內功+8%");
                return (0, null);
            }

            var raw = new System.Collections.Generic.List<(string id, string name, string role, string portrait, string gender, int tier, string badge, DiscipleData d)>();
            var heroBest = RankSystem.Major(state.Protagonist.lines, state.Protagonist.major);
            var hMatch = MatchFor(GameState.HeroId, null);
            raw.Add((GameState.HeroId, state.Protagonist.name,
                $"掌門・{(heroBest != null ? $"{EffectText.LineName(heroBest.id)} {heroBest.rank}" : "武學")}",
                state.Protagonist.portrait ?? state.Protagonist.lookId, state.Protagonist.gender,
                hMatch.tier, hMatch.badge, null));

            foreach (var d in state.Disciples.Where(d => d != null && AbsenceReason(d.id) == null))
            {
                var best = RankSystem.BestCombat(d.lines);
                var m = MatchFor(d.id, d);
                string rankName = AssignmentSystem.RankOf(state, d.id).Name;
                string roleText = best != null ? $"{rankName}・{EffectText.LineName(best.id)} {best.rank}" : rankName;
                raw.Add((d.id, d.name, roleText, PortraitService.IdOrDefault(d.portrait, d.id), d.gender, m.tier, m.badge, d));
            }

            var list = raw
                .OrderByDescending(c => c.tier)
                .ThenBy(c => state.Equipped(item.slot, c.d) != null)
                .ThenBy(c => c.id != GameState.HeroId)
                .Select(c =>
                {
                    var current = state.Equipped(item.slot, c.d);
                    string diff = GameState.GearDiffRichText(item, current);
                    return (c.id, c.name, c.role, c.portrait, c.gender, c.badge, c.tier == 2, current, diff);
                })
                .ToList();

            ui.ShowGearAssignModal(item, list, pickedId =>
            {
                Equip(item, pickedId);
                if (!capturing) state.Save();
                ui.Refresh(state);
                ShowSectInventory(0);
            }, () => ShowSectInventory(0));
        }

        private void ChooseManualReader(string artId, string name)
        {
            ui.ShowCreation($"傳授《{name}》", Array.Empty<string>(),
                new (string, Action)[] { ("返回庫房", () => ShowSectInventory(2)) }, null, backdropArt: StoreroomArt);
            Add(state.Protagonist.name, GameState.HeroId);
            foreach (var member in state.Disciples) Add(member.name, member.id);

            void Add(string label, string id)
            {
                string block = state.StoredManualBlock(id, artId);
                ui.CreationChoice(label, block ?? "領用秘笈", null, block != null ? null : () =>
                {
                    // V1169B: handing a stored copy over cannot be undone, so it is confirmed first.
                    ui.ShowModal("領用秘笈", new[] { $"將《{name}》交給{label}領用？", "領用後庫房存量減一部，無法收回。" },
                        new (string, Action)[]
                        {
                            ("取消", () => ChooseManualReader(artId, name)),
                            ("確認領用", () =>
                            {
                                string result = state.AssignStoredManual(id, artId);
                                if (!capturing) state.Save();
                                ShowSectInventory(2);
                                ui.Message(result);
                            })
                        }, dismissible: false);
                });
            }
        }
    }
}
