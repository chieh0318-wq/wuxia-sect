using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private StoryCharacter[] storyCharacters;
        private MapFaction requestedLeader;
        private StoryCharacter[] StoryCharacters => storyCharacters ??=
            (M2Data.Load<CharacterCatalog>("characters").storyCharacters ?? Array.Empty<StoryCharacter>())
            .Where(person => person != null && !string.IsNullOrEmpty(person.id)).ToArray();

        private StoryCharacter FactionLeader(MapFaction faction) => WithLiveMartial(
            StoryCharacters.FirstOrDefault(person => person.id == faction.PortraitId) ?? new StoryCharacter
            {
                id = faction.PortraitId, name = faction.leader ?? faction.Label, title = "掌門",
                faction = faction.id, portrait = faction.PortraitId
            }, faction, faction.leader);

        private StoryCharacter WithLiveMartial(StoryCharacter source, MapFaction faction, string fighterName)
        {
            if (faction == null || !state.IsFactionKnown(faction.id) || string.IsNullOrEmpty(fighterName)) return source;
            var fighter = state.FactionFighter(faction, fighterName);
            var person = JsonUtility.FromJson<StoryCharacter>(JsonUtility.ToJson(source));
            person.rank = state.FighterRank(fighter);
            person.cap = GameState.FighterCap(fighter);
            person.lines = fighter.lines;
            person.signatureSkills = fighter.signatureSkills;
            person.attrs = fighter.attrs;
            person.portrait = fighter.portrait;
            return person;
        }

        private IEnumerable<StoryCharacter> FactionGuardCards(MapFaction faction) =>
            state.FactionCombatRoster(faction).Where(GameState.IsRosterGuard).Select(fighter => new StoryCharacter
            {
                id = fighter.id, name = fighter.name, gender = fighter.gender, faction = faction.id,
                title = GameState.GuardRole(fighter), portrait = fighter.portrait, rank = state.FighterRank(fighter),
                cap = GameState.FighterCap(fighter), lines = fighter.lines, signatureSkills = fighter.signatureSkills,
                attrs = fighter.attrs
            });

        private void OpenMapLeader(MapFaction faction)
        {
            requestedLeader = faction;
            map.Close();
            if (!ui.ModalOpen) ShowRequestedLeader();
        }

        private void ShowRequestedLeader()
        {
            if (requestedLeader == null) return;
            var person = FactionLeader(requestedLeader);
            requestedLeader = null;
            ShowCharacterDetail(person, () => { ui.CloseModal(force: true); OpenWorldMap(); });
        }

        private string directoryFocus;
        private int directorySortIndex = 3; // Default sort by 戰力 descending (or 0 for default order)
        private bool directorySortDesc = true;
        private static readonly string[] DirectorySortLabels =
            { "人物", "身分", "武學", "戰力", "武", "身", "骨", "內", "悟", "魅", "運", "忠／好", "專長生活", "狀態" };

        private void ShowCharacterDirectory()
        {
            if (choosingBuilding) CancelBuild();
            sectRosterMode = false;
            ShowCharacterDirectory(0);
        }

        private void ShowCharacterDirectory(int filter) => ShowCharacterDirectory(filter, directoryFocus);

        /// <summary>v1125 #18: the 本門 toolbar list — only our own people (hero, elders, seniors, disciples, friend).</summary>
        private bool sectRosterMode;

        private void ShowSectRoster()
        {
            if (choosingBuilding) CancelBuild();
            sectRosterMode = true;
            ShowCharacterDirectory(0, directoryFocus);
            tutorial?.Record("open_roster"); // v1125 #7
        }

        private void ShowCharacterDirectory(int filter, string focusId)
        {
            ui.CloseBuilding();
            ui.CloseDialogue();
            ui.CloseTalk(false);
            var factions = WorldMapData.Load().Factions;
            var characters = new[] { HeroCharacter() }.Concat(StoryCharacters).Concat(state.Data.Disciples.Select(seed =>
            {
                var current = state.Disciples.FirstOrDefault(person => person.id == seed.id) ?? seed;
                return new StoryCharacter
                {
                    id = seed.id, name = current.name, gender = current.gender, age = current.age,
                    title = GameState.DisplayTitle(state, current), faction = state.Data.Start.sectName,
                    portrait = PortraitService.FindPortrait(seed.id) != null ? seed.id : current.portrait ?? seed.id,
                    rank = current.rank ?? (current.lines?.Length > 0 ? RankSystem.Martial(current.lines) : null),
                    cap = current.cap ?? (current.lines?.Length > 0 ? RankSystem.Martial(current.lines, true) : null), lines = current.lines,
                    personality = seed.personality ?? seed.trait, background = seed.background,
                    relation = seed.relation, signatureSkills = seed.signatureSkills, questline = seed.questline,
                    desc = seed.blurb, attrs = current.attrs
                };
            })).Concat(RecruitCharacters()).Concat(factions.Where(faction => state.IsFactionKnown(faction.id)).Select(FactionLeader))
                .Concat(sectRosterMode ? Enumerable.Empty<StoryCharacter>() :
                    factions.Where(f => state.IsFactionKnown(f.id)).SelectMany(FactionGuardCards))
                .GroupBy(person => person.id).Select(group => group.First());
            // v1148 #2: separate controllable sect members from retired elders (master/uncle_schemer).
            bool sectOnly = sectRosterMode;
            string[] filters = sectOnly ? new[] { "本門在編", "同門弟子", "隱居師長", "門派階級樹" }
                : new[] { "全部", "師門", "敵對", "朝廷", "各派掌門", "新秀", "各派階級樹" };
            int treeTab = filters.Length - 1;
            if (filter == treeTab)
            {
                ShowHierarchyTreeView(filters, filter, sectOnly, characters.ToArray(), factions.ToArray());
                return;
            }
            var filtered = characters.Where(person =>
            {
                var faction = FactionOf(person, factions);
                bool leader = faction != null && faction.PortraitId == person.id;
                if (leader && !state.IsFactionKnown(faction.id)) return false;
                if (person.id is "friend_m" or "friend_f" && person.id != state.FriendId) return false;
                if (sectOnly)
                    return OwnPerson(person) && filter switch
                    {
                        0 => person.id == HeroCharacterId || state.Disciples.Any(member => member.id == person.id),
                        1 => state.Disciples.Any(member => member.id == person.id),
                        2 => person.id == "master" || (person.id == "uncle_schemer" && !state.Disciples.Any(member => member.id == "uncle_schemer")),
                        _ => true
                    };
                return filter switch
                {
                    1 => OwnPerson(person),
                    2 => IsHostile(person, faction),
                    3 => faction?.Court == true || person.id == "official",
                    4 => leader || (person.id?.StartsWith("leader_", StringComparison.Ordinal) == true),
                    5 => person.id?.StartsWith("prodigy_", StringComparison.Ordinal) == true,
                    _ => true
                };
            }).Select((person, order) => (person, order));
            var visible = (directorySortIndex == 0 && directorySortDesc
                ? filtered.OrderBy(pair => SectOrder(pair.person, pair.order))
                : directorySortDesc
                    ? filtered.OrderByDescending(pair => DirectorySortKey(pair.person, directorySortIndex)).ThenBy(pair => SectOrder(pair.person, pair.order))
                    : filtered.OrderBy(pair => DirectorySortKey(pair.person, directorySortIndex)).ThenBy(pair => SectOrder(pair.person, pair.order)))
                .Select(pair => pair.person).ToArray();
            int focus = Math.Max(0, Array.FindIndex(visible, person => person.id == focusId));
            directoryFocus = visible.Length > 0 ? visible[focus].id : null;
            int[] kinds = visible.Select(person => PersonKind(person, FactionOf(person, factions))).ToArray();
            string[] factionNames = visible.Select(person => person.id == state.FriendId ? GuestLabel :
                FactionOf(person, factions)?.Label ?? person.faction).ToArray();
            string[] lifeSkills = visible.Select(person => CombatSummary(DirectorySkillLines(person), int.MaxValue) + "\n生活　" + LifeSkillSummary(DirectorySkillLines(person), int.MaxValue)).ToArray();
            var dossier = visible.Length == 0 ? null : BuildDossier(visible[focus], factions, filter);
            var tableRows = visible.Select((person, idx) => BuildRosterRow(person, kinds[idx], factionNames[idx], sectOnly)).ToArray();
            ui.ShowDirectory(filters, filter, next => ShowCharacterDirectory(next, directoryFocus), visible, kinds, factionNames,
                visible.Length == 0 ? -1 : focus, index => ShowCharacterDirectory(filter, visible[index].id),
                dossier, sectOnly ? "本門" : "江湖人物",
                lifeSkills, () => sectRosterMode = false, rosterState: sectOnly ? state : null,
                sortLabels: DirectorySortLabels, sortIndex: directorySortIndex, sortDesc: directorySortDesc,
                onSort: nextSort =>
                {
                    if (directorySortIndex == nextSort) directorySortDesc = !directorySortDesc;
                    else { directorySortIndex = nextSort; directorySortDesc = true; }
                    ShowCharacterDirectory(filter, directoryFocus);
                },
                tableRows: tableRows,
                openDossier: dossier == null ? null : (Action)(() => OpenDirectoryDossier(filter, visible, factions, focus)));
        }

        private void OpenDirectoryDossier(int filter, StoryCharacter[] visible, IEnumerable<MapFaction> factions, int index)
        {
            if (visible == null || visible.Length == 0 || index < 0 || index >= visible.Length) return;
            var person = visible[index];
            var dossier = BuildDossier(person, factions, filter);
            (string, Action)? prev = visible.Length > 1
                ? (visible[(index - 1 + visible.Length) % visible.Length].name,
                    (Action)(() => OpenDirectoryDossier(filter, visible, factions, (index - 1 + visible.Length) % visible.Length)))
                : null;
            (string, Action)? next = visible.Length > 1
                ? (visible[(index + 1) % visible.Length].name,
                    (Action)(() => OpenDirectoryDossier(filter, visible, factions, (index + 1) % visible.Length)))
                : null;
            string counter = visible.Length > 1 ? $"{index + 1}／{visible.Length}" : null;
            ui.ShowDossierModal(dossier, () => ShowCharacterDirectory(filter, person.id), prev, next, counter);
        }

        private RosterTableRow BuildRosterRow(StoryCharacter person, int kind, string factionName, bool sectOnly)
        {
            var lines = DirectorySkillLines(person) ?? Array.Empty<SkillLine>();
            var attrs = DirectoryAttrs(person);
            var disciple = state.Disciples.FirstOrDefault(d => d.id == person.id);
            bool hero = person.id == HeroCharacterId;
            string roleText = sectOnly
                ? (string.IsNullOrEmpty(person.title) ? person.role ?? "本門弟子" : person.title)
                : (string.IsNullOrEmpty(factionName) ? "江湖散人" : factionName);
            int bestCombat = Math.Max(lines.Where(l => l != null && RankSystem.IsCombat(l.id))
                .Select(l => RankSystem.Index(l.rank)).DefaultIfEmpty(-1).Max(), RankSystem.Order(person.rank));
            string martialRank = bestCombat >= 0 ? RankSystem.At(bestCombat) : (person.rank ?? "？");
            string loyaltyText = hero ? "掌門"
                : disciple != null ? $"忠 {disciple.loyalty}"
                : $"好 {state.CharacterRelation(person.id):+0;-0;0}";
            var topLife = lines.Where(l => l != null && !RankSystem.IsCombat(l.id) && RankSystem.Index(l.rank) >= 0)
                .OrderByDescending(l => RankSystem.Index(l.rank)).Take(2)
                .Select(l => $"{EffectText.LineName(l.id)}{l.rank}").ToArray();
            string lifeSummary = topLife.Length > 0 ? string.Join(" ", topLife) : "—";
            bool acted = (hero || disciple != null) && AssignmentSystem.Remaining(state, person.id) == 0;
            string statusText = hero || disciple != null
                ? (acted ? $"{state.LocationStatus(person.id)}・本旬已行動" : state.LocationStatus(person.id))
                : (person.title ?? "江湖人士");
            var tIds = state.TalentsOf(hero ? GameState.HeroId : person.id);
            string talentNames = tIds.Length == 0 ? "無"
                : string.Join("", tIds.Take(6).Select(id => $"【{TalentTips.Name(id)}】")) +
                  (tIds.Length > 6 ? $" 等 {tIds.Length} 項（移入看詳情）" : "");
            string studyText = hero || disciple != null ? state.StudyLabel(person.id, compact: false) : CombatSummary(lines, 3);
            string bottomSummary = $"{studyText}\n天賦：{talentNames}";

            return new RosterTableRow
            {
                person = person,
                kind = kind,
                roleText = roleText,
                martialRank = martialRank,
                power = DirectoryPower(person),
                attrs = attrs,
                loyaltyText = loyaltyText,
                lifeSummary = lifeSummary,
                statusText = statusText,
                acted = acted,
                bottomSummary = bottomSummary
            };
        }

        private int[] DirectoryAttrs(StoryCharacter person)
        {
            if (person.id == HeroCharacterId) return state.HeroAttributes;
            var disciple = state.Disciples.FirstOrDefault(d => d.id == person.id);
            if (disciple != null) return state.DiscipleAttributes(disciple);
            return person.attrs != null ? AttributeSystem.Normalize(person.attrs) : EstimateAttributes(person);
        }

        private int DirectoryPower(StoryCharacter person)
        {
            var stats = AttributeSystem.Derive(DirectoryAttrs(person), DirectorySkillLines(person));
            return Math.Max(stats.Attack, stats.QiPower) + stats.OuterDefense + stats.InnerDefense + stats.Speed * 2 + stats.MaxHp / 5;
        }

        private int DirectorySortKey(StoryCharacter person, int mode)
        {
            var lines = DirectorySkillLines(person) ?? Array.Empty<SkillLine>();
            switch (mode)
            {
                case 0:
                    return SectOrder(person, 0);
                case 1:
                    return -(int)((person.title ?? person.faction ?? "").FirstOrDefault());
                case 2:
                    return Math.Max(lines.Where(l => l != null && RankSystem.IsCombat(l.id))
                        .Select(l => RankSystem.Index(l.rank)).DefaultIfEmpty(-1).Max(), RankSystem.Order(person.rank));
                case 3:
                    return DirectoryPower(person);
                case 11:
                    if (person.id == HeroCharacterId) return 100;
                    var disciple = state.Disciples.FirstOrDefault(d => d.id == person.id);
                    return disciple != null ? disciple.loyalty : state.CharacterRelation(person.id);
                case 12:
                    return lines.Where(l => l != null && !RankSystem.IsCombat(l.id))
                        .Select(l => RankSystem.Index(l.rank)).DefaultIfEmpty(-1).Max();
                case 13:
                    bool isMember = person.id == HeroCharacterId || state.Disciples.Any(d => d.id == person.id);
                    if (!isMember) return 0;
                    return AssignmentSystem.Remaining(state, person.id);
                default:
                    int attrIdx = mode - 4;
                    var attrs = DirectoryAttrs(person);
                    return attrIdx >= 0 && attrIdx < attrs.Length ? attrs[attrIdx] : 0;
            }
        }

        private int hierarchySectIndex;

        private void ShowHierarchyTreeView(string[] filters, int activeFilter, bool sectOnly,
            StoryCharacter[] allCharacters, MapFaction[] factions)
        {
            var views = new List<SectHierarchyView>();
            views.Add(BuildOwnSectHierarchy(allCharacters, activeFilter));
            if (!sectOnly)
            {
                foreach (var faction in factions.Where(f => f != null && state.IsFactionKnown(f.id)))
                    views.Add(BuildWorldFactionHierarchy(faction, allCharacters, activeFilter));
            }
            hierarchySectIndex = Mathf.Clamp(hierarchySectIndex, 0, Math.Max(0, views.Count - 1));
            ui.ShowHierarchyTree(filters, activeFilter, next => ShowCharacterDirectory(next, directoryFocus),
                views.ToArray(), hierarchySectIndex, nextSect =>
                {
                    hierarchySectIndex = nextSect;
                    ShowHierarchyTreeView(filters, activeFilter, sectOnly, allCharacters, factions);
                }, sectOnly ? "本門・階級樹" : "江湖各派・階級樹", () => sectRosterMode = false);
        }

        private SectHierarchyView BuildOwnSectHierarchy(StoryCharacter[] allCharacters, int returnFilter)
        {
            int scale = Mathf.Clamp(state.SectScale + 1, 1, 4);
            string[] scaleNames = { "草創山門（一級）", "小有規模（二級）", "一方大派（三級）", "名門正宗（四級）" };
            var view = new SectHierarchyView
            {
                sectId = "own",
                sectName = state.Data.Start.sectName,
                scaleLabel = scaleNames[scale - 1],
                subtitle = $"山門規模 {scale}／4　在冊門人 {state.Disciples.Count + 1} 人　（前代師長歸列隱居尊長，不佔現任編制）"
            };
            var tRetired = new HierarchyTier { rankTitle = "隱居尊長（雲遊／後山）", maxSeats = 2 };
            var tHead = new HierarchyTier { rankTitle = "現任掌門／代掌門", maxSeats = 1 };
            var tElder = new HierarchyTier { rankTitle = "軍師／長老", maxSeats = AssignmentSystem.SeatLimit(state, 4) };
            var tHall = new HierarchyTier { rankTitle = "核心親傳／堂主", maxSeats = AssignmentSystem.SeatLimit(state, 3) };
            var tInner = new HierarchyTier { rankTitle = "內門弟子（各房執事）", maxSeats = AssignmentSystem.SeatLimit(state, 2) };
            var tOuter = new HierarchyTier { rankTitle = "外門弟子", maxSeats = AssignmentSystem.SeatLimit(state, 1) };

            var tNovice = new HierarchyTier { rankTitle = "記名弟子", maxSeats = -1 };

            void AddNode(HierarchyTier tier, StoryCharacter person, bool canManageRank = false)
            {
                void Back() => ShowCharacterDirectory(returnFilter, person.id);
                Action inspect = canManageRank
                    ? () => ShowHierarchyRankActions(person, Back)
                    : () => ShowCharacterDetail(person, Back);
                var member = state.Disciples.FirstOrDefault(d => d.id == person.id);
                string roleLabel = member != null ? GameState.DisplayTitle(state, member) : person.title;
                tier.members.Add((person.id, person.name, roleLabel, person.portrait ?? person.id, person.gender,
                    person.rank ?? "", inspect));
            }

            foreach (var p in allCharacters.Where(OwnPerson))
            {
                if (p.id is "master" or "uncle_schemer") AddNode(tRetired, p);
                else if (p.id == HeroCharacterId) AddNode(tHead, p);
                else if (state.Disciples.Any(d => d.id == p.id))
                    AddNode(AssignmentSystem.Grade(state, p.id) switch
                    {
                        4 => tElder,
                        3 => tHall,
                        2 => tInner,
                        1 => tOuter,
                        _ => tNovice
                    }, p, canManageRank: true);
            }
            view.tiers.AddRange(new[] { tRetired, tHead, tElder, tHall, tInner, tOuter, tNovice });
            return view;
        }

        private void ShowHierarchyRankActions(StoryCharacter person, Action back, string result = null)
        {
            string id = person.id;
            int grade = AssignmentSystem.Grade(state, id);
            bool novice = grade == 0;
            string block = novice
                ? AssignmentSystem.ElevationCapacityBlock(state) ??
                    (AssignmentSystem.ElevationCandidates(state).Any(entry => entry.Member.id == id)
                        ? null : "此人目前不符合拔擢條件")
                : AssignmentSystem.PromotionBlock(state, id);
            string action = novice ? "拔擢記名" : "升階";
            var rank = AssignmentSystem.RankOf(state, id);
            var lines = new List<string> { $"現任位階：{rank.Name}", SectUI.RankBenefits(rank) };
            if (result != null && result != block) lines.Add(result);
            if (block != null) lines.Add($"目前無法{action}：{block}。");

            var buttons = new List<(string, Action)>
            {
                ("返回階級樹", back),
                ("人物檔", () => ShowCharacterDetail(person, () => ShowHierarchyRankActions(person, back)))
            };
            if (block == null)
            {
                string next = AssignmentSystem.Ladder[grade + 1].Name;
                lines.Add($"確認將{person.name}升為{next}？");
                buttons.Add(($"確認{action}", () =>
                {
                    if (novice)
                    {
                        var failure = AssignmentSystem.TryElevate(state, id);
                        if (failure != null)
                        {
                            ShowHierarchyRankActions(person, back, failure);
                            return;
                        }
                    }
                    else
                    {
                        if (!AssignmentSystem.CanPromote(state, id))
                        {
                            ShowHierarchyRankActions(person, back);
                            return;
                        }
                        AssignmentSystem.Promote(state, id);
                    }
                    back();
                }));
            }
            ui.ShowCreation(person.name, lines.ToArray(), buttons.ToArray(), null);
        }

        private SectHierarchyView BuildWorldFactionHierarchy(MapFaction faction, StoryCharacter[] allCharacters, int returnFilter)
        {
            int tierLevel = faction.Court ? 4 : faction.disciples >= 300 || faction.reputation >= 80 ? 3
                : faction.disciples >= 120 || faction.reputation >= 45 ? 2 : 1;
            string scaleName = tierLevel switch
            {
                4 => "朝廷重鎮（四級）",
                3 => "名門大派（三級）",
                2 => "一方中派（二級）",
                _ => "江湖小派（一級）"
            };
            bool buddhist = faction.id == "shaolin" || (faction.name?.Contains("寺") ?? false);
            bool taoist = faction.id == "zhongnan" || (faction.name?.Contains("觀") ?? false) || (faction.name?.Contains("道") ?? false);
            string[] titles = faction.Court
                ? new[] { "主官／節度使", "副使／參軍", "校尉／判官", "精銳衛士" }
                : buddhist ? new[] { "方丈住持", "首座長老", "各院院主", "內院僧眾", "俗家弟子" }
                : taoist ? new[] { "觀主真人", "長老", "執事道長", "入室弟子", "外門道童" }
                : new[] { "掌門", "長老／護法", "堂主／執事", "內門弟子", "外門弟子" };

            var seatCounts = tierLevel switch
            {
                4 => new[] { 1, 4, 6, 12, 20 },
                3 => new[] { 1, 4, 6, 10, 16 },
                2 => new[] { 1, 2, 3, 6, 10 },
                _ => new[] { 1, 1, 2, 4, 6 }
            };
            var view = new SectHierarchyView
            {
                sectId = faction.id,
                sectName = faction.Label,
                scaleLabel = scaleName,
                subtitle = $"{WorldMapScreen.KindName(faction)}・門人約 {faction.disciples:N0}・聲望 {faction.reputation}・與本門關係：{faction.RelationWith(state.RelationShift(faction.id))}"
            };

            var leader = FactionLeader(faction);
            var factionChars = allCharacters.Where(p => p.id != leader.id && FactionOf(p, new[] { faction }) != null).ToList();
            for (int i = 0; i < titles.Length; i++)
            {
                int est = i == 0 ? 1 : Math.Max(seatCounts[i], Mathf.RoundToInt(faction.disciples * (i == 1 ? 0.03f : i == 2 ? 0.08f : i == 3 ? 0.28f : 0.60f)));
                var tier = new HierarchyTier { rankTitle = titles[i], maxSeats = seatCounts[i], estimatedTotal = i == 0 ? 0 : est };
                if (i == 0)
                {
                    var p = leader;
                    tier.members.Add((p.id, p.name, p.title ?? titles[0], p.portrait ?? p.id, p.gender, p.rank ?? faction.leaderRank ?? "",
                        () => ShowCharacterDetail(p, () => ShowCharacterDirectory(returnFilter, p.id))));
                }
                else if (i == 1 && factionChars.Count > 0)
                {
                    foreach (var p in factionChars.Take(seatCounts[i]))
                    {
                        var person = p;
                        tier.members.Add((person.id, person.name, person.title ?? titles[1], person.portrait ?? person.id, person.gender, person.rank ?? "",
                            () => ShowCharacterDetail(person, () => ShowCharacterDirectory(returnFilter, person.id))));
                    }
                }
                view.tiers.Add(tier);
            }
            return view;
        }

        private static MapFaction FactionOf(StoryCharacter person, IEnumerable<MapFaction> factions) =>
            factions.FirstOrDefault(entry => entry.id == person.faction || entry.name == person.faction ||
                entry.PortraitId == person.id);

        private bool IsSectPerson(StoryCharacter person) =>
            person.id is "master" or "uncle_schemer" || person.faction == state.Data.Start.sectName;

        private bool IsHostile(StoryCharacter person, MapFaction faction) =>
            person.id is "elder_villain" or "warlord" or "rival_head" or "official" ||
            faction?.StanceWith(state.RelationShift(faction.id)) == "hostile";

        private int PersonKind(StoryCharacter person, MapFaction faction) =>
            person.id == HeroCharacterId ? 3 : IsSectPerson(person) || person.id == state.FriendId ? 0 : IsHostile(person, faction) ? 1 : 2;

        /// <summary>Collects the right-hand dossier for the selected character, including its context actions.</summary>
        private SkillLine[] DirectorySkillLines(StoryCharacter person) =>
            state.Disciples.FirstOrDefault(member => member.id == person.id)?.lines ?? person.lines;

        private CharacterDossier BuildDossier(StoryCharacter person, IEnumerable<MapFaction> factions, int filter)
        {
            var faction = FactionOf(person, factions);
            int kind = PersonKind(person, faction);
            var disciple = state.Disciples.FirstOrDefault(entry => entry.id == person.id);
            bool sect = IsSectPerson(person);
            bool hero = person.id == HeroCharacterId;
            bool friendOfHero = person.id == state.FriendId;
            string stance = hero ? "代掌門" : sect ? "本門" : friendOfHero ? QuestBoardData.Data.advisorTitle :
                faction != null ? faction.RelationWith(state.RelationShift(faction.id)) : kind == 1 ? "敵對" : "江湖散人";
            // v1126 #18: every known line is listed (hero and friend the same way as any disciple).
            var lines = (DirectorySkillLines(person) ?? Array.Empty<SkillLine>()).Where(line => line != null && !string.IsNullOrEmpty(line.id)
                    && RankSystem.IsCombat(line.id) && RankSystem.Index(line.rank) >= 0)
                .OrderByDescending(line => RankSystem.Index(line.rank))
                .Select(line => (RankSystem.Categories.FirstOrDefault(category => category.id == line.id)?.name ?? line.id) +
                    " " + RankSystem.FormatKnown(line.rank, line.cap));
            var artIds = (hero ? state.ProtagonistArts.Select(art => art.id)
                : disciple != null ? state.ArtsOf(disciple).Select(art => art.id)
                : person.signatureSkills ?? Array.Empty<string>()).ToArray();
            string tiers = string.Join("　", lines);
            string life = LifeSkillSummary(DirectorySkillLines(person), int.MaxValue);
            string arts = (string.IsNullOrEmpty(tiers) ? "" : "武學　" + tiers + "\n") + "生活　" + life;
            string biography = string.Join("\n", new[]
            {
                string.IsNullOrWhiteSpace(person.personality) ? null : "性情　" + person.personality,
                person.background ?? person.desc
            }.Where(text => !string.IsNullOrWhiteSpace(text)));
            int relation = state.CharacterRelation(person.id);
            string bond = string.Join("\n", new[]
            {
                SectBond(person),
                string.IsNullOrWhiteSpace(person.relation) ? null : FormatQuestText(person.relation),
                faction == null ? null : faction.Label + "與本門：" + faction.RelationWith(state.RelationShift(faction.id)),
                relation == 0 ? null : $"好感 {relation:+0;-0}"
            }.Where(text => !string.IsNullOrWhiteSpace(text)));

            Action back = () => ShowCharacterDirectory(filter, person.id);
            var actions = new List<(string, Action)>();
            if (hero)
            {
                actions.Add(("「主角管理・換裝修練」›", () => { ui.CloseModal(force: true); ShowProtagonist(); }));
            }
            else if (sect || person.id == state.FriendId)
            {
                // v1125 #17: people away from the mountain cannot be talked to or taught; the button says why.
                string away = AbsenceReason(person.id);
                bool friend = person.id == state.FriendId;
                Action talk = away != null ? null : disciple != null ? () => { ui.CloseModal(force: true); Speak(disciple); }
                    : friend ? () => { ui.CloseModal(force: true); TalkWithFriend(person); } : (Action)(() => ShowCharacterDetail(person, back));
                if (disciple != null)
                {
                    actions.Add((away != null ? $"「人物管理」{away}" : "「人物管理・換裝修練」›",
                        away == null ? () => { ui.CloseModal(force: true); ShowDisciple(disciple); } : null));
                }
                actions.Add((away != null ? $"「門中問敘」{away}" : "「門中問敘」", talk));
            }
            else
            {
                bool seat = faction != null && state.IsFactionKnown(faction.id) && !string.IsNullOrEmpty(faction.seat);
                actions.Add(("「查看據點」", seat ? () =>
                {
                    ui.CloseModal(force: true);
                    OpenWorldMap();
                    map.FocusFaction(faction);
                } : null));
            }
            actions.Add(("「列傳詳情」", () => ShowCharacterDetail(person, back)));
            return new CharacterDossier
            {
                person = person, faction = friendOfHero ? GuestLabel : sect || hero ? state.Data.Start.sectName : faction?.Label ?? person.faction, stance = stance, kind = kind,
                talents = TalentSummary(state.TalentsOf(hero ? GameState.HeroId : person.id)),
                talentIds = state.TalentsOf(hero ? GameState.HeroId : person.id),
                lines = DirectorySkillLines(person),
                skillLevels = hero ? state.Protagonist.skillLevels : disciple?.skillLevels,
                artIds = artIds, artState = hero || disciple != null ? state : null,
                relation = relation,
                attrs = hero ? state.HeroAttributes : disciple != null ? state.DiscipleAttributes(disciple) : (person.attrs ?? EstimateAttributes(person)),
                estimated = !hero && disciple == null && person.attrs == null, arts = arts, biography = biography,
                study = hero || disciple != null ? state.StudyLabel(person.id) : null,
                bond = bond, actions = actions.ToArray()
            };
        }

        /// <summary>Rumoured attributes for story characters without authored ones, scaled by martial tier.</summary>
        private static int[] EstimateAttributes(StoryCharacter person)
        {
            int tier = Math.Max(0, RankSystem.Index(person.rank));
            int seed = 17;
            foreach (char ch in person.id ?? "") seed = unchecked(seed * 31 + ch);
            var values = new int[AttributeSystem.Count];
            for (int index = 0; index < values.Length; index++)
            {
                int jitter = Math.Abs((seed >> (index * 3)) % 7) - 3;
                values[index] = Mathf.Clamp(8 + tier + jitter + (index == 0 || index == 3 ? tier / 2 : 0),
                    AttributeSystem.Min, AttributeSystem.Max);
            }
            return values;
        }

        private void ShowCharacterDetail(StoryCharacter person, Action back)
        {
            var faction = WorldMapData.Load().Factions.FirstOrDefault(entry =>
                entry.id == person.faction || entry.PortraitId == person.id);
            var quests = state.Questlines.Where(line => line.id == person.questline ||
                state.CharacterId(line.character) == person.id).ToArray();
            string factionName = person.id == state.FriendId ? GuestLabel : IsSectPerson(person) || person.id == HeroCharacterId
                ? state.Data.Start.sectName : faction?.Label ?? person.faction; // v1126 #16
            string combatName = faction?.PortraitId == person.id ? faction.leader
                : faction?.notables?.Any(n => n?.name == person.name) == true ? person.name : null;
            ui.ShowCharacterProfile(WithLiveMartial(person, faction, combatName), factionName, state.CharacterRelation(person.id),
                quests, state.QuestStatus, back);
        }

        private void PlayQuest(Questline line, QuestBeat beat, bool preferExpression = false, bool choicesOnly = false)
        {
            var scene = beat.scene.Where(part => !string.IsNullOrWhiteSpace(part?.text)).ToArray();
            var choices = (beat.choices ?? Array.Empty<QuestChoice>()).Where(choice =>
                !string.IsNullOrWhiteSpace(choice?.text)).ToArray();
            string art = null;
            int index = preferExpression ? Array.FindIndex(scene,
                part => part.portrait?.Contains("__") == true) : 0;
            if (index < 0) index = 0;
            for (int prior = 0; prior < index; prior++)
                if (!string.IsNullOrEmpty(scene[prior].image)) art = scene[prior].image;
            if (choicesOnly) ShowChoices();
            else ShowNext();

            void ShowNext()
            {
                if (index == scene.Length) { ShowChoices(); return; }
                var part = scene[index++];
                if (!string.IsNullOrEmpty(part.image)) art = part.image;
                var hero = state.Protagonist;
                if (art == "cg_friend_vow")
                    art = PortraitService.FriendVowArt(state.FriendId, hero.portrait ?? hero.lookId);
                string portrait = part.portrait == "hero" ? hero.portrait ?? hero.lookId :
                    PortraitService.StoryId(part.portrait, state.FriendId == "friend_m" ? "男" : "女");
                string speakerId = state.Disciples.FirstOrDefault(c =>
                    c.id == part.portrait?.Split(new[] { "__" }, StringSplitOptions.None)[0] || c.name == part.speaker)?.id;
                string speech = CastDialogue.CharacterSpeech(state, speakerId, FormatQuestText(part.text));
                ui.ShowStoryBeat(FormatQuestText(part.speaker), speech, art, portrait,
                    part.portrait != "hero", ShowNext, ShowChoices, "前往抉擇", part.text, hero.gender == "女",
                    speakerOnRight: !string.IsNullOrEmpty(portrait) && part.portrait is not ("hero" or "master")
                        && !portrait.StartsWith("friend_", StringComparison.Ordinal)
                        && !state.Disciples.Any(member => member.id == part.portrait || member.portrait == portrait));
            }

            void ShowChoices()
            {
                ui.ShowCreation(beat.title ?? line.title ?? "人物逸事", new[] { FormatQuestText(beat.summary) },
                    null, null, choices.Length == 0 ? () => Complete(null) : null);
                foreach (var choice in choices)
                    ui.CreationChoice(FormatQuestText(choice.text), "", null, () => Complete(choice), effect: EffectText.Choice(choice, line, state));
            }

            void Complete(QuestChoice choice)
            {
                var roster = state.Disciples.ToArray();
                state.CompleteQuest(line, beat, choice);
                foreach (var disciple in state.Disciples.Except(roster))
                    world.SpawnDisciple(disciple);
                foreach (var disciple in roster.Except(state.Disciples))
                    world.RemoveDisciple(disciple);
                ui.CloseModal(force: true);
                ui.Refresh(state);
                ShowCommands();
                if (!capturing && !state.Save()) ui.Message("自動存檔失敗。");
            }
        }

        private string FormatQuestText(string text)
        {
            var hero = state.Protagonist;
            var friend = StoryCharacters.FirstOrDefault(person => person.id == state.FriendId);
            return (text ?? "").Replace("{title}", UiKit.HeroTitle(hero)).Replace("{name}", hero.name)
                .Replace("{sect}", state.Data.Start.sectName).Replace("{friend}", friend?.name ?? "故友")
                .Replace("{he}", "他") /* v1126b: 唐人「他」不分男女，指主角一律用「他」 */.Replace("{guestSect}", GuestSect);
        }
    }
}
