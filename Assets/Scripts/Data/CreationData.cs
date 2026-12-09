using System;
using System.IO;
using UnityEngine;

namespace Wuxia
{
    [Serializable] public sealed class GameEffect
    {
        public string key, @ref;
        public float value;
        public bool heroOnly;
        // T50B fixed-realm manuals also go to saves that already cleared the site.
        public bool retroactiveManual;
    }

    [Serializable] public class CreationOption
    {
        public string id, name, desc, summary, image, rarity, category, grantsRank;
        public int cost, weight = 10, capBonus;
        public GameEffect[] effects, modifiers;
        public string exclusive, heroExclusive, heroSummary, legendClass, unlockRank, unlockSkill, unlockSource, unlockHint;
    }

    [Serializable] public sealed class CharacterLook
    {
        public string id, gender, label, desc, portrait, robeColor, sashColor, hairColor, hairStyle, role;
        public float skinTone = .5f, build = .5f;
        public int age;
        public string origin;
        public CharacterModelSpec model;
        public GameEffect[] effects;
    }

    [Serializable] public sealed class CharacterModelSpec
    {
        public string @base, hair, beard, robe, robe2, sash, style;
        internal bool HasOverrides => !string.IsNullOrEmpty(@base) || !string.IsNullOrEmpty(hair) ||
            !string.IsNullOrEmpty(beard) || !string.IsNullOrEmpty(robe) || !string.IsNullOrEmpty(robe2) ||
            !string.IsNullOrEmpty(sash) || !string.IsNullOrEmpty(style);
    }

    [Serializable] internal sealed class NameSuggestions { public string gender; public string[] names; }
    [Serializable] internal sealed class StoryCharacter
    {
        public string id, name, courtesy, title, role, gender, faction, portrait, rank, cap;
        public string personality, background, relation, questline, desc;
        public int age;
        public string[] expressions, signatureSkills;
        public CharacterModelSpec model;
        public SkillLine[] lines;
        public int[] attrs;
        /// <summary>v1129 T40: combat arts (martial_arts.json ids) the 青梅竹馬 starts with, each at SkillMastery.CreationStartLevel.</summary>
        public string[] startArts;
    }
    [Serializable] internal sealed class AttributeInfo { public string id, name, desc; }
    [Serializable] internal sealed class CharacterCatalog
    {
        public int attrBase = AttributeSystem.Base, attrMin = AttributeSystem.Min, attrMax = AttributeSystem.Max, attrPoints = 20;
        public AttributeInfo[] attributes;
        public CharacterLook[] protagonistLooks;
        public NameSuggestions[] nameSuggestions;
        public CreationOption[] backgrounds;
        public StoryCharacter[] storyCharacters;


    }

    [Serializable] internal sealed class TalentCatalog
    {
        public int budget = 25, maxPicks = 8, rerollFree;
        /// <summary>Explains how to improve potential during creation and play.</summary>
        public string ceilingNote;
        public CreationOption[] talents;
    }

    [Serializable] internal sealed class SkillCatalog { public int budget = 12; public CreationOption[] skills; public SkillCategory[] categories; }
    [Serializable] internal sealed class StoryBeat { public string speaker, portrait, image, text; }
    [Serializable] internal sealed class StoryResponse : CreationOption { public StoryBeat[] beats; }
    [Serializable] internal sealed class StoryDisaster : CreationOption
    {
        public StoryBeat[] beats;
        public string responsePrompt;
        /// <summary>v1124: 1 易 … 4 極難, authored in prologue.json and shown as a badge on the card.</summary>
        public int difficulty;
        public StoryResponse[] responses;
    }
    [Serializable] internal sealed class StoryLocation : CreationOption { public string node, region, resources, bonusText; }
    [Serializable] internal sealed class PrologueData
    {
        public StoryBeat[] openingBeats, closingBeats;
        /// <summary>v1124: 接任代掌門 (after the master vanishes) and the childhood friend's arrival as 軍師.</summary>
        public StoryBeat[] successionBeats, friendBeats;
        public string actingTitle = "代掌門";
        public string disasterPrompt, locationPrompt;
        public StoryDisaster[] disasters;
        public StoryLocation[] locations;
    }

    [Serializable] public sealed class ProtagonistData
    {
        public string name = "顧行舟", gender = "男", title = "三師兄", lookId = "hero_m1", backgroundId, portrait;
        public int age = 20;
        public int[] attrs = { 10, 10, 10, 10, 10, 10, 10 };
        public string[] talents = Array.Empty<string>(), skills = Array.Empty<string>();
        public bool noGraveInjury;
        public int[] attributeBonuses;
        public SkillLine[] lines;
        public int martialTraining, trainingMonths, lastTrainingMonth, injury;
        public string weapon;
        public string[] breakthroughs = Array.Empty<string>();
        /// <summary>v1124 C12: the chosen 主修 combat line; 「主修武學」 talents (ref "martial") land here.</summary>
        public string major = "sword";
        /// <summary>v1124 C13: per-line study speed in percent (id "" = every combat line).</summary>
        public StoryValue[] study = Array.Empty<StoryValue>();
        /// <summary>v1124 C14: martial arts learned after creation (秘笈、奇遇、秘境、師承), ids from martial_arts.json.</summary>
        public string[] arts = Array.Empty<string>();
        public CharacterLook look;
        /// <summary>v1129: per-skill 1–10 level progression; mastery rewards unlock at level 10.</summary>
        public SkillProgress[] skillLevels = Array.Empty<SkillProgress>();
        /// <summary>Worn gear, at most one item per slot (武器 護腕 飾品 冠帽 衣袍 履靴).</summary>
        public GearItem[] gear = Array.Empty<GearItem>();
    }

    [Serializable] public sealed class SkillProgress
    {
        public string id;
        public int level = 1;
        public float xp;
        public bool mastered;
    }

    /// <summary>A forged or looted piece of wuxia gear with flat combat bonuses (aligned to v1129 derived stats).</summary>
    [Serializable] public sealed class GearItem
    {
        public string slot, name, grade, weaponKind;
        public int attack, qiPower, outerDefense, innerDefense, speed, hp, qi, qiRegen;
        public string attribute;
        public int attributeBonus;
        public float dodge, hit, crit;
        internal int Power => attributeBonus * 8 + attack * 2 + qiPower * 2 + outerDefense * 2 + innerDefense * 2
            + speed * 2 + hp / 4 + qi / 4 + qiRegen * 8 + Mathf.RoundToInt((dodge + hit + crit) * 200);

        internal static string WeaponKindLabel(string kind) => kind switch
        {
            "sword" => "劍法",
            "blade" => "刀法",
            "polearm" => "槍棍",
            "fist" => "拳掌",
            "hidden" => "暗器",
            "music" => "音律",
            _ => null
        };

        internal static string InferWeaponKind(string weaponName)
        {
            if (string.IsNullOrEmpty(weaponName)) return "sword";
            if (weaponName.Contains("琴") || weaponName.Contains("笛") || weaponName.Contains("簫") || weaponName.Contains("琵琶") || weaponName.Contains("箏"))
                return "music";
            if (weaponName.Contains("刀") || weaponName.Contains("斬")) return "blade";
            if (weaponName.Contains("槍") || weaponName.Contains("棍") || weaponName.Contains("槊") || weaponName.Contains("戟") || weaponName.Contains("矛"))
                return "polearm";
            if (weaponName.Contains("拳") || weaponName.Contains("掌") || weaponName.Contains("指") || weaponName.Contains("爪") || weaponName.Contains("手套") || weaponName.Contains("鐵蓮"))
                return "fist";
            if (weaponName.Contains("針") || weaponName.Contains("鏢") || weaponName.Contains("翎") || weaponName.Contains("暗器") || weaponName.Contains("匣") || weaponName.Contains("蒺藜"))
                return "hidden";
            return "sword";
        }

        internal string EffectiveWeaponKind => slot != "武器" ? null
            : !string.IsNullOrEmpty(weaponKind) ? weaponKind : InferWeaponKind(name);

        internal string BaseStats
        {
            get
            {
                var parts = new System.Collections.Generic.List<string>();
                if (attributeBonus != 0) parts.Add(AttributeSystem.FormatBonus(attribute, attributeBonus));
                if (attack != 0) parts.Add($"外功 +{attack}");
                if (qiPower != 0) parts.Add($"內功 +{qiPower}");
                if (outerDefense != 0) parts.Add($"外防 +{outerDefense}");
                if (innerDefense != 0) parts.Add($"內防 +{innerDefense}");
                if (speed != 0) parts.Add($"先手 +{speed}");
                if (hp != 0) parts.Add($"氣血 +{hp}");
                if (qi != 0) parts.Add($"內力 +{qi}");
                if (qiRegen != 0) parts.Add($"回氣 +{qiRegen}");
                if (hit > 0) parts.Add($"命中 +{hit:P0}");
                if (dodge > 0) parts.Add($"閃避 +{dodge:P0}");
                if (crit > 0) parts.Add($"暴擊 +{crit:P0}");
                return string.Join("・", parts);
            }
        }

        internal string Stats
        {
            get
            {
                string b = BaseStats;
                if (EffectiveWeaponKind is string wk && WeaponKindLabel(wk) is string lbl)
                {
                    string aff = $"契合：{lbl}（{lbl}招式威力+15%・命中+5%｜輕功／內功百搭+8%）";
                    return string.IsNullOrEmpty(b) ? aff : $"{aff}・{b}";
                }
                return b;
            }
        }
    }

    [Serializable] public sealed class AssignmentRecord
    {
        public string id;
        public int rank, month, used, constructionUsed, contribution;
    }

    [Serializable] public sealed partial class StoryProgress
    {
        public bool sameGenderChildhoodFriend;
        public int monthlyFood, monthlySilver, monthlyTermsLeft;
        public ManualPractice[] manualTraining = Array.Empty<ManualPractice>();
        public SectRaid sectRaid;
        public FactionCampaign factionCampaign;
        public FieldDispatch[] fieldDispatches = Array.Empty<FieldDispatch>();
        public int raidResolvedMonth;
        public string patronFaction;
        public string disasterId, responseId, locationId, mapNode, delegateId, partyNode, customSectName;
        public string[] arrivedMapParty = Array.Empty<string>();
        public int arrivedMapMarchXun;
        public int day = 1;
        public int sectScale, materials;
        public AssignmentRecord[] assignments = Array.Empty<AssignmentRecord>();
        public string[] knownFactions = Array.Empty<string>();
        public StoryValue[] buildingLevels = Array.Empty<StoryValue>();
        public int apBonus, loyaltyBonus, recruitPoolSize, recruitCostPct, buildCostPct, trainBonusPct;
        public float insightChance;
        public StoryValue[] characterRelations = Array.Empty<StoryValue>();
        public QuestProgress[] questProgress = Array.Empty<QuestProgress>();
        public QueuedQuest[] queuedQuests = Array.Empty<QueuedQuest>();
        public int questMonth;
        public StoryValue[] usedPortraits = Array.Empty<StoryValue>();
        public StoryValue[] relations = Array.Empty<StoryValue>(), flags = Array.Empty<StoryValue>();
        /// <summary>M6: gear kept in the sect armoury, strongholds taken by the sect, and the next qi-yu boost.</summary>
        public GearItem[] armoury = Array.Empty<GearItem>();
        public string[] mythicGearSeen = Array.Empty<string>();
        public string[] heldNodes = Array.Empty<string>();
        public float rumorBonus;
        public int lodgeMonth, realmsCleared;
        /// <summary>M9: carried consumables & legacy items (id -> quantity).</summary>
        public StoryValue[] inventory = Array.Empty<StoryValue>();
        /// <summary>Diplomacy: ties per faction and the pending 外交急報 (event id + target faction).</summary>
        public DiploTie[] ties = Array.Empty<DiploTie>();
        public string diploEvent, diploEventTarget;
        /// <summary>v1126c PC3 #8: the chosen site's lasting monthly yield (prologue.json siteSilver / siteFood), paid every month.</summary>
        public int siteSilver, siteFood;
        /// <summary>v1126c PC3 #15: months closed since the founding (the first-months guide reads it).</summary>
        public int pcMonthsPlayed;
    }

    [Serializable] public sealed class ManualPractice { public string id; public float experience; }

    [Serializable] public sealed class StoryValue { public string id; public int value; }

    internal static class M2Data
    {
        internal static T Load<T>(string name) where T : class, new()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "Data", name + ".json");
            try
            {
                return File.Exists(path) ? JsonUtility.FromJson<T>(File.ReadAllText(path)) ?? new T() : new T();
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Data] {name}: {error.Message}");
                return new T();
            }
        }
    }
}
