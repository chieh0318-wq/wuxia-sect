using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private NewGameFlow newGame;

        private void StartNewGame()
        {
            ui.CloseTitle();
            ui.CreationCancel = CancelNewGame;
            newGame = new NewGameFlow(ui, new GameState(data), next =>
            {
                newGame = null;
                ui.CreationCancel = null;
                EnterCourtyard(next, true);
            }, CancelNewGame);
            newGame.Begin();
        }

        private void CancelNewGame()
        {
            newGame = null;
            ui.CreationCancel = null;
            ui.CloseStoryBeat();
            ui.CloseModal(force: true);
            AudioManager.Music("title");
            ShowTitle();
        }
    }

    internal sealed partial class NewGameFlow
    {
        private readonly SectUI ui;
        private readonly GameState state;
        private readonly Action<GameState> done;
        private readonly Action cancel;
        private readonly CharacterCatalog characters = M2Data.Load<CharacterCatalog>("characters");
        private readonly TalentCatalog talents = M2Data.Load<TalentCatalog>("talents");
        private readonly SkillCatalog skills = M2Data.Load<SkillCatalog>("skills");
        private readonly PrologueData story = M2Data.Load<PrologueData>("prologue");
        private readonly List<CreationOption> selected = new();
        private CreationOption[] offered;
        private int rerolls;
        private CreationOption background;
        private CharacterLook look;
        private int appearancePage;
        private string currentCg;
        private int freeAttributes;
        private readonly int[] allocated = new int[AttributeSystem.Count];
        private GameEffect[] skillEffects = Array.Empty<GameEffect>();
        private readonly Dictionary<string, int> legacyPicks = new();
        private LegacyItemDef legacyFocused;

        internal NewGameFlow(SectUI ui, GameState state, Action<GameState> done, Action cancel = null)
        {
            this.ui = ui;
            this.state = state;
            this.done = done;
            this.cancel = cancel;
            rerolls = talents.rerollFree;
            freeAttributes = characters.attrPoints;
            state.Protagonist.attrs = Enumerable.Repeat(characters.attrBase, AttributeSystem.Count).ToArray();
        }

        internal void CaptureAppearance()
        {
            var hero = state.Protagonist;
            string gender = hero.gender == "女" ? "女" : "男";
            hero.gender = gender;
            if (string.IsNullOrWhiteSpace(hero.title)) hero.title = gender == "女" ? "三師姐" : "三師兄";
            if (string.IsNullOrWhiteSpace(hero.name)) hero.name = SuggestedName();
            ChooseAppearance();
        }
        internal void CaptureFemaleAppearance() => ChooseGender("女");
        internal void CaptureSkipPrologue() => SkipStory();
        /// <summary>Capture: six offered talents with two picked, plus both skill families underneath.</summary>
        internal void CaptureTalents()
        {
            selected.Clear();
            RollTalents();
            offered = offered.Take(6).ToArray();
            foreach (var option in offered.Where(option => option.cost > 0).OrderByDescending(option => option.rarity == "rare").Take(2))
                if (CanPick(option, talents.budget, talents.maxPicks))
                    selected.Add(option);
            ShowTalents();
        }
        /// <summary>v1126 #5: as many talents picked as the budget allows, to check the 已選天賦 bar against 繼續.</summary>
        internal void CaptureTalentsFull()
        {
            selected.Clear();
            RollTalents();
            foreach (var option in offered.Where(option => option.cost > 0).OrderBy(option => option.cost).ThenByDescending(option => option.name.Length))
                if (CanPick(option, talents.budget, talents.maxPicks))
                    selected.Add(option);
            ShowTalents();
        }
        /// <summary>
        /// v1126c PF: the 屬性 step as the player reported it — 柳行舟, 書香門第 (or <paramref name="backgroundId"/>), the
        /// talent budget spent on the cheapest talents (most picks, longest names first), every skill point spent and no
        /// attribute point allocated — to check the 已選天賦 drop-down and 繼續. <paramref name="fillTalents"/> false
        /// leaves the talents empty (「已選天賦（0）」).
        /// </summary>
        internal void CaptureCreationTalents(string backgroundId, bool fillTalents)
        {
            state.Protagonist.gender = "男";
            state.Protagonist.title = "三師兄";
            state.Protagonist.name = "柳行舟";
            CaptureAppearance();
            var bgOptions = characters.backgrounds ?? Array.Empty<CreationOption>();
            background = bgOptions.FirstOrDefault(option => option.id == backgroundId) ?? bgOptions.FirstOrDefault();
            selected.Clear();
            RollTalents();
            if (fillTalents)
            {
                // Fill the capture's slots by taking the dearest compatible option that saves a point for each remaining slot.
                var paid = offered.Where(option => option.cost > 0).OrderByDescending(option => option.cost)
                    .ThenByDescending(option => option.name.Length).ToList();
                while (selected.Count < talents.maxPicks)
                {
                    int later = talents.maxPicks - selected.Count - 1;
                    var next = paid.FirstOrDefault(option => !selected.Contains(option) &&
                        Spent + option.cost + later <= talents.budget && CanPick(option, talents.budget, talents.maxPicks));
                    if (next == null) break;
                    selected.Add(next);
                }
            }
            CompleteTalents();
            selected.Clear();
            var arts = (skills.skills ?? Array.Empty<CreationOption>()).Where(option => option != null && option.cost > 0);
            foreach (var art in arts.OrderByDescending(option => option.cost))
                if (CanPick(art, skills.budget, int.MaxValue))
                    selected.Add(art);
            CompleteSkills();
            Debug.Log($"[Capture] PF creation: background={background?.name} talents={state.Protagonist.talents.Length} " +
                $"talentLeft={talents.budget - ChosenTalents.Sum(option => option.cost)} skillLeft={skills.budget - Spent} attrLeft={freeAttributes}");
        }
        /// <summary>v1126c PF: the 天賦 step itself with the cheapest talents filling the budget.</summary>
        internal void CaptureTalentsStepFull()
        {
            state.Protagonist.name = "柳行舟";
            CaptureAppearance();
            background = (characters.backgrounds ?? Array.Empty<CreationOption>()).FirstOrDefault(option => option.id == "scholar_family") ?? background;
            CaptureTalentsFull();
        }
        internal void CapturePrologue()
        {
            var opening = story.openingBeats ?? Array.Empty<StoryBeat>();
            int speaker = Array.FindIndex(opening, beat => !string.IsNullOrEmpty(beat.portrait));
            if (speaker < 0) { StartStory(); return; }
            currentCg = opening.Take(speaker + 1).LastOrDefault(beat => !string.IsNullOrEmpty(beat.image))?.image;
            Play(new[] { opening[speaker] }, ChooseDisaster, SkipStory);
            string clip = AudioManager.ClipFor(opening[speaker].text, state.Protagonist.gender == "女");
            int voiced = opening.Concat(story.closingBeats ?? Array.Empty<StoryBeat>()).Count(beat => AudioManager.ClipFor(beat.text) != null);
            Debug.Log($"[Capture] Voice: beat clip={clip ?? "none"} loaded={(clip != null && Resources.Load<AudioClip>("Audio/Voice/" + clip) != null)}" +
                $" voicedBeats={voiced} playlist={AudioManager.PlaylistSummary}");
        }
        internal void CaptureOpposingSpeaker()
        {
            var beats = story.disasters.First(entry => entry.id == "betrayal").beats;
            CaptureBeats(beats, Array.FindIndex(beats, beat => beat.portrait == "rival_head"));
        }

        internal void CaptureDisaster() => ChooseDisaster();
        internal void CaptureLocation() => ChooseLocation(previewFirst: true);
        internal void CaptureBackground() => ChooseBackground();
        internal void CaptureSkills() => CompleteTalents();
        internal void CaptureAttributes() => CompleteSkills();
        internal void CaptureLegacyShop()
        {
            RecommendLegacyPicks();
            Debug.Log($"[Capture] Legacy shop opened with {legacyPicks.Count} recommended selections.");
        }

        internal void CaptureResponse()
        {
            if (story.disasters?.FirstOrDefault(entry => entry.id == "plague") is StoryDisaster disaster)
                ChooseResponse(disaster);
        }

        internal void Begin()
        {
            AudioManager.Music("title");
            ui.ShowCreation("同門排行", new[] { "師父門下，你排行第三，卻是同輩中最出挑的一個。同門該怎麼稱呼你？" },
                cancel != null ? new (string, Action)[] { ("取消創角", cancel) } : null, ChooseAppearance);
            ui.CreationGrid(2, 1, 540);
            ui.CreationIdentity("男俠", "hero_m1", "男", () => ChooseGender("男"));
            ui.CreationIdentity("女俠", "hero_f1", "女", () => ChooseGender("女"));
        }

        private void ChooseGender(string gender)
        {
            // Coming back with the same gender keeps the chosen look and typed name.
            bool changed = look == null || state.Protagonist.gender != gender;
            state.Protagonist.gender = gender;
            state.Protagonist.title = gender == "女" ? "三師姐" : "三師兄";
            if (changed)
            {
                look = null;
                appearancePage = 0;
                state.Protagonist.name = SuggestedName();
            }
            ChooseAppearance();
        }

        private string SuggestedName()
        {
            var names = characters.nameSuggestions?.FirstOrDefault(entry => entry.gender == state.Protagonist.gender)?.names;
            return names?.Length > 0 ? names[UnityEngine.Random.Range(0, names.Length)] :
                state.Protagonist.gender == "女" ? "顧清霜" : "顧行舟";
        }

        private void ChooseAppearance()
        {
            var hero = state.Protagonist;
            var looks = (characters.protagonistLooks ?? Array.Empty<CharacterLook>())
                .Where(candidate => candidate != null && candidate.gender == hero.gender &&
                    !string.IsNullOrEmpty(candidate.id)).ToArray();
            if (looks.Length == 0)
                looks = new[] { new CharacterLook { id = hero.gender == "女" ? "hero_f1" : "hero_m1",
                    gender = hero.gender, label = "沉著" } };
            look = looks.FirstOrDefault(candidate => candidate.id == look?.id) ?? looks[0];
            hero.lookId = look.id;
            hero.look = look;
            hero.portrait = string.IsNullOrEmpty(look.portrait) ? look.id : look.portrait;

            var bgOptions = characters.backgrounds ?? Array.Empty<CreationOption>();
            background ??= bgOptions.FirstOrDefault();

            ui.ShowCreation("形貌與出身", Array.Empty<string>(), Back(Begin), StartTalents, StartTalents);
            ui.CreationSummary(Sheet(ChosenTalents, ChosenSkills, "出身"));
            ui.CreationNameAndGender(hero.name, value => hero.name = string.IsNullOrWhiteSpace(value) ? SuggestedName() : value.Trim(),
                SuggestedName, hero.gender, gender => { if (gender != hero.gender) ChooseGender(gender); });
            ui.CreationPortraitStrip(looks, look, background?.id, hero.title, candidate =>
            {
                look = candidate;
                ChooseAppearance();
            });
            if (bgOptions.Length > 0)
            {
                int columns = Mathf.Min(5, bgOptions.Length);
                ui.CreationGrid(columns, (bgOptions.Length + columns - 1) / columns, 286);
            }
            foreach (var option in bgOptions)
            {
                ui.CreationChoice(option.name, option.desc, option.image, () =>
                {
                    background = option;
                    ChooseAppearance();
                }, picked: option == background, tags: Details(option), wideDescription: true);
            }
        }

        private void ChooseBackground() => ChooseAppearance();

        /// <summary>Back button for the pre-story creation steps (effects are only applied in StartStory, so going back is safe).</summary>
        private static (string, Action)[] Back(Action previous) => new[] { ("上一步", previous) };

        private string[] SelectedIds => selected.Select(option => option.id).ToArray();

        private void Restore(IEnumerable<CreationOption> pool, string[] ids)
        {
            selected.Clear();
            selected.AddRange((pool ?? Array.Empty<CreationOption>()).Where(option => option != null && ids.Contains(option.id)));
        }

        private void StartTalents()
        {
            // Innate talents are granted separately. The selected list contains only point-buy choices.
            RollTalents();
            Restore(offered, state.Protagonist.talents);
            talentFilter = "";
            ShowTalents(1f);
        }

        private void RollTalents()
        {
            offered = (talents.talents ?? Array.Empty<CreationOption>()).Where(TalentRules.CreationTalent).ToArray();
        }

        private string talentFilter = "";

        private void ShowTalents(float scrollPos = 1f)
        {
            var actions = new List<(string, Action)>
            {
                ("上一步", () =>
                {
                    state.Protagonist.talents = SelectedIds;
                    ChooseAppearance();
                }),
                ("隨機推薦", () =>
                {
                    selected.Clear();
                    foreach (var option in offered.OrderBy(_ => UnityEngine.Random.value))
                        if (CanPick(option, talents.budget, talents.maxPicks))
                            selected.Add(option);
                    ShowTalents(1f);
                }),
                ("清空重選", () =>
                {
                    selected.Clear();
                    ShowTalents(1f);
                })
            };
            ui.ShowCreation("天賦", new[] { $"天賦點 {talents.budget}・最多 {talents.maxPicks} 格・創角傳說只可選一項（0 點）" },
                actions, CompleteTalents, CompleteTalents);
            var sheet = Sheet(selected, ChosenSkills, "天賦");
            // v1126c PF: the picks live in the card's 已選天賦 drop-down (one row each, with 「×」 to drop it) instead of
            // a wrapping chip bar across the page.
            sheet.pickRows.Clear();
            foreach (var option in selected)
            {
                var pick = option;
                sheet.pickRows.Add((pick.name, PickDetail(pick), UiKit.TalentIcon(pick), Spent - pick.cost <= talents.budget
                    ? () =>
                    {
                        selected.Remove(pick);
                        ShowTalents(ui.TalentScrollPosition);
                    }
                    : (Action)null));
            }
            ui.CreationSummary(sheet);
            // v1126 #2: 主修 is picked from the combat lines, with what it changes written beside it.
            ui.CreationMajor(MajorId, id =>
            {
                state.Protagonist.major = id;
                ShowTalents(ui.TalentScrollPosition);
            }, MajorExplanation(MajorId));
            // Pinned at the TOP (synchronized with 武學與技藝 so 15 skill tiles (8 combat, 7 production) are always visible while scrolling talents).
            ui.SkillTiles(PreviewLines(selected));
            ui.CreationTabs(new[] { "", "legendary", "rare", "common", "negative" }.Select(key =>
                (key.Length == 0 ? "全部" : key == "negative" ? "負面補點" : RarityLabel(key), key == talentFilter,
                    (Action)(() => { talentFilter = key; ShowTalents(1f); }))));
            var listedOptions = talentFilter is "" or "legendary"
                ? offered.Concat(TalentRules.All.Where(t => t.legendClass == "laterOnly"))
                : offered;
            var visible = listedOptions.Where(option =>
                    talentFilter.Length == 0
                    || (talentFilter == "negative" ? option.cost < 0 : option.rarity == talentFilter && option.cost >= 0))
                .OrderBy(option => option.cost < 0 ? 3 : option.rarity == "legendary" ? 0 : option.rarity == "rare" ? 1 : 2)
                .ThenByDescending(option => option.cost).ToArray();
            ui.CreationTalentScroll(visible, scrollPos, option =>
                ShowPick(option, option.cost < 0 ? "負面" : RarityLabel(option.rarity), talents.budget, talents.maxPicks,
                    () => ShowTalents(ui.TalentScrollPosition)));
        }

        /// <summary>
        /// Skill lines as they will stand after creation: the base tiers (劍 C/B, others D/C), then the background
        /// and talent rank/cap effects, each stacking additively (applied for real only in StartStory).
        /// </summary>
        private SkillLine[] PreviewLines(IEnumerable<CreationOption> picks, bool clamp = true)
        {
            var preview = RankSystem.ProtagonistSeed();
            var effects = (background?.effects ?? Array.Empty<GameEffect>())
                .Concat(picks.SelectMany(option => option.effects ?? Array.Empty<GameEffect>()));
            foreach (var effect in effects)
            {
                if (effect == null || effect.key is not ("rank" or "lineRank" or "cap"))
                    continue;
                var line = effect.@ref == "martial" ? RankSystem.Major(preview, MajorId)
                    : Array.Find(preview, entry => entry.id == effect.@ref);
                int value = Mathf.RoundToInt(effect.value);
                if (effect.key == "cap") RankSystem.Raise(line, 0, value);
                else RankSystem.Raise(line, value, 0);
            }
            if (clamp) RankSystem.ClampCreation(preview);
            return preview;
        }

        private string MajorId => RankSystem.IsCombat(state.Protagonist.major) ? state.Protagonist.major : "sword";

        /// <summary>v1126 #2: what 主修 decides, in one line (shared with the hero page's 調整主修).</summary>
        internal static string MajorExplanation(string major)
        {
            string line = EffectText.LineName(major);
            return $"主修{line}：標「主修武學」的天賦，階位與潛力都加在{line}；每月修練{line}一路另有加成；" +
                $"與弟子切磋的心得記在{line}；上陣時以{line}招式為主。進遊戲後可在主角頁「調整主修」改換。";
        }

        private int Spent => selected.Sum(option => option.cost);
        private bool CanPick(CreationOption option, int budget, int limit) =>
            selected.Count < limit && Spent + option.cost <= budget && TalentRules.Compatible(option, selected)
            && HighTierPickAllowed(option, selected);

        /// <summary>The unique-1 rule for 3-point skills (combat or life): at most one high-tier pick.</summary>
        internal static bool HighTierPickAllowed(CreationOption option, IEnumerable<CreationOption> picked) =>
            !RankSystem.IsHighTierSkill(option) || !(picked ?? Array.Empty<CreationOption>()).Any(RankSystem.IsHighTierSkill);

        /// <summary>v1129 T40: skills.json effects granted at creation — only picks that start mastered (3-pt life skills).</summary>
        internal static GameEffect[] CreationSkillEffects(IEnumerable<CreationOption> picks) =>
            (picks ?? Array.Empty<CreationOption>()).Where(RankSystem.StartsMastered)
                .SelectMany(option => option.effects ?? Array.Empty<GameEffect>()).Where(effect => effect != null).ToArray();

        private void ShowPick(CreationOption option, string group, int budget, int limit, Action redraw, SkillLine[] skillLines = null)
        {
            bool picked = selected.Contains(option);
            bool laterOnly = option.legendClass == "laterOnly";
            bool available = !laterOnly && (picked ? Spent - option.cost <= budget : CanPick(option, budget, limit));
            string label = $"{option.name}　{group}";
            string description = option.rarity == "legendary"
                ? option.desc + (laterOnly ? $"｜創角不可選・{option.unlockHint}" : available || picked ? "｜創角可選" : "｜創角目前不可選")
                : option.heroSummary ?? option.desc;
            var martialArt = skillLines != null && RankSystem.IsCombat(option.category) ? MartialArts.Find(option.id) : null;
            ui.CreationChoice(label, description, null, available ? () =>
            {
                if (picked) selected.Remove(option);
                else selected.Add(option);
                redraw();
            } : null, option.rarity ?? "common", picked, option.cost, tags: Details(option),
                icon: skillLines != null && !string.IsNullOrEmpty(option.category) ? UiKit.SkillIcon(option.category) : UiKit.TalentIcon(option), hoverTip: martialArt == null ? null :
                    () => ui.MartialArtTip(martialArt, skillLines, creation: true));
        }

        /// <summary>Gameplay effects of an option as a compact tag line (「武力 +2・身法 +2」).</summary>
        private string Details(CreationOption option)
        {
            // v1124: one shared formatter (EffectText) for creation tags and story-choice impact lines.
            // v1126 #2: 「主修武學」 bonuses name the line they land on.
            string major = EffectText.LineName(MajorId);
            var details = (option.effects ?? Array.Empty<GameEffect>())
                .Select(effect => effect?.@ref == "martial" && effect.key is "rank" or "lineRank" or "cap"
                    ? EffectText.Describe(effect).Replace("主修武學", $"主修（{major}）")
                    : EffectText.Describe(effect)).Where(line => line.Length > 0).ToList();
            if (!string.IsNullOrEmpty(option.category) && RankSystem.Categories.Any(entry => entry.id == option.category))
            {
                bool highTier = RankSystem.IsHighTierSkill(option), mastered = RankSystem.StartsMastered(option);
                string startTag = mastered ? "【高階限一・開局滿10級】" : (highTier ? "【高階限一】" : "") +
                    $"開局 {SkillMastery.StartingLevel(option)}／{SkillMastery.MaxLevel} 級";
                string masteryReward = details.Count > 0
                    ? (mastered ? "滿級屬性：" : "滿10級解鎖：") + string.Join("・", details)
                    : "";
                var skillParts = new List<string>
                {
                    $"{startTag}・潛力 +{RankSystem.LearnCapXp(option)}",
                    SkillMastery.DescribePerLevel(option)
                };
                if (!string.IsNullOrEmpty(masteryReward)) skillParts.Add(masteryReward);
                return string.Join("・", skillParts.Where(s => !string.IsNullOrEmpty(s)));
            }
            return string.Join("・", details);
        }

        private IEnumerable<CreationOption> ChosenTalents => (talents.talents ?? Array.Empty<CreationOption>())
            .Where(option => option != null && state.Protagonist.talents.Contains(option.id));

        private IEnumerable<CreationOption> ChosenSkills => (skills.skills ?? Array.Empty<CreationOption>())
            .Where(option => option != null && state.Protagonist.skills.Contains(option.id));

        // v1129: 1/2-point skills start at Lv 3/10 (grant per-level stats via SkillMastery, unlock mastery attribute rewards at Lv 10).
        // v1129 T40: the unique 3-point combat skill also starts at Lv 3 and unlocks its effects at Lv 10; only a 3-point
        // life skill still starts mastered (Lv 10/10) and grants its mastery effects immediately at creation.
        private IEnumerable<GameEffect> Bonuses(IEnumerable<CreationOption> talentPicks, IEnumerable<CreationOption> skillPicks) =>
            (background?.effects ?? Array.Empty<GameEffect>())
            .Concat(talentPicks.SelectMany(option => option.effects ?? Array.Empty<GameEffect>()))
            .Concat(CreationSkillEffects(skillPicks))
            .Where(effect => effect != null);

        private static int[] EffectAttributes(IEnumerable<GameEffect> effects)
        {
            var totals = new int[AttributeSystem.Count];
            foreach (var effect in effects)
            {
                int slot = AttributeSystem.Index(effect.key);
                if (slot >= 0) totals[slot] += Mathf.RoundToInt(effect.value);
            }
            return totals;
        }

        /// <summary>The live summary card: allocated attributes plus background / talent / skill bonuses, budgets and picks.</summary>
        private CreationSheet Sheet(IEnumerable<CreationOption> talentPicks, IEnumerable<CreationOption> skillPicks, string step)
        {
            var talentList = talentPicks.ToList();
            var skillList = skillPicks.ToList();
            var hero = state.Protagonist;
            var allEffects = Bonuses(talentList, skillList).ToArray();
            var bonuses = EffectAttributes(allEffects);
            var attrs = AttributeSystem.Normalize(hero.attrs).Select((value, slot) => value + bonuses[slot]).ToArray();
            var lines = PreviewLines(talentList, clamp: false);
            foreach (var art in skillList)
                RankSystem.Learn(lines, art, creation: true);
            RankSystem.ClampCreation(lines, out var overflows);
            lastOverflows = overflows;

            // Live training-speed multiplier for the protagonist's 主修 line (matching GameState.TrainingGain).
            int trainPct = Mathf.RoundToInt(allEffects.Where(e => e.key == "trainBonusPct").Sum(e => e.value));
            int majorStudyPct = Mathf.RoundToInt(allEffects.Where(e => e.key == "studyPct" &&
                (string.IsNullOrEmpty(e.@ref) || e.@ref == "all" || e.@ref == "martial" || e.@ref == MajorId)).Sum(e => e.value));
            majorStudyPct += overflows.Where(ov => ov.LineId == MajorId).Sum(ov => ov.BonusStudyPct);
            float studyMul = Mathf.Max(.1f, 1f + trainPct / 100f) * Mathf.Max(.25f, 1f + majorStudyPct / 100f);
            string studyNote = (trainPct != 0 || majorStudyPct != 0)
                ? $"含天賦／溢出對主修（{EffectText.LineName(MajorId)}）修習加成：{majorStudyPct:+0;-0;0}%{(trainPct != 0 ? $"・全門修練 {trainPct:+0;-0;0}%" : "")}"
                : null;
            var modEffects = talentList.Concat(skillList).SelectMany(o => o.modifiers ?? Array.Empty<GameEffect>()).Where(e => e != null).ToArray();
            float hitBonus = Mathf.Min(12f, modEffects.Where(e => e.key == "hit").Sum(e => e.value)) / 100f;
            float dodgeBonus = Mathf.Min(12f, modEffects.Where(e => e.key == "dodge").Sum(e => e.value)) / 100f;
            float critBonus = Mathf.Min(12f, modEffects.Where(e => e.key == "crit").Sum(e => e.value)) / 100f;
            float insightBonus = allEffects.Where(e => e.key == "insightChance").Sum(e => e.value);

            var skillIdArr = skillList.Select(o => o.id).ToArray();
            var sheet = new CreationSheet
            {
                name = hero.name, title = UiKit.HeroTitle(hero) == hero.name ? "" : UiKit.HeroTitle(hero), portrait = hero.portrait ?? hero.lookId, gender = hero.gender,
                standee = CharacterFactory.HeroOriginStandee(hero.gender, hero.lookId ?? hero.portrait, background?.id, hero.title),
                background = background?.name, attrs = attrs, lines = lines,
                skillIds = skillIdArr, skillLevels = SkillMastery.InitCreationLevels(skillIdArr),
                studyTalentMul = studyMul, studyTalentNote = studyNote,
                hitBonus = hitBonus, dodgeBonus = dodgeBonus, critBonus = critBonus, insightBonus = insightBonus,
                picksHeading = step == "技藝" ? "已習技藝" : "已選天賦"
            };
            sheet.budgets.Add(("天賦點", talents.budget - talentList.Sum(option => option.cost), talents.budget));
            sheet.budgets.Add(("技藝點", skills.budget - skillList.Sum(option => option.cost), skills.budget));
            sheet.budgets.Add(("屬性點", freeAttributes, characters.attrPoints));
            var pickList = step == "技藝" ? skillList : talentList;
            sheet.picks.AddRange(pickList.Select(option => option.name));
            foreach (var option in pickList)
                sheet.pickRows.Add((option.name, PickDetail(option), UiKit.TalentIcon(option), null));
            return sheet;
        }

        /// <summary>v1126c PF: the short effect line under a pick in the 已選 drop-down (effects, else the description).</summary>
        private string PickDetail(CreationOption option)
        {
            string detail = Details(option);
            return string.IsNullOrWhiteSpace(detail) ? option.desc ?? "" : detail;
        }

        private static string RarityLabel(string rarity) => rarity switch
        {
            "rare" => "稀有", "legendary" => "傳奇", _ => "普通"
        };

        private void CompleteTalents()
        {
            state.Protagonist.talents = SelectedIds;
            Restore(skills.skills, state.Protagonist.skills);
            ShowSkills();
        }

        private void ShowSkills()
            => ShowSkills(Vector2.one);

        private List<RankSystem.CreationOverflow> lastOverflows = new();

        private string FormatOverflowSummary()
        {
            if (lastOverflows == null || lastOverflows.Count == 0) return null;
            var parts = lastOverflows.Select(ov =>
                $"{EffectText.LineName(ov.LineId)} 溢出折算：起始進度 +{ov.BonusProgress}・修習速度 +{ov.BonusStudyPct}%");
            return "A+ 溢出補償：" + string.Join("；", parts);
        }

        private void ShowSkills(Vector2 scrollPosition)
        {
            var sheet = Sheet(ChosenTalents, selected, "技藝");
            var headerLines = new List<string>
            {
                "每門技藝皆有 1～10 級：1／2 點開局 3／10 級（享前 3 級每級數值，滿 10 級領屬性點）；3 點高階限選 1 門：戰鬥武學同樣開局 3／10 級（每級數值較高），生活技藝開局滿級。潛力上限隨累積漸進提升。"
            };
            string ovLine = FormatOverflowSummary();
            if (!string.IsNullOrEmpty(ovLine)) headerLines.Add(ovLine);
            ui.ShowCreation("武學與技藝", headerLines, Back(() =>
                {
                    state.Protagonist.skills = SelectedIds;
                    StartTalents();
                }), CompleteSkills, CompleteSkills);
            ui.CreationSummary(sheet);
            ui.SkillTiles(sheet.lines);
            var arts = (skills.skills ?? Array.Empty<CreationOption>()).Where(option => option != null).ToArray();
            var combat = arts.Where(art => RankSystem.IsCombat(art.category)).ToArray();
            var production = arts.Where(art => !RankSystem.IsCombat(art.category)).ToArray();
            ui.CreationArts(combat, production, scrollPosition, option =>
                ShowPick(option, RankSystem.Categories.FirstOrDefault(category => category.id == option.category)?.name,
                    skills.budget, int.MaxValue, () => ShowSkills(ui.ArtsScrollPosition), sheet.lines));
        }

        private void CompleteSkills()
        {
            state.Protagonist.skills = SelectedIds;
            skillEffects = CreationSkillEffects(selected);
            ShowAttributes();
        }

        private void ShowAttributes()
        {
            var actions = new (string, Action)[]
            {
                ("上一步", () =>
                {
                    Restore(skills.skills, state.Protagonist.skills);
                    ShowSkills();
                }),
                ("隨機分配", RollAttributes)
            };
            ui.ShowCreation("屬性", new[] { $"可分配點數　{freeAttributes}／{characters.attrPoints}　　" +
                    $"每項基礎 {characters.attrBase}，最低 {characters.attrMin}（降低可退回點數），最高 {characters.attrMax}" },
                actions, ShowLegacyShop, ShowLegacyShop);
            ui.CreationSummary(Sheet(ChosenTalents, ChosenSkills, "屬性"));
            var bonuses = EffectAttributes(Bonuses(ChosenTalents, ChosenSkills));
            var values = state.Protagonist.attrs = AttributeSystem.Normalize(state.Protagonist.attrs);
            for (int index = 0; index < AttributeSystem.Count; index++)
            {
                int slot = index;
                int value = values[slot];
                ui.CreationAttribute(slot, value, characters.attrBase, characters.attrMin, characters.attrMax, bonuses[slot],
                    AttributeSystem.Benefits[slot],
                    value > characters.attrMin ? () => ChangeAttribute(slot, -1) : null,
                    freeAttributes > 0 && value < characters.attrMax ? () => ChangeAttribute(slot, 1) : null,
                    AttributePerPoint.Describe(slot));
            }
        }

        private void RollAttributes()
        {
            var values = state.Protagonist.attrs = AttributeSystem.Normalize(state.Protagonist.attrs);
            for (int slot = 0; slot < allocated.Length; slot++)
            {
                values[slot] -= allocated[slot];
                freeAttributes += allocated[slot];
                allocated[slot] = 0;
            }

            var available = Enumerable.Range(0, allocated.Length)
                .Where(slot => values[slot] < characters.attrMax).ToList();
            while (freeAttributes > 0 && available.Count > 0)
            {
                int index = UnityEngine.Random.Range(0, available.Count);
                int slot = available[index];
                allocated[slot]++;
                freeAttributes--;
                if (++values[slot] == characters.attrMax)
                    available.RemoveAt(index);
            }
            ShowAttributes();
        }

        private void ChangeAttribute(int index, int delta)
        {
            allocated[index] += delta;
            freeAttributes -= delta;
            state.Protagonist.attrs[index] += delta;
            ShowAttributes();
        }

        private void ShowLegacyShop()
        {
            legacyFocused ??= LegacySystem.Catalog[0];
            int total = LegacySystem.TotalPoints;
            int spent = legacyPicks.Sum(kv =>
            {
                var def = LegacySystem.Catalog.FirstOrDefault(x => x.id == kv.Key);
                return def == null ? 0 : def.cost * kv.Value;
            });
            int left = total - spent;
            var actions = new (string, Action)[]
            {
                ("上一步", ShowAttributes),
                ("清空物資", () => { legacyPicks.Clear(); ShowLegacyShop(); }),
                ("推薦攜帶", RecommendLegacyPicks)
            };
            ui.ShowCreation("先輩遺澤", Array.Empty<string>(), actions, StartStory, StartStory);
            ui.CreationLegacyShop(total, left, legacyPicks, legacyFocused, (def, delta) =>
            {
                int cur = legacyPicks.TryGetValue(def.id, out var q) ? q : 0;
                int next = Mathf.Clamp(cur + delta, 0, def.maxQty);
                if (next == 0) legacyPicks.Remove(def.id);
                else legacyPicks[def.id] = next;
                ShowLegacyShop();
            }, def =>
            {
                legacyFocused = def;
            });
        }

        private void RecommendLegacyPicks()
        {
            legacyPicks.Clear();
            legacyPicks["leg_qingfeng"] = 1;
            legacyPicks["leg_robe"] = 1;
            legacyPicks["leg_boots"] = 1;
            legacyPicks["item_jinchuang"] = 2;
            legacyPicks["book_sword"] = 1;
            ShowLegacyShop();
        }

        private void StartStory()
        {
            state.Protagonist.backgroundId = background?.id;
            state.ApplyEffects(background?.effects);
            foreach (string id in state.OwnedTalentsOf(GameState.HeroId))
                state.ApplyCreationTalent(id);
            foreach (var art in (skills.skills ?? Array.Empty<CreationOption>())
                         .Where(option => option != null && state.Protagonist.skills.Contains(option.id)))
                RankSystem.Learn(state.Protagonist.lines, art, creation: true);
            state.Protagonist.skillLevels = SkillMastery.InitCreationLevels(state.Protagonist.skills);
            RankSystem.ClampCreation(state.Protagonist.lines, out var overflows);
            if (overflows.Count > 0)
            {
                var compEffects = overflows.Where(ov => ov.BonusStudyPct > 0)
                    .Select(ov => new GameEffect { key = "studyPct", @ref = ov.LineId, value = ov.BonusStudyPct }).ToArray();
                state.ApplyEffects(compEffects);
            }
            state.ApplyEffects(skillEffects);
            LegacySystem.ApplyCarried(state, legacyPicks);
            AudioManager.Music("title");
            Play(story.openingBeats, PlaySuccession, SkipIntroToChoices);
        }

        /// <summary>Skip only the opening narration/intro beats and stop at the first player decision (門派之變).</summary>
        private void SkipIntroToChoices()
        {
            if (state.Protagonist.title is "三師兄" or "三師姐")
                TakeActingTitle();
            ChooseDisaster();
        }

        /// <summary>v1124 B10: the sect asks the protagonist to stand in as 代掌門; then B9, the friend arrives.</summary>
        private void PlaySuccession() => Play(story.successionBeats, () =>
        {
            TakeActingTitle();
            Play(story.friendBeats, IntroduceSectGoals, SkipIntroToChoices);
        }, SkipIntroToChoices);

        /// <summary>
        /// v1126 #8 / #14: after taking over, the 軍師 (the friend of the opposite sex) lays out the four routes in
        /// person and says the choice is the hero's, then speaks of the neighbouring powers in plain words — the
        /// relation itself is a tag on screen, never part of the line (quests.json).
        /// </summary>
        private void IntroduceSectGoals() => IntroduceSectGoals(false);

        private void IntroduceSectGoals(bool factionsOnly, int skip = 0)
        {
            var board = QuestBoardData.Data;
            var opening = (factionsOnly ? Array.Empty<string>() : board.opening ?? Array.Empty<string>()).Where(text => !string.IsNullOrWhiteSpace(text))
                .Select(text => new StoryBeat { speaker = "{friend}", portrait = "friend", text = text }).ToList();
            foreach (var intro in board.factionIntro ?? Array.Empty<QuestIntro>())
            {
                var faction = intro == null ? null : GameState.FindFaction(intro.id);
                if (faction == null || string.IsNullOrWhiteSpace(intro.text)) continue;
                var beat = new StoryBeat { speaker = "{friend}", portrait = "friend", text = intro.text };
                beatTags[beat] = $"{faction.Label}・{faction.Relation}";
                opening.Add(beat);
            }
            if (opening.Count == 0) { ui.ShowSectGoals(state, ChooseDisaster); return; }
            Play(opening.Skip(Mathf.Clamp(skip, 0, opening.Count - 1)).ToArray(), ChooseDisaster, SkipIntroToChoices);
        }

        /// <summary>v1126 #14: on-screen tags (e.g. 「少林寺・友好」) for beats whose line must not spell them out.</summary>
        private readonly Dictionary<StoryBeat, string> beatTags = new();

        internal void CaptureAdvisorOpening(int skip = 0) => IntroduceSectGoals(false, skip);

        /// <summary>v1126 capture: the friend's beat about the Xie family's support (#0).</summary>
        internal void CaptureFriendFamily()
        {
            var beats = story.friendBeats ?? Array.Empty<StoryBeat>();
            CaptureBeats(beats, Math.Max(0, Array.FindIndex(beats, beat => beat.text?.Contains("空手") == true)));
        }

        /// <summary>v1126 capture: 「門中事務，交給老三……替{he}看著」 (#6).</summary>
        internal void CaptureMasterLeaves()
        {
            var beats = story.openingBeats ?? Array.Empty<StoryBeat>();
            CaptureBeats(beats, Math.Max(0, Array.FindIndex(beats, beat => beat.text?.Contains("交給老三") == true)));
        }
        internal void CaptureAdvisorFaction() => IntroduceSectGoals(true);

        private void TakeActingTitle()
        {
            if (string.IsNullOrWhiteSpace(story.actingTitle)) return;
            state.Protagonist.title = story.actingTitle;
            state.ApplyEffects(new[] { new GameEffect { key = "flag", @ref = "acting_head", value = 1 } });
        }

        internal void CaptureSuccession() => CaptureBeats(story.successionBeats, 1);

        internal void CaptureFriendArrival() => CaptureFriendArrival(true);

        internal void CaptureFriendArrival(bool female)
        {
            if (female)
            {
                state.Protagonist.gender = "女";
                state.Protagonist.name = "盧凝雪";
                state.Protagonist.portrait = state.Protagonist.lookId = "hero_f1";
            }
            CaptureBeats(story.friendBeats, 2);
        }

        private void CaptureBeats(StoryBeat[] beats, int index)
        {
            if (beats == null || beats.Length == 0) { ChooseDisaster(); return; }
            index = Mathf.Clamp(index, 0, beats.Length - 1);
            currentCg = beats.Take(index + 1).Select(beat => AdviserArt(beat.image))
                .LastOrDefault(image => !string.IsNullOrEmpty(image) && PortraitService.Story(image) != null) ?? currentCg;
            Play(beats.Skip(index).ToArray(), ChooseDisaster, SkipStory);
        }

        private void ChooseDisaster()
        {
            var options = story.disasters ?? Array.Empty<StoryDisaster>();
            if (options.Length == 0) { ChooseLocation(); return; }
            ui.ShowCreation("門派之變", new[] { FormatStory(story.disasterPrompt) }, null, null);
            ui.CreationGrid(2, (options.Length + 1) / 2, 262);
            foreach (var option in options)
                // v1124 B6: difficulty badge from prologue.json and the real effects generated from the data.
                ui.CreationChoice(ChoiceTitle(option.name, EffectText.Difficulty(option.difficulty)),
                    FormatStory(option.summary), option.image, () =>
                {
                    state.Story.disasterId = option.id;
                    state.ApplyEffects(option.effects);
                    AudioManager.Music(option.id == "treasure" ? "battle" : "sorrow");
                    Play(option.beats, () => ChooseResponse(option), () => ChooseResponse(option));
                }, effect: EffectText.Describe(option.effects, state));
        }

        private void ChooseResponse(StoryDisaster disaster)
        {
            var options = disaster.responses ?? Array.Empty<StoryResponse>();
            if (options.Length == 0) { ChooseLocation(); return; }
            ui.ShowCreation("去留之策", new[] { FormatStory(disaster.responsePrompt) }, null, null);
            // v1124 B7: taller cards so the 「影響」 line and the full summary both fit.
            ui.CreationGrid(3, (options.Length + 2) / 3, 600);
            foreach (var option in options)
                ui.CreationChoice(option.name, FormatStory(option.summary),
                    PortraitService.ResponseArt(disaster.id, option.id, option.image
                        ?? option.beats?.FirstOrDefault(beat => !string.IsNullOrEmpty(beat.image))?.image), () =>
                {
                    SetResponse(option);
                    if (option.id == "independent")
                    {
                        Play(option.beats, ChooseLocation, ChooseLocation);
                    }
                    else
                    {
                        AssignShelterLocation(disaster?.id, option.id);
                        Play(option.beats, () => Play(story.closingBeats, ChooseExileSectName, ChooseExileSectName), ChooseExileSectName);
                    }
                }, banner: true, effect: EffectText.Describe(option.effects, state));
        }

        private static string ChoiceTitle(string name, string badge) =>
            string.IsNullOrEmpty(badge) ? name : $"{name}　{badge}";

        private void AssignShelterLocation(string disasterId, string responseId)
        {
            string node = (disasterId, responseId) switch
            {
                ("treasure", "submit") => "shanzhou",
                ("treasure", "ally") => "huashan",
                ("court", "submit") => "luoyang",
                ("court", "ally") => "shaolin",
                ("betrayal", "submit") => "funiu",
                ("betrayal", "ally") => "huashan",
                ("plague", "submit") => "luoyang",
                ("plague", "ally") => "liangzhou",
                _ => "huashan"
            };
            state.Story.locationId = $"shelter_{disasterId}_{responseId}";
            state.Story.mapNode = node;
        }

        private void SetResponse(StoryResponse option)
        {
            state.Story.responseId = option.id;
            state.ApplyEffects(option.effects);
        }

        private void ChooseLocation() => ChooseLocation(previewFirst: false);

        private void ChooseLocation(bool previewFirst)
        {
            AudioManager.Music("jianghu_map");
            var options = story.locations ?? Array.Empty<StoryLocation>();
            if (options.Length == 0) { Play(story.closingBeats, ChooseExileSectName, ChooseExileSectName); return; }
            ui.ShowSettlementMap(state, options, FormatStory(story.locationPrompt), option =>
            {
                SetLocation(option);
                Play(story.closingBeats, ChooseExileSectName, ChooseExileSectName);
            }, null, previewFirst);
        }

        /// <summary>v1130: After losing Xiaoshan and picking a new refuge, let the player name their exile sect.</summary>
        private void ChooseExileSectName()
        {
            ui.CloseStoryBeat();
            string siteName = WorldMapData.Load().NodeLabel(state.StartNode);
            string localPick = !string.IsNullOrWhiteSpace(siteName) && siteName != "崤山"
                ? siteName + "劍廬" : GameState.RandomSectName();
            if (string.IsNullOrWhiteSpace(state.Story.customSectName))
                state.Story.customSectName = localPick;
            string draft = state.Story.customSectName;
            ui.ShowCreation("重立門戶・暫定門號",
                new[]
                {
                    $"崤山舊山門已失，眾人於【{siteName}】重整旗鼓。為避仇敵耳目並昭示新生，請為本門暫定名號：",
                    "（可自由輸入或隨機門號；日後隨時可於「人事 → 更改門號」修改，光復崤山時亦可選擇重舉【崤山劍門】大旗。）"
                },
                new (string, Action)[]
                {
                    ("開山立幟・踏入江湖", () =>
                    {
                        state.Story.customSectName = string.IsNullOrWhiteSpace(draft) ? localPick : draft.Trim();
                        Finish();
                    })
                }, null);
            ui.CreationSectNameInput(draft, v => { if (!string.IsNullOrWhiteSpace(v)) draft = v.Trim(); },
                GameState.RandomSectName);
        }

        private void SetLocation(StoryLocation option)
        {
            state.Story.locationId = option.id;
            state.Story.mapNode = option.node;
            state.ApplyEffects(option.effects);
        }

        private void SkipStory()
        {
            var disaster = story.disasters?.FirstOrDefault(entry => entry.id == state.Story.disasterId)
                ?? story.disasters?.FirstOrDefault();
            if (disaster != null && string.IsNullOrEmpty(state.Story.disasterId))
            {
                state.Story.disasterId = disaster.id;
                state.ApplyEffects(disaster.effects);
            }
            var responses = disaster?.responses;
            var response = responses?.FirstOrDefault(entry => entry.id == "independent") ?? responses?.FirstOrDefault();
            if (response != null && string.IsNullOrEmpty(state.Story.responseId))
                SetResponse(response);
            var location = story.locations?.FirstOrDefault();
            if (location != null && string.IsNullOrEmpty(state.Story.locationId))
                SetLocation(location);
            Finish();
        }

        private string AdviserArt(string image) => image == "cg_friend_arrival" && state.FriendId == "friend_f"
            ? "cg_friend_arrival_f" : image;

        private void Play(StoryBeat[] beats, Action next, Action skip)
        {
            int index = 0;
            ShowNext();
            void ShowNext()
            {
                if (index >= (beats?.Length ?? 0)) { next(); return; }
                var beat = beats[index++];
                string friendId = state.FriendId;
                // Story characters always use their own portrait id (never a recruit/fallback image).
                string portrait = beat.portrait == "hero" ? state.Protagonist.portrait ?? state.Protagonist.lookId :
                    PortraitService.StoryId(beat.portrait, friendId == "friend_m" ? "男" : "女");
                // A CG still waiting for art (listed in v1124_art_todo.md) keeps the previous illustration.
                string image = AdviserArt(beat.image);
                if (!string.IsNullOrEmpty(image) && PortraitService.Story(image) != null)
                    currentCg = image;
                ui.ShowStoryBeat(FormatStory(beat.speaker), FormatStory(beat.text), currentCg, portrait,
                    beat.portrait != "hero", ShowNext, skip, voiceText: beat.text, femaleHero: state.Protagonist.gender == "女",
                    speakerOnRight: !string.IsNullOrEmpty(portrait)
                        && beat.portrait is not ("hero" or "lin" or "xu" or "master")
                        && !portrait.StartsWith("friend_", StringComparison.Ordinal),
                    tag: beatTags.TryGetValue(beat, out var tag) ? tag : null);
            }
        }

        private StoryCharacter Friend()
        {
            return characters.storyCharacters?.FirstOrDefault(entry => entry.id == state.FriendId);
        }

        private string FormatStory(string text) => CastDialogue.Format(state, text).Replace("{title}", UiKit.HeroTitle(state.Protagonist))
            .Replace("{name}", state.Protagonist.name)
            .Replace("{friend}", Friend()?.name ?? "故友").Replace("{he}", "他") /* v1126b: 唐人「他」不分男女，指主角一律用「他」 */
            .Replace("{guestSect}", QuestBoardData.Data.guestSect);

        private void Finish()
        {
            // Skipped stories still end with the protagonist standing in as 代掌門 (B10).
            if (state.Protagonist.title is "三師兄" or "三師姐")
                TakeActingTitle();
            ui.CloseStoryBeat();
            ui.CloseModal(force: true);
            state.RegisterHomeTerritory();
            state.GrantHomeResources();
            state.WelcomeAdviser(true);
            state.EnsureAllSkillLevels();
            state.RefillAp();
            done(state);
        }
    }
}
