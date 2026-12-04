#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T40 audit: 3-point combat skills start at Lv 3 (commit 2), 青梅竹馬 starting 外功 (commit 3) and
    /// 內功 / 音律 / 內傷 differentiation (commit 4). The 斷崖古洞 pool lives in <see cref="PartyRewardAuditV1129"/>.
    /// </summary>
    public static class T40AuditV1129
    {
        public static void Run()
        {
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(1129);
                var data = GameData.Load();
                SkillStart(data);
                Debug.Log("T40 PASS");
            }
            catch (Exception error)
            {
                Debug.LogError($"T40 FAIL: {error.Message}");
                throw;
            }
            finally
            {
                UnityEngine.Random.state = random;
            }
        }

        private static void SkillStart(GameData data)
        {
            var hangu = SkillMastery.Find("hangu_ziqi");
            var xiaoshan = SkillMastery.Find("xiaoshan13");
            var huxuan = SkillMastery.Find("huxuan_dao");
            var onePoint = SkillMastery.Skills.Values.First(option => option.cost == 1 && RankSystem.IsCombat(option.category));
            Check(hangu != null && hangu.cost == 3 && hangu.category == "sword" && xiaoshan?.cost == 2 && huxuan?.cost == 3,
                "fixture skills exist");

            var combatHigh = SkillMastery.Skills.Values.Where(option => option.cost >= 3 && RankSystem.IsCombat(option.category)).ToArray();
            Check(combatHigh.Length >= 8 && combatHigh.All(option => RankSystem.IsHighTierSkill(option) &&
                !RankSystem.StartsMastered(option) && SkillMastery.StartingLevel(option) == SkillMastery.CreationStartLevel),
                "every 3-point combat skill starts at Lv 3");
            Check(SkillMastery.StartingLevel(xiaoshan) == 3 && SkillMastery.StartingLevel(onePoint) == 3,
                "1- and 2-point skills still start at Lv 3");
            var life = SkillMastery.Skills.Values.Where(option => option.cost >= 3 && !RankSystem.IsCombat(option.category)).ToArray();
            Check(life.Length > 0 && life.All(option => SkillMastery.StartingLevel(option) == SkillMastery.MaxLevel),
                "3-point life skills keep the old mastered start");

            var levels = SkillMastery.InitCreationLevels(new[] { hangu.id, xiaoshan.id, onePoint.id });
            Check(levels.Length == 3 && levels.All(entry => entry.level == 3 && !entry.mastered && entry.xp == 0) &&
                SkillMastery.LevelOf(null, hangu.id) == 3 && SkillMastery.LevelOf(Array.Empty<SkillProgress>(), hangu.id) == 3,
                "InitCreationLevels / LevelOf fallback give 函谷紫氣劍 Lv 3, not mastered");

            var state = new GameState(data);
            var lines = state.Protagonist.lines;
            var at3 = SkillMastery.Compute(lines, new[] { hangu.id }, null, levels);
            var at10 = SkillMastery.Compute(lines, new[] { hangu.id }, null,
                new[] { new SkillProgress { id = hangu.id, level = 10, mastered = true } });
            Check(at3.FlatAttack == 9 && at10.FlatAttack == 30, $"函谷紫氣劍 mastery flat 外功 Lv3 {at3.FlatAttack} vs Lv10 {at10.FlatAttack}");

            Check(NewGameFlow.CreationSkillEffects(new[] { hangu, xiaoshan, onePoint }).Length == 0 &&
                NewGameFlow.CreationSkillEffects(combatHigh).Length == 0, "3-point combat skills.json effects are not applied at start");
            Check(NewGameFlow.CreationSkillEffects(new[] { life[0] }).Length == (life[0].effects?.Length ?? 0),
                "3-point life skill still grants its effects at start");
            int[] before = state.Protagonist.attributeBonuses?.ToArray() ?? Array.Empty<int>();
            state.ApplyEffects(NewGameFlow.CreationSkillEffects(new[] { hangu, xiaoshan }));
            Check((state.Protagonist.attributeBonuses ?? Array.Empty<int>()).SequenceEqual(before),
                "creation with 函谷紫氣劍 leaves attributes untouched (悟性 +2・內息 +1 wait for Lv 10)");
            var mastery = new GameState(data);
            int wit = AttributeSystem.Index("wit");
            int witBefore = AssignmentSystem.Attribute(mastery, GameState.HeroId, "wit");
            mastery.ApplyEffects(hangu.effects);
            Check(AssignmentSystem.Attribute(mastery, GameState.HeroId, "wit") == witBefore + 2 && wit >= 0,
                "the same effects do raise 悟性 once unlocked at Lv 10");

            Check(!NewGameFlow.HighTierPickAllowed(huxuan, new[] { hangu, xiaoshan }) &&
                NewGameFlow.HighTierPickAllowed(hangu, new[] { xiaoshan, onePoint }) &&
                NewGameFlow.HighTierPickAllowed(xiaoshan, new[] { hangu }), "the unique 3-point pick limit still holds");

            var legacy = new GameState(data);
            legacy.Protagonist.skills = new[] { hangu.id, xiaoshan.id };
            legacy.Protagonist.skillLevels = new[]
            {
                new SkillProgress { id = hangu.id, level = 10, mastered = true },
                new SkillProgress { id = xiaoshan.id, level = 3 }
            };
            var loaded = JsonUtility.FromJson<ProtagonistData>(JsonUtility.ToJson(legacy.Protagonist));
            Check(SkillMastery.LevelOf(loaded.skillLevels, hangu.id) == 10 && loaded.skillLevels[0].mastered &&
                SkillMastery.Compute(loaded.lines, loaded.skills, null, loaded.skillLevels).FlatAttack == 30 + 2 * 3,
                "old saves keep a mastered Lv 10 3-point combat skill");
        }

        private static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Debug.Log($"T40 CHECK: {label}");
        }
    }
}
#endif
