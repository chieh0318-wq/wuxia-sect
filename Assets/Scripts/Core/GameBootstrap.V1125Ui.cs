using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>v1125 PA (介面與操作): back navigation, sect / hero pages that can act, and the monthly flow.</summary>
    public sealed partial class GameBootstrap
    {
        /// <summary>
        /// v1125 #16: right-click / Esc in the courtyard. Order: registered back steps (UiBack), modal pages
        /// (their own 返回 / 關閉), the portrait talk, the old speech box, build placement, the building card,
        /// the 門派事務 sub-menu. Esc with nothing open still brings up the system menu.
        /// </summary>
        private bool HandleBack()
        {
            bool escape = Input.GetKeyDown(KeyCode.Escape);
            if (!UiBack.BackPressed) return false;
            if (UiBack.TryBack()) return true;
            UiBack.Consume();
            if (ui.ModalOpen)
            {
                ui.ModalBack();
                return true;
            }
            if (ui.TalkOpen)
            {
                ui.CloseTalk();
                return true;
            }
            if (ui.DialogueOpen)
            {
                ui.CloseDialogue();
                return true;
            }
            if (choosingBuilding)
            {
                CancelBuild();
                return true;
            }
            if (ui.BuildingOpen)
            {
                ui.CloseBuilding();
                return true;
            }
            if (ui.CommandsBack()) return true;
            if (escape)
            {
                OpenSystemMenu();
                return true;
            }
            return false;
        }

        // ── #13 / #18: the hero and our own people in the character lists ──────────────────────────────────────

        private const string HeroCharacterId = "hero";

        /// <summary>The protagonist as a roster entry: 代掌門, between the elders and the senior disciples.</summary>
        private StoryCharacter HeroCharacter()
        {
            var hero = state.Protagonist;
            return new StoryCharacter
            {
                id = HeroCharacterId, name = hero.name, gender = hero.gender, age = hero.age, title = "代掌門",
                faction = state.Data.Start.sectName, portrait = PortraitService.IdOrDefault(hero.portrait, hero.lookId),
                rank = hero.lines?.Length > 0 ? RankSystem.Martial(hero.lines) : null,
                cap = hero.lines?.Length > 0 ? RankSystem.Martial(hero.lines, true) : null,
                lines = hero.lines, attrs = hero.attrs,
                // v1126 #18: the hero's own arts are listed like anyone else's signature skills.
                signatureSkills = (hero.arts ?? Array.Empty<string>()).Select(MartialArts.Find).Where(art => art != null)
                    .Select(art => art.name).ToArray(),
                personality = "天資聰穎，從前不愛舞刀弄劍，讀書雜學卻樣樣上心；如今代掌門戶，凡事親力親為。",
                background = $"{state.Data.Start.sectName}門下排行第三，師父遠行後受同門推舉暫代掌門。"
            };
        }

        /// <summary>Disciples recruited in play (not in the seed list) also appear in 本門 / 師門.</summary>
        private IEnumerable<StoryCharacter> RecruitCharacters()
        {
            var seeds = new HashSet<string>(state.Data.Disciples.Select(seed => seed.id));
            return state.Disciples.Where(member => member != null && !seeds.Contains(member.id)).Select(member => new StoryCharacter
            {
                id = member.id, name = member.name, gender = member.gender, age = member.age, title = GameState.DisplayTitle(state, member),
                faction = state.Data.Start.sectName, portrait = PortraitService.IdOrDefault(member.portrait, member.id),
                rank = member.rank ?? (member.lines?.Length > 0 ? RankSystem.Martial(member.lines) : null),
                cap = member.cap ?? (member.lines?.Length > 0 ? RankSystem.Martial(member.lines, true) : null),
                lines = member.lines, attrs = member.attrs, personality = member.personality ?? member.trait,
                background = member.background, desc = member.blurb
            });
        }

        /// <summary>Our own people: hero, master, uncle, the childhood friend and every disciple now on the mountain.</summary>
        private bool OwnPerson(StoryCharacter person) =>
            person.id == HeroCharacterId || person.id is "master" or "uncle_schemer" || person.id == state.FriendId ||
            state.Disciples.Any(member => member.id == person.id);

        /// <summary>師父、師叔、代掌門 (hero), then the senior disciples in seniority order, the friend, new recruits.</summary>
        private int SectOrder(StoryCharacter person, int order)
        {
            if (person.id == "master") return 0;
            if (person.id == "uncle_schemer") return 1;
            if (person.id == HeroCharacterId) return 2;
            int seed = Array.FindIndex(state.Data.Disciples, entry => entry.id == person.id);
            if (seed >= 0) return 10 + seed;
            if (person.id == state.FriendId) return 100;
            int member = state.Disciples.FindIndex(entry => entry.id == person.id);
            if (member >= 0) return 200 + member;
            return 1000 + order;
        }

        /// <summary>Known life skills, best first, e.g. 「醫術 B　鍛造 C」 (top <paramref name="count"/>).</summary>
        private static string LifeSkillSummary(SkillLine[] lines, int count)
        {
            var known = (lines ?? Array.Empty<SkillLine>()).Where(line => line != null && !string.IsNullOrEmpty(line.id) &&
                    !RankSystem.IsCombat(line.id) && RankSystem.Index(line.rank) >= 0)
                .OrderByDescending(line => RankSystem.Index(line.rank)).Take(count)
                .Select(line => (RankSystem.Categories.FirstOrDefault(category => category.id == line.id)?.name ?? line.id) +
                    " " + line.rank).ToArray();
            return known.Length == 0 ? "生活技藝未習" : string.Join("　", known);
        }

        // ── #17: who is away from the mountain ──────────────────────────────────────────────────────────────

        private bool StoryFlag(string id) => state.Story.flags?.Any(flag => flag?.id == id && flag.value > 0) == true;

        /// <summary>
        /// Why someone cannot be talked to / taught right now, or null when they are here. The master is travelling
        /// and the uncle in seclusion until the story brings them back (flags master_returned / uncle_returned).
        /// </summary>
        private string AbsenceReason(string id)
        {
            if (state.IsDispatched(id == HeroCharacterId ? GameState.HeroId : id)) return "（外派未返）";
            if (id == "master") return StoryFlag("master_returned") ? null : "（雲遊未歸）";
            if (id == "uncle_schemer")
            {
                if (StoryFlag("uncle_dead")) return "（已故）";
                if (StoryFlag("uncle_exiled")) return "（已離山）";
                if (StoryFlag("uncle_joined"))
                    return state.Disciples.FirstOrDefault(entry => entry.id == id)?.injury > 0 ? "（受傷臥床）" : null;
                return StoryFlag("uncle_returned") ? null : "（閉關後山）";
            }
            if (id == state.FriendId) return StoryFlag("friend_arrived") || state.Story.flags == null || FriendHasArrived() ? null : "（尚未上山）";
            var member = state.Disciples.FirstOrDefault(entry => entry.id == id);
            if (member == null) return state.Data.Disciples.Any(seed => seed.id == id) ? "（不在門中）" : null;
            if (member.injury > 0) return "（受傷臥床）";
            if (StoryFlag("away_" + id)) return "（外出歷練）";
            if (StoryFlag("realm_" + id)) return "（秘境未返）";
            return null;
        }

        /// <summary>The 軍師 friend joins during the opening story (v1124 B9); once the hero is 代掌門 they are here.</summary>
        private bool FriendHasArrived() => state.Protagonist.title == "代掌門" || StoryFlag("friend_arrived") ||
            state.Story.relations?.Any(entry => entry?.id == state.FriendId) == true;

        private static readonly string[] FriendLines =
        {
            // v1126 #6/#7: spoken lines never use the hero's (random) name; a plainer, older register.
            "帳我又對過一遍。銀兩尚可支撐三月，糧食卻須早作打算。",
            "洛陽那年你說要闖出一番名堂，如今真挑起了一派門戶。莫要愁眉不展，有我在。",
            "江湖上的風聲，我都記著。哪家是敵、哪家是友，問我便是。",
            "且慢出兵。人手、糧草、天時，三樣缺一不可。",
            "家中又捎了信來，洛陽城裡近來不太平。有甚麼要打聽的，儘管開口。",
            "鳴琴館的故人捎了話來：兩京古道上一切如常。你且安心。"
        };

        private void TalkWithFriend(StoryCharacter friend)
        {
            string line = FriendLines[UnityEngine.Random.Range(0, FriendLines.Length)].Replace("{name}", state.Protagonist.name);
            ui.ShowTalk(new PortraitLine(friend.name, $"{QuestBoardData.Data.guestRole}・軍師", friend.portrait ?? friend.id, friend.gender, line));
        }

        // ── #5 / #9: disciple page actions ──────────────────────────────────────────────────────────────────

        private string DiscipleTitle(DiscipleData disciple)
        {
            string baseTitle = GameState.DisplayTitle(state, disciple);
            return state.Story.delegateId == disciple.id ? $"{baseTitle}・總管" : baseTitle;
        }

        /// <summary>Extra buttons on a disciple's page: talk, assign to a hall, arrange training, back to the ledger.</summary>
        private void DiscipleActions(DiscipleData disciple)
        {
            string away = AbsenceReason(disciple.id);
            ui.AddModalAction(away == null ? "談話" : "談話" + away, away == null ? () =>
            {
                ui.CloseModal(force: true);
                Speak(disciple);
            } : null, first: true);
            var halls = PersonHalls().ToArray();
            ui.AddModalAction(halls.Length == 0 ? "指派堂口（尚無堂口）" : "指派堂口　›",
                halls.Length == 0 || away != null ? null : () => ShowHallAssignment(disciple, halls), first: true);
            var train = state.Data.Actions.FirstOrDefault(action => action.id == "train");
            string trainBlock = train == null ? "暫無修練"
                : away != null ? away.Trim('（', '）')
                : state.Story.delegateId == disciple.id ? "委任總管中"
                : !CanUseAp(train) ? "行動力不足"
                : AssignmentSystem.Block(state, disciple.id, "train", train.apCost);
            ui.AddModalAction(trainBlock == null ? $"安排修練\n行動力 {train.apCost}" : $"安排修練\n{trainBlock}",
                trainBlock == null ? () =>
                {
                    ui.CloseModal(force: true);
                    ChooseTraining(train, new[] { disciple.id });
                } : null, first: true);
            ui.AddModalAction("指派修習", away == null ? () => OpenStudyOrders(disciple.id, () => ShowDisciple(disciple)) : null, first: true);
            if (ledgerOpen)
                ui.AddModalAction("‹ 返回政務", ShowSect, first: true);
            ui.FitModalButtons(1300);
        }

        private IEnumerable<(HallData hall, HallFunction function)> PersonHalls() =>
            HallCatalog.Data.halls.Where(hall => state.HallLevel(hall.id) > 0)
                .SelectMany(hall => (hall.functions ?? Array.Empty<HallFunction>()).Where(function => function.target == "person")
                    .Select(function => (hall, function)));

        private void ShowHallAssignment(DiscipleData disciple, (HallData hall, HallFunction function)[] halls)
        {
            ui.ShowModal($"指派{disciple.name}", new[] { "選一處堂口差事，交給此人去辦。" },
                halls.Select(entry => ($"{entry.hall.name}・{entry.function.name}" +
                    (entry.function.ap > 0 ? $"　行動力 {entry.function.ap}" : ""), (Action)(() =>
                {
                    ui.CloseModal(force: true);
                    string result = state.RunHallFunction(entry.hall, entry.function, disciple.id, disciple.id);
                    ui.Refresh(state);
                    ShowCommands();
                    ui.Message(string.IsNullOrEmpty(result) ? $"{disciple.name}領命前往{entry.hall.name}。" : result);
                }))).Append(("‹ 返回", (Action)(() => ShowDisciple(disciple)))).ToArray());
        }

        // ── #9: 門派政務 hooks ──────────────────────────────────────────────────────────────────────────────

        private bool ledgerOpen;

        private void ShowSectLedgerPage()
        {
            ledgerOpen = true;
            var (silver, food, reputation, _, upkeep, service) = state.BuildingMonth();
            upkeep += service;
            int meals = state.Disciples.Count * state.Data.Start.foodPerDisciple;
            int netSilver = silver - upkeep, netFood = food - meals;
            string delegateName = state.Disciples.FirstOrDefault(member => member.id == state.Story.delegateId)?.name;
            ui.ShowSectLedger(state, new SectUI.LedgerHooks
            {
                incomeLine = $"每月收入（預估）　銀兩 +{silver}　糧食 +{food}　聲望 +{reputation}",
                netLine = $"每月支出　維護 銀 −{upkeep}　口糧 糧 −{meals}　｜　淨額 銀 {netSilver:+0;−0;0}・糧 {netFood:+0;−0;0}",
                apLine = $"行動力 {state.ActionPoints}／{state.ApMax}\n{state.ApDescription.Replace("代掌門", "總管")}" +
                    (delegateName != null ? $"\n總管：{delegateName}" : ""),
                openBuilding = building =>
                {
                    ui.CloseModal(force: true);
                    ShowBuilding(building);
                },
                openDisciple = member => ShowDisciple(member),
                status = member => DiscipleStatus(member),
                life = member => LifeSkillSummary(member.lines, 3),
                openHalls = () =>
                {
                    ui.CloseModal(force: true);
                    OpenHalls();
                },
                openRoster = () =>
                {
                    ui.CloseModal(force: true);
                    ShowSectRoster();
                }
            });
        }

        private string DiscipleStatus(DiscipleData member)
        {
            var parts = new List<string>();
            if (state.Story.delegateId == member.id) parts.Add("總管（不練武、不計生產）");
            string away = AbsenceReason(member.id);
            if (away != null) parts.Add(away.Trim('（', '）'));
            return string.Join("・", parts);
        }

        // ── #10: the hero page acts ─────────────────────────────────────────────────────────────────────────

        /// <summary>Buttons on the hero page: change gear, switch 主修, train, and manuals / medicine.</summary>
        private void HeroActions()
        {
            var hero = state.Protagonist;
            var combat = (hero.lines ?? Array.Empty<SkillLine>()).Where(line => line != null && RankSystem.IsCombat(line.id) &&
                RankSystem.Index(line.rank) >= 0).ToArray();
            string majorName = EffectText.LineName(RankSystem.Major(hero.lines, hero.major)?.id ?? hero.major);
            ui.AddModalAction($"調整主修\n目前：{majorName}", combat.Length > 1 ? ShowMajorChoice : null, first: true);
            var train = state.Data.Actions.FirstOrDefault(action => action.id == "train");
            string trainBlock = train == null ? "暫無修練"
                : !CanUseAp(train) ? "行動力不足"
                : AssignmentSystem.Block(state, GameState.HeroId, "train", train.apCost);
            ui.AddModalAction(trainBlock == null ? (train.apCost > 0 ? $"修練\n行動力 {train.apCost}" : "修練") : $"修練\n{trainBlock}",
                trainBlock == null ? () =>
                {
                    ui.CloseModal(force: true);
                    ChooseTraining(train, new[] { GameState.HeroId });
                } : null, first: true);
            ui.AddModalAction("指派修習", () => OpenStudyOrders(GameState.HeroId, ShowProtagonist), first: true);
            int pills = LegacySystem.GetInventory(state.Story, "item_jinchuang") + LegacySystem.GetInventory(state.Story, "item_jiuzhuan");
            int arts = hero.arts?.Length ?? 0;
            ui.AddModalAction($"秘笈與丹藥　›\n秘笈 {arts}・丹藥 {pills}", ShowManuals, first: true);
            int ownedCount = state.HeroTalentCount;
            bool hasPending = !string.IsNullOrEmpty(state.PendingHeroTalentId);
            ui.AddModalAction($"天賦修行　›\n已握 {ownedCount}／{state.HeroTalentCap}" + (hasPending ? "・新悟待定" : ""),
                () => ui.ShowTalentGrowth(state, ShowProtagonist), first: true);
            ui.FitModalButtons(1380);
        }

        private string lastEquippedSlot;

        private string ConsumeFlashSlot()
        {
            string s = lastEquippedSlot;
            lastEquippedSlot = null;
            return s;
        }

        private void AddGearAction(string memberId)
        {
            int stored = state.Story.armoury?.Count(item => item != null) ?? 0;
            ui.AddModalAction(stored > 0 ? $"換裝備　›\n裝備庫 {stored} 件" : "換裝備\n點左側部位槽可卸下",
                () => ShowArmoury(memberId), first: true);
        }

        private void ShowArmoury() => ShowArmoury(GameState.HeroId);

        private void ShowArmoury(string memberId, string slotFilter = null)
        {
            var member = state.Disciples.Find(entry => entry?.id == memberId);
            if (memberId != GameState.HeroId && member == null) return;
            string ownerName = member == null ? state.Protagonist.name : member.name;
            bool returnOnEquip = !string.IsNullOrEmpty(slotFilter);

            var allStored = (state.Story.armoury ?? Array.Empty<GearItem>())
                .Where(item => item != null)
                .OrderByDescending(item => item.Power)
                .ToArray();
            var filtered = string.IsNullOrEmpty(slotFilter)
                ? allStored
                : allStored.Where(item => item.slot == slotFilter).ToArray();

            var intro = new List<string>();
            if (!string.IsNullOrEmpty(slotFilter))
            {
                var worn = state.Equipped(slotFilter, member);
                intro.Add(worn == null
                    ? $"【{slotFilter}】目前未裝備。點下方庫存即可換上："
                    : $"【{slotFilter}】現裝：【{worn.grade}】{worn.name}（{worn.Stats}）");
            }
            else
            {
                intro.Add($"為 {ownerName} 換裝（已自動計算能力增減，綠字提升／紅字下降）：");
            }

            var buttons = new List<(string, Action)>();
            buttons.Add((string.IsNullOrEmpty(slotFilter) ? "【全部】" : "全部", () => ShowArmoury(memberId, null)));
            foreach (string s in GameState.GearSlots)
                buttons.Add((slotFilter == s ? $"【{s}】" : s, () => ShowArmoury(memberId, s)));
            buttons.Add((member == null ? "‹ 返回主角頁" : "‹ 返回弟子頁", member == null ? ShowProtagonist : () => ShowDisciple(member)));

            ui.ShowCreation($"{ownerName}・換裝備" + (string.IsNullOrEmpty(slotFilter) ? "" : $"（{slotFilter}）"),
                intro, buttons, null);

            if (!string.IsNullOrEmpty(slotFilter))
            {
                var worn = state.Equipped(slotFilter, member);
                if (worn != null)
                {
                    string unequipDiff = GameState.GearDiffRichText(null, worn);
                    ui.CreationChoice($"卸下【{worn.grade}】{worn.name}（收入裝備庫）",
                        $"{worn.Stats}\n卸下後能力：{unequipDiff}",
                        null, () =>
                        {
                            if (state.UnequipSlot(slotFilter, memberId, out var removed))
                            {
                                AudioManager.Play("page");
                                ui.Message($"已卸下【{removed.grade}】{removed.name}，收入裝備庫。", GameState.GearIconFor(removed, removed.slot));
                            }
                            if (member == null) ShowProtagonist(); else ShowDisciple(member);
                        }, icon: GameState.GearIconFor(worn, worn.slot));
                }
            }

            if (filtered.Length == 0)
            {
                ui.CreationChoice("裝備庫暫無可更換的" + (string.IsNullOrEmpty(slotFilter) ? "裝備" : slotFilter),
                    "可透過「兵器坊」鍛造或探索「江湖秘境」獲得更多裝備。", null, null);
            }
            else
            {
                foreach (var item in filtered)
                {
                    var captured = item;
                    var current = state.Equipped(captured.slot, member);
                    string diff = GameState.GearDiffRichText(captured, current);
                    string slotPrefix = string.IsNullOrEmpty(slotFilter) ? $"[{captured.slot}] " : "";
                    string curText = current == null ? "目前此部位未裝備" : $"替換【{current.grade}】{current.name}";
                    ui.CreationChoice($"{slotPrefix}【{captured.grade}】{captured.name}",
                        $"{captured.Stats}（{curText}）\n對比變化：{diff}",
                        null, () =>
                        {
                            Equip(captured, memberId);
                            lastEquippedSlot = captured.slot;
                            AudioManager.Play("coin");
                            if (returnOnEquip)
                            {
                                if (member == null) ShowProtagonist(); else ShowDisciple(member);
                            }
                            else
                            {
                                ShowArmoury(memberId, slotFilter);
                            }
                        }, icon: GameState.GearIconFor(captured, captured.slot));
                }
            }
            ui.SizeModal(1300, 740);
            ui.FitModalButtons(1300);
        }

        /// <summary>Swaps a stored item in; whatever was worn in that slot goes back to the armoury.</summary>
        private void Equip(GearItem item, string memberId = GameState.HeroId)
        {
            if (!state.EquipFromArmoury(item, memberId, out var worn)) return;
            ui.Message($"換上【{item.grade}】{item.name}（{item.slot}・{item.Stats}）" + (worn != null ? $"，{worn.name}收入裝備庫。" : "。"),
                UiKit.SlotIcon(item.slot), Array.IndexOf(GameState.GearGrades, item.grade));
        }

        private void ShowMajorChoice()
        {
            var hero = state.Protagonist;
            var combat = (hero.lines ?? Array.Empty<SkillLine>()).Where(line => line != null && RankSystem.IsCombat(line.id) &&
                RankSystem.Index(line.rank) >= 0).OrderByDescending(line => RankSystem.Index(line.rank)).ToArray();
            var buttons = combat.Select(line => ($"{EffectText.LineName(line.id)}\n{RankSystem.FormatKnown(line.rank, line.cap).Replace(" / ", "／")}" +
                (line.id == hero.major ? "\n（主修）" : ""), (Action)(() =>
            {
                hero.major = line.id;
                ui.Message($"主修改為{EffectText.LineName(line.id)}。修練這一路另有加成，「主修武學」天賦、切磋心得與上陣招式都以這一路為主。", "skill_sword");
                ShowProtagonist();
            }))).ToList();
            buttons.Add(("‹ 返回主角頁", ShowProtagonist));
            // v1126 #2: the same explanation as on the creation screen, for the line that is 主修 now.
            ui.ShowModal("調整主修", new[] { NewGameFlow.MajorExplanation(RankSystem.IsCombat(hero.major) ? hero.major : "sword"),
                "點選下方一路武學改為主修（可隨時再改）。" }, buttons);
            ui.SizeModal(1300, 680);
            ui.FitModalButtons(1300);
        }

        private void ShowManuals()
        {
            var hero = state.Protagonist;
            var lines = new List<string> { "已參悟的秘笈與武學：" };
            var arts = state.ProtagonistArts.ToArray();
            if (arts.Length == 0) lines.Add("尚未參悟秘笈。秘笈可從奇遇、秘境與師承取得。");
            int jin = LegacySystem.GetInventory(state.Story, "item_jinchuang"), jiu = LegacySystem.GetInventory(state.Story, "item_jiuzhuan");
            lines.Add($"丹藥：金創靈藥 {jin}　九轉回元丹 {jiu}（戰鬥中亦可服用）。");
            lines.Add(hero.injury > 0 ? $"目前傷勢 {hero.injury}，服藥可療傷。" : "目前無傷。");
            var buttons = new List<(string, Action)>
            {
                // V1169B: a greyed pill button says why (no stock / no injury) instead of only its effect.
                ("服用金創靈藥\n" + PillNote(jin, "傷勢 −1"), jin > 0 && hero.injury > 0 ? () => UsePill("item_jinchuang", 1) : null),
                ("服用九轉回元丹\n" + PillNote(jiu, "傷勢全癒"), jiu > 0 && hero.injury > 0 ? () => UsePill("item_jiuzhuan", 99) : null),
                ("‹ 返回主角頁", ShowProtagonist)
            };
            ui.ShowCreation("秘笈與丹藥", lines, buttons, null, backdropArt: "Halls/scripture_tower");
            string PillNote(int stock, string effect) => effect + (stock <= 0 ? "・存量不足" : hero.injury <= 0 ? "・目前無傷" : "");
            var studying = state.CurrentStudy(GameState.HeroId, out _);
            foreach (var art in arts.OrderByDescending(a => a.Combat).ThenByDescending(a => RankSystem.Index(a.tier)))
            {
                var captured = art;
                string badge = GameState.MartialArtTierBadge(captured);
                string shortLv = GameState.MartialArtShortLevel(captured, hero.lines, hero.skillLevels);
                string detailLv = GameState.MartialArtDetailLevel(captured, hero.lines, hero.skillLevels);
                string lvSeg = string.IsNullOrEmpty(detailLv) ? "" : $"　｜　{detailLv}";
                if (captured.Combat)
                {
                    bool active = studying?.id == captured.id;
                    bool canTrain = state.CanTrainArt(GameState.HeroId, captured);
                    string title = $"{badge}{captured.name}　{shortLv}{(active ? "　【目前修習中】" : "")}";
                    string sub = $"{EffectText.LineName(captured.category)}・{captured.tier}{lvSeg}　" +
                        (active ? "（演武操練／閉關時優先精進此藝）" : canTrain ? "（點擊設為優先修習精進）" : "（已臻圓滿）");
                    Action click = canTrain ? () =>
                    {
                        state.AssignStudy(GameState.HeroId, captured.id);
                        if (!capturing) state.Save();
                        ui.Message($"已指定優先修習《{captured.name}》，於演武操練或閉關時將持續精進。", UiKit.SkillIcon(captured.category));
                        ShowManuals();
                    }
                    : () => ui.Message($"《{captured.name}》已達目前圓滿境地。", UiKit.SkillIcon(captured.category));
                    ui.CreationChoice(title, sub, null, click, icon: UiKit.SkillIcon(captured.category),
                        hoverTip: () => ui.MartialArtTip(captured, hero.lines, state, GameState.HeroId));
                }
                else
                {
                    string title = $"{captured.name}　{shortLv}";
                    string sub = $"{EffectText.LineName(captured.category)}・{captured.tier}{lvSeg}　（生活秘笈：執行對應事務／專職自動精進）";
                    ui.CreationChoice(title, sub, null, () =>
                        ui.Message($"《{captured.name}》為{EffectText.LineName(captured.category)}生活秘笈，進行相關門派事務或指派專職即可累積精進。",
                            UiKit.SkillIcon(captured.category)),
                        icon: UiKit.SkillIcon(captured.category),
                        hoverTip: () => ui.MartialArtTip(captured, hero.lines, state, GameState.HeroId));
                }
            }
            ui.SizeModal(1300, 680);
            ui.FitModalButtons(1300);
        }

        private void UsePill(string id, int heal)
        {
            LegacySystem.AddInventory(state.Story, id, -1);
            state.Protagonist.injury = Mathf.Max(0, state.Protagonist.injury - heal);
            ui.Message($"服下{EffectText.ItemName(id)}，傷勢{(state.Protagonist.injury == 0 ? "痊癒" : "減輕")}。", "skill_medicine", 1);
            ShowManuals();
        }

        // ── #20: month report scroll, the 軍師's summary and the new-month opener ─────────────────────────────

        private string lastOpenerId;

        /// <summary>
        /// Shows the memorial-scroll report; when it is rolled up the 軍師 (謝瑾 / 謝蘊) gives a one-line summary and a
        /// suggestion for next month, then one of our own people opens the new month.
        /// </summary>
        private void ShowMonthReport(string title, IList<string> lines, (int silver, int food, int reputation) before, Action read)
        {
            var net = (state.Silver - before.silver, state.Food - before.food, state.Reputation - before.reputation);
            var friend = StoryCharacters.FirstOrDefault(person => person.id == state.FriendId);
            string advPortrait = friend != null ? (friend.portrait ?? friend.id) : (state.FriendId ?? "friend_f");
            string advGender = friend?.gender ?? "女";
            string advName = friend?.name ?? "軍師";
            ui.ShowMonthScroll(title, lines, net, () =>
            {
                void Continue()
                {
                    read?.Invoke();
                    if (capturing || ui.ModalOpen) return;
                    PlayMonthTalks(net, null);
                }
                // v1129 T50: duplicate-manual shares (征服／附庸／併入 or an earlier outing) are assigned before the 旬 opens.
                if (!capturing && state.PendingShareBags.Length > 0) ShowPendingShares(Continue);
                else Continue();
            }, advPortrait, advGender, advName);
        }

        private void PlayMonthTalks((int silver, int food, int reputation) net, Action done)
        {
            var talks = new List<PortraitLine>();
            var advisor = AdvisorLine(net);
            if (advisor.HasValue) talks.Add(advisor.Value);
            if (FirstMonthsTipLine() is PortraitLine tip) talks.Add(tip); // v1126c PC3 #15
            var opener = NewMonthOpener();
            if (opener.HasValue) talks.Add(opener.Value);
            ui.ShowTalk(talks, done);
        }

        /// <summary>The 軍師's summary for the month just closed, with one concrete suggestion from the numbers.</summary>
        private PortraitLine? AdvisorLine((int silver, int food, int reputation) net)
        {
            var friend = StoryCharacters.FirstOrDefault(person => person.id == state.FriendId);
            if (friend == null || AbsenceReason(friend.id) != null) return null;
            string summary = $"本月結算：銀兩 {net.silver:+0;−0;0}、糧食 {net.food:+0;−0;0}、聲望 {net.reputation:+0;−0;0}。";
            return new PortraitLine(friend.name, "軍師・本月總結", friend.portrait ?? friend.id, friend.gender,
                summary + AdvisorAdvice(net), right: true);
        }

        private string AdvisorAdvice((int silver, int food, int reputation) net)
        {
            if (state.FactionWarning is string warning) return warning;
            int meals = Math.Max(1, state.Disciples.Count * state.Data.Start.foodPerDisciple);
            int foodMonths = state.Food / meals;
            if (foodMonths < 2)
                return $"糧倉只撐得{(foodMonths <= 0 ? "不到一" : "一")}個月了。來月頭一件事便是糧食：或興建田舍、伙房，或撥銀兩去買糧。";
            if (net.silver < 0)
                return $"入不敷出，每月要虧 {-net.silver} 兩。來月宜修些生財的屋舍，或遣善於經商的弟子下山打點買賣。";
            var hostile = WorldMapData.Load().Factions.Where(faction => state.IsFactionKnown(faction.id) &&
                faction.StanceWith(state.RelationShift(faction.id)) == "hostile").Select(faction => faction.Label).FirstOrDefault();
            int injured = state.Disciples.Count(member => member.injury > 0);
            if (injured > 0)
                return $"門中有 {injured} 人帶傷，來月先施藥調養，莫急著出兵。" + (hostile != null ? $"{hostile}那邊也還虎視眈眈。" : "");
            if (hostile != null)
                return $"{hostile}對咱們敵意未消。來月弟子下山歷練，須多帶幾個好手；也可遣使前去斡旋。";
            if (state.Disciples.Count < 6)
                return "山上人手還少，來月不妨開門收徒。派得出去的人多了，事情才辦得快。";
            return "門中諸事順遂。來月可遣弟子下山歷練，或去探一探江湖傳聞中的秘境。";
        }

        /// <summary>
        /// One of our own people speaks first in the new month. Weight = 1 + assignment rank,
        /// the childhood friend ×2; everyone present has a chance, and nobody opens two months running.
        /// </summary>
        private PortraitLine? NewMonthOpener()
        {
            var pool = new List<(string id, string name, string title, string portrait, string gender, float weight)>();
            foreach (var member in state.Disciples.Where(member => AbsenceReason(member.id) == null))
                pool.Add((member.id, member.name, DiscipleTitle(member), PortraitService.IdOrDefault(member.portrait, member.id),
                    member.gender, 1 + RankWeight(member)));
            var friend = StoryCharacters.FirstOrDefault(person => person.id == state.FriendId);
            if (friend != null && AbsenceReason(friend.id) == null)
                pool.Add((friend.id, friend.name, "軍師", friend.portrait ?? friend.id, friend.gender, 2 * (1 + 2)));
            if (pool.Count > 1) pool.RemoveAll(entry => entry.id == lastOpenerId);
            if (pool.Count == 0) return null;
            float roll = UnityEngine.Random.value * pool.Sum(entry => entry.weight);
            var pick = pool[pool.Count - 1];
            foreach (var entry in pool)
            {
                if ((roll -= entry.weight) > 0) continue;
                pick = entry;
                break;
            }
            lastOpenerId = pick.id;
            string month = state.Date;
            string text;
            if (pick.id == state.FriendId)
                text = FriendLines[UnityEngine.Random.Range(0, FriendLines.Length)].Replace("{name}", state.Protagonist.name);
            else
            {
                var member = state.Disciples.First(entry => entry.id == pick.id);
                var cast = CastDialogue.Find(member.id)?.daily?.Get(CastDialogue.Tier(CastDialogue.Score(state, member)));
                var fallback = (member.dialogue ?? Array.Empty<string>()).Concat(state.Data.GeneralLines)
                    .Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
                text = CastDialogue.Format(state, CastDialogue.Pick(cast) ?? CastDialogue.Pick(fallback) ?? "新的一月，請掌門吩咐。", member.id);
            }
            return new PortraitLine(pick.name, $"{month}・新月　{pick.title}", pick.portrait, pick.gender, text);
        }

        private int RankWeight(DiscipleData member) => AssignmentSystem.Grade(state, member.id);

        private bool SaveFromSystem()
        {
            if (state == null) return false;
            bool saved = state.Save();
            ui.Message(saved ? $"已儲存進度（{state.Date}）" : "儲存失敗");
            return saved;
        }

        private void LoadSavedGame(Action onFailure)
        {
            GameState saved = GameState.LoadSave(data);
            if (saved == null)
            {
                ui.ShowModal("讀取存檔", new[] { "存檔已損毀或版本不符，無法讀取。" }, closed: onFailure);
                return;
            }
            if (choosingBuilding) CancelBuild();
            openBuilding = null;
            selectedCourtyardPerson = null;
            campaignOpen = false;
            candidates = null;
            expeditionParty = null;
            tutorial = null;
            if (map != null && map.IsOpen) map.Close();
            ui.CloseStoryBeat();
            ui.CloseDialogue();
            ui.CloseBuilding();
            ui.CloseTalk(false);
            ui.CloseQuestBook();
            ui.CloseModal(force: true);
            EnterCourtyard(saved, false);
        }
    }
}
