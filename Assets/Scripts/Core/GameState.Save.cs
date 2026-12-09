using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    internal sealed class SaveSlotInfo
    {
        public int slot;
        public bool exists;
        public string label, heroName, dateText, savedAt;
        public int silver, food, disciples;
    }

    public sealed partial class GameState
    {
        private const int SaveVersion = 1;
        internal const int ManualSaveSlots = 5;
        private static string SavePath => SlotPath(0);

        internal static string SlotPath(int slot) =>
            Path.Combine(Application.persistentDataPath, slot <= 0 ? "save_auto.json" : $"save_slot{slot}.json");

        internal static string SlotLabel(int slot) => slot switch
        {
            0 => "自動存檔",
            1 => "存檔一",
            2 => "存檔二",
            3 => "存檔三",
            4 => "存檔四",
            5 => "存檔五",
            _ => $"存檔 {slot}"
        };

        [Serializable]
        private sealed class SaveData
        {
            public int version, year, month, silver, food, reputation, actionPoints;
            public bool hasFameAxes;
            public int goodFame, evilFame, neutralFame;
            public string[] buildings;
            public DiscipleData[] disciples, sandboxRoster;
            public ProtagonistData protagonist;
            public StoryProgress story;
        }

        public static bool HasSave => Enumerable.Range(0, ManualSaveSlots + 1).Any(s => File.Exists(SlotPath(s)));

        public bool Save() => SaveToSlot(0);

        internal bool SaveToSlot(int slot) => Save(SlotPath(slot));

        internal static bool DeleteSlot(int slot)
        {
            try
            {
                string path = SlotPath(slot);
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[SaveDelete] {error.Message}");
                return false;
            }
        }

        internal static SaveSlotInfo ReadSlotInfo(int slot)
        {
            var info = new SaveSlotInfo { slot = slot, label = SlotLabel(slot) };
            string path = SlotPath(slot);
            if (!File.Exists(path)) return info;
            try
            {
                var snap = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (snap == null || snap.version != SaveVersion) return info;
                info.exists = true;
                info.heroName = snap.protagonist?.name ?? "無名掌門";
                int xun = snap.story != null ? Mathf.Clamp(ValueOf(snap.story.flags, "xun_index"), 0, 2) : 0;
                string xunName = xun == 0 ? "上旬" : xun == 1 ? "中旬" : "下旬";
                info.dateText = $"開元{Numeral(snap.year)}年 {MonthName(snap.month)}{xunName}";
                info.silver = snap.silver;
                info.food = snap.food;
                info.disciples = snap.disciples?.Length ?? 0;
                info.savedAt = File.GetLastWriteTime(path).ToString("yyyy/MM/dd HH:mm");
            }
            catch
            {
                info.exists = false;
            }
            return info;
        }

        private static string MonthName(int m) => m switch
        {
            1 => "正月", 2 => "二月", 3 => "三月", 4 => "四月", 5 => "五月", 6 => "六月",
            7 => "七月", 8 => "八月", 9 => "九月", 10 => "十月", 11 => "十一月", _ => "臘月"
        };

        private static string Numeral(int n) => n <= 1 ? "元" : n.ToString();

        internal bool Save(string path)
        {
            try
            {
                _ = HeroTalentCap;
                EnsureSandboxWorld();
                Story.martialProgressScalePb = MartialProgressMax;
                var snapshot = new SaveData
                {
                    version = SaveVersion, year = Year, month = Month, silver = Silver, food = Food,
                    reputation = Reputation, actionPoints = ActionPoints, hasFameAxes = true,
                    goodFame = GoodFame, evilFame = EvilFame, neutralFame = NeutralFame,
                    buildings = Buildings.Select(building => building?.id ?? "").ToArray(),
                    disciples = Disciples.ToArray(), sandboxRoster = sandboxFighters.Values.ToArray(), protagonist = Protagonist, story = Story
                };
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(snapshot, true));
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Save] {error.Message}");
                return false;
            }
        }

        private void RestoreAdviserIdentity()
        {
            if (!Story.sameGenderChildhoodFriend) return;
            string oldId = FriendId == "friend_m" ? "friend_f" : "friend_m";
            RemapRelation(ref Story.characterRelations);
            RemapRelation(ref Story.relations);
            Story.assignments ??= Array.Empty<AssignmentRecord>();
            var assignment = Story.assignments.FirstOrDefault(entry => entry?.id == oldId);
            if (assignment != null)
            {
                Story.assignments = Story.assignments.Where(entry => entry?.id != FriendId).ToArray();
                assignment.id = FriendId;
            }
            if (Story.delegateId == oldId) Story.delegateId = FriendId;

            void RemapRelation(ref StoryValue[] values)
            {
                var previous = values.FirstOrDefault(entry => entry?.id == oldId);
                if (previous == null) return;
                values = values.Where(entry => entry?.id != FriendId).ToArray();
                previous.id = FriendId;
            }

            Story.sameGenderChildhoodFriend = false;
        }

        public static GameState LoadSave(GameData data)
        {
            string latest = Enumerable.Range(0, ManualSaveSlots + 1)
                .Select(SlotPath)
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
            return string.IsNullOrEmpty(latest) ? null : LoadSave(data, latest);
        }

        internal static GameState LoadFromSlot(GameData data, int slot) => LoadSave(data, SlotPath(slot));

        internal static GameState LoadSave(GameData data, string path)
        {
            try
            {
                var snapshot = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (snapshot == null || snapshot.version != SaveVersion || snapshot.year < 1 ||
                    snapshot.month < 1 || snapshot.month > 12 || snapshot.buildings == null ||
                    snapshot.disciples == null || snapshot.disciples.Any(d => d == null || string.IsNullOrEmpty(d.id)))
                    throw new InvalidDataException("Unsupported or incomplete save.");

                var state = new GameState(data)
                {
                    Year = snapshot.year, Month = snapshot.month, Silver = snapshot.silver, Food = snapshot.food,
                    GoodFame = snapshot.hasFameAxes ? snapshot.goodFame : 0,
                    EvilFame = snapshot.hasFameAxes ? snapshot.evilFame : 0,
                    NeutralFame = snapshot.hasFameAxes ? snapshot.neutralFame : snapshot.reputation
                };
                if (snapshot.protagonist != null)
                {
                    // Tolerate saves with missing/partial fields: JsonUtility leaves absent arrays empty.
                    var hero = snapshot.protagonist;
                    hero.lines = hero.lines == null || hero.lines.Length == 0 ? state.Protagonist.lines
                        : RankSystem.Seed(hero.lines, null, null, RankSystem.BaseCap, RankSystem.BaseRank);
                    var attrs = hero.attrs ?? Array.Empty<int>();
                    hero.attrs = AttributeSystem.Normalize(attrs);
                    if (hero.attributeBonuses?.Length != AttributeSystem.Count)
                    {
                        var previous = hero.attributeBonuses ?? Array.Empty<int>();
                        hero.attributeBonuses = new int[AttributeSystem.Count];
                        for (int i = 0; i < AttributeSystem.Count; i++)
                        {
                            int basis = AttributeSystem.Allocated(hero.attrs[i]);
                            hero.attributeBonuses[i] = previous.ElementAtOrDefault(i) + hero.attrs[i] - basis;
                            hero.attrs[i] = basis;
                        }
                    }
                    hero.talents ??= Array.Empty<string>();
                    hero.skills ??= Array.Empty<string>();
                    hero.breakthroughs ??= Array.Empty<string>();
                    hero.gear ??= Array.Empty<GearItem>();
                    state.Protagonist = hero;
                }
                foreach (var fighter in snapshot.sandboxRoster ?? Array.Empty<DiscipleData>())
                {
                    if (string.IsNullOrEmpty(fighter?.id)) continue;
                    if (fighter.lines is { Length: > 0 } && !fighter.lines.Any(line => line?.id == "music"))
                        fighter.lines = RankSystem.Seed(fighter.lines, null, null, RankSystem.BaseCap, RankSystem.BaseRank);
                    state.sandboxFighters[fighter.id] = fighter;
                }
                state.EnsureSandboxWorld();
                state.Story = snapshot.story ?? new StoryProgress();
                // JsonUtility can materialize absent inline objects with empty faction ids.
                if (string.IsNullOrEmpty(state.Story.sectRaid?.faction)) state.Story.sectRaid = null;
                state.MarkRaidWarned(state.Story.sectRaid); // v1129 T44: pre-T44 detected raids are warned from the load date
                if (state.Story.factionCampaign is { } campaign && string.IsNullOrEmpty(campaign.envoy?.faction))
                    campaign.envoy = null;
                state.Story.fieldDispatches ??= Array.Empty<FieldDispatch>();
                state.Story.manualTraining ??= Array.Empty<ManualPractice>();
                state.Story.knownFactions ??= Array.Empty<string>();
                state.Story.buildingLevels ??= Array.Empty<StoryValue>();
                state.Story.relations ??= Array.Empty<StoryValue>();
                state.Story.flags ??= Array.Empty<StoryValue>();
                // Road scenes live in UI callbacks, so only legacy story flags need a save migration.
                var legacyStall = state.Story.flags.FirstOrDefault(flag => flag?.id == T48ManualSources.LegacyBookstallId);
                if (legacyStall != null)
                {
                    string stallId = T48ManualSources.MigrateRoadId(legacyStall.id);
                    if (state.Story.flags.Any(flag => flag?.id == stallId))
                        state.Story.flags = state.Story.flags.Where(flag => flag != legacyStall).ToArray();
                    else
                        legacyStall.id = stallId;
                }
                state.Story.characterRelations ??= Array.Empty<StoryValue>();
                state.Story.questProgress ??= Array.Empty<QuestProgress>();
                state.Story.queuedQuests ??= Array.Empty<QueuedQuest>();
                state.Story.armoury ??= Array.Empty<GearItem>();
                state.RegisterHomeTerritory();
                state.Story.arrivedMapParty ??= Array.Empty<string>();
                state.Story.ties ??= Array.Empty<DiploTie>();
                for (int index = 0; index < state.Buildings.Length; index++)
                {
                    string id = index < snapshot.buildings.Length ? snapshot.buildings[index] : "";
                    state.Buildings[index] = data.Buildings.FirstOrDefault(building => building.id == id);
                }
                // v1129 seamless save migration: swap legacy central 祖師殿 ("hall") to 議事堂 ("council") if no council exists,
                // and grant starter materials once for pre-materials saves so existing saves remain 100% playable.
                if (state.Buildings.Length > 1 && state.Buildings[1]?.id == "hall" && !state.Buildings.Any(b => b?.id == "council"))
                    state.Buildings[1] = data.Buildings.FirstOrDefault(b => b.id == "council") ?? state.Buildings[1];
                if (state.Story.materials <= 0 && state.RouteFlag("materials_init") == 0)
                {
                    state.Story.materials = data.Start.materials > 0 ? data.Start.materials : 24;
                    SetValue(ref state.Story.flags, "materials_init", 1, false);
                }
                state.RestoreAdviserIdentity();
                state.Disciples.Clear();
                state.Disciples.AddRange(snapshot.disciples.Select(CloneDisciple));
                state.LoadPersonLocations();
                state.NormalizeFactionSuccessions();
                state.RecordOwnedMythicGear();
                bool migratePortraits = state.Story.usedPortraits?.Length > 0 != true;
                state.Story.usedPortraits ??= Array.Empty<StoryValue>();
                foreach (var disciple in state.Disciples)
                {
                    if (string.IsNullOrWhiteSpace(disciple.title) ||
                        disciple.title is "雜役" or "雜役弟子" or "入門弟子" or "記名弟子")
                        disciple.title = AutoTitle(disciple);
                    // Named disciples always resync to their own portrait, overriding stale ids from old saves.
                    if (state.IsNamedDisciple(disciple.id) && PortraitService.FindPortrait(disciple.id) != null)
                        disciple.portrait = disciple.id;
                    if (migratePortraits) PortraitPool.Track(state.Story, disciple.portrait);
                    state.EnsurePortrait(disciple);
                }
                if (state.Protagonist.title == "代掌門") state.WelcomeAdviser(false);
                if (ValueOf(state.Story.flags, "henan_registered") > 0 && state.Story.monthlyFood == 0)
                    state.Story.monthlyFood = 12;
                state.MigrateMartialProgress();
                state.MigrateT42Arts(); // v1129 T42: old saves that already earned faction 鎮派絕學
                state.MigrateT50bTreasureManuals();
                state.MigrateHeroTalentEffects();
                state.MigrateDiscipleAttributes();
                state.EnsureAllSkillLevels();
                state.SyncProductionMastery(HeroId);
                foreach (var disciple in state.Disciples) state.SyncProductionMastery(disciple.id);
                _ = state.HeroTalentCap;
                state.ActionPoints = Mathf.Clamp(snapshot.actionPoints, 0, state.ApMax);
                if (state.sandboxFightersAdded) state.Save(path);
                return state;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Load] {error.Message}");
                return null;
            }
        }

        private void MigrateDiscipleAttributes()
        {
            if (ValueOf(Story.flags, "attr_rebalance_v1148") > 0) return;
            SetValue(ref Story.flags, "attr_rebalance_v1148", 1, false);
            var charCatalog = M2Data.Load<CharacterCatalog>("characters");
            var specials = M2Data.Load<RecruitCatalog>("recruit")?.specials;

            foreach (var d in Disciples)
            {
                if (d == null) continue;
                bool isFlat = d.attrs == null || d.attrs.Length < AttributeSystem.Count ||
                    d.attrs.All(v => v >= 10 && v <= 12);

                if (d.id is "friend_m" or "friend_f")
                {
                    var person = charCatalog?.storyCharacters?.FirstOrDefault(p => p?.id == d.id);
                    if (person?.attrs?.Length >= AttributeSystem.Count && isFlat)
                        d.attrs = (int[])person.attrs.Clone();
                    continue;
                }

                var seed = Data?.Disciples?.FirstOrDefault(s => s?.id == d.id);
                if (seed?.attrs?.Length >= AttributeSystem.Count && isFlat)
                {
                    d.attrs = (int[])seed.attrs.Clone();
                    continue;
                }

                var spec = specials?.FirstOrDefault(s => s?.id == d.id);
                if (spec != null)
                {
                    if (spec.attrs?.Length >= AttributeSystem.Count && (d.attrs == null || d.attrs.Sum() < 82))
                        d.attrs = (int[])spec.attrs.Clone();
                    if (spec.talents?.Length > 0)
                        d.talents = (d.talents ?? Array.Empty<string>()).Concat(spec.talents).Distinct().ToArray();
                }
            }
        }
    }
}
