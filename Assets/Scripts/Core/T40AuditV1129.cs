#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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
                FriendStart(data);
                InnerAndMusic(data);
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

        /// <summary>Typical build: 函谷紫氣劍 + 崤山十三劍 at Lv 3, the rest on life skills, 武力 15 balanced spend.</summary>
        internal static string TypicalHeroBuild;

        internal static DerivedStats TypicalHero(GameData data, bool recommendedLegacy = false)
        {
            var state = new GameState(data);
            var hero = state.Protagonist;
            var picks = new[] { SkillMastery.Find("hangu_ziqi"), SkillMastery.Find("xiaoshan13") }.ToList();
            int budget = (M2Data.Load<SkillCatalog>("skills")?.budget ?? 12) - picks.Sum(option => option.cost);
            foreach (var option in SkillMastery.Skills.Values.Where(option => !RankSystem.IsCombat(option.category) && option.cost < 3)
                         .OrderBy(option => option.id))
            {
                if (option.cost > budget) continue;
                picks.Add(option);
                budget -= option.cost;
            }
            hero.skills = picks.Select(option => option.id).ToArray();
            hero.talents = Array.Empty<string>();
            hero.arts = Array.Empty<string>();
            hero.gear = Array.Empty<GearItem>();
            hero.weapon = null;
            //               武力 身法 根骨 內力 悟性 魅力 幸運 — 20 points over base 10, 武力 15.
            hero.attrs = new[] { 15, 14, 14, 13, 14, 10, 10 };
            foreach (var option in picks)
                RankSystem.Learn(hero.lines, option, creation: true);
            hero.skillLevels = SkillMastery.InitCreationLevels(hero.skills);
            RankSystem.ClampCreation(hero.lines, out _);
            state.ApplyEffects(NewGameFlow.CreationSkillEffects(picks));
            if (recommendedLegacy)
                LegacySystem.ApplyCarried(state, new System.Collections.Generic.Dictionary<string, int>
                {
                    ["leg_qingfeng"] = 1, ["leg_robe"] = 1, ["leg_boots"] = 1, ["item_jinchuang"] = 2, ["book_sword"] = 1
                });
            TypicalHeroBuild = $"skills {string.Join("、", hero.skills)}; levels {string.Join("、", hero.skillLevels.Select(entry => entry.id + " Lv" + entry.level))}; " +
                $"lines {string.Join("、", hero.lines.Where(line => RankSystem.IsCombat(line.id)).Select(line => $"{line.id} {line.rank}/{line.cap}"))}; " +
                $"attrs {string.Join("/", state.HeroAttributes)}; flat 外功 {SkillMastery.Compute(hero.lines, hero.skills, hero.arts, hero.skillLevels).FlatAttack}";
            return state.HeroStats;
        }

        private static void FriendStart(GameData data)
        {
            var typical = TypicalHero(data);
            string build = TypicalHeroBuild;
            var legacy = TypicalHero(data, true);
            Debug.Log("T40 NUMBERS: typical hero build " + build);
            Check(typical.Attack == 74 && legacy.Attack == 103, "typical hero 外功 74 (recommended 先輩遺澤 103)");
            Debug.Log($"T40 NUMBERS: typical hero 外功 {typical.Attack} 內功 {typical.QiPower} 速度 {typical.Speed} 氣血 {typical.MaxHp}; " +
                $"with recommended 先輩遺澤 外功 {legacy.Attack}");
            var catalog = new BattleCatalog();
            foreach (string gender in new[] { "女", "男" })
            {
                var state = new GameState(data);
                state.Protagonist.gender = gender;
                int silver = state.Silver;
                state.WelcomeAdviser(true);
                var friend = state.Disciples.Single(member => member.id == state.FriendId);
                var person = M2Data.Load<CharacterCatalog>("characters").storyCharacters.Single(entry => entry.id == friend.id);
                var arts = person.startArts.Select(MartialArts.Find).ToArray();
                var stats = state.DiscipleCombatStats(friend, friend.lines);
                var old = JsonUtility.FromJson<DiscipleData>(JsonUtility.ToJson(friend));
                old.attrs = null;
                old.skillLevels = null;
                old.learnedArts = null;
                var before = state.DiscipleCombatStats(old, old.lines);
                var bare = JsonUtility.FromJson<DiscipleData>(JsonUtility.ToJson(friend));
                bare.skillLevels = null;
                var attrsOnly = state.DiscipleCombatStats(bare, bare.lines);
                Debug.Log($"T40 NUMBERS: {friend.name} ({friend.id}) 外功 before {before.Attack} → attrs only {attrsOnly.Attack} → " +
                    $"after {stats.Attack}; 內功 {stats.QiPower} 速度 {stats.Speed} 氣血 {stats.MaxHp}; arts " +
                    string.Join("、", arts.Select(art => $"{art.id} {art.name} {art.category} {art.tier} Lv" +
                        SkillMastery.LevelOf(friend.skillLevels, art.id))) + $"; attrs {string.Join("/", state.DiscipleAttributes(friend))}");

                Check(before.Attack == 70, $"{friend.name} pre-T40 外功 is the documented 70");
                Check(stats.Attack == (friend.id == "friend_m" ? 79 : 76) && Mathf.Abs(stats.Attack - typical.Attack) <= typical.Attack / 10f,
                    $"{friend.name} starting 外功 {stats.Attack} is the documented value, within 10% of the typical hero {typical.Attack}");
                Check(arts.Length == 3 && arts.All(art => art != null && art.Combat) && arts.Select(art => art.category).Distinct().Count() == 3 &&
                    arts.Any(art => art.category == (friend.id == "friend_m" ? "sword" : "hidden")) &&
                    arts.Any(art => art.category == "qinggong") && arts.All(art => state.ArtsOf(friend).Contains(art)),
                    $"{friend.name} knows three story-fit combat arts");
                Check(friend.skillLevels.Length == 3 && friend.skillLevels.All(entry => entry.level == SkillMastery.CreationStartLevel && !entry.mastered) &&
                    arts.All(art => SkillMastery.LevelOf(friend.skillLevels, art.id) == 3), $"{friend.name} starting arts are Lv 3");
                Check(stats.Attack > attrsOnly.Attack && stats.Speed > attrsOnly.Speed, $"{friend.name} Lv 3 arts add mastery stats (外功 {attrsOnly.Attack}→{stats.Attack}, 速度 {attrsOnly.Speed}→{stats.Speed}, 命中 {attrsOnly.Hit:0.###}→{stats.Hit:0.###})");
                Check(friend.title == "客將・軍師" && state.IsGuestOfficer(friend.id) && state.Silver == silver + 12 &&
                    state.Story.flags.Any(flag => flag.id == "friend_arrived" && flag.value == 1) &&
                    state.Story.relations.Any(value => value.id == "fanyang_jds" && value.value >= 5), $"{friend.name} welcome flags kept");
                var fighter = BattleSetup.Member(state, friend, catalog, true);
                var moves = (fighter.knownMoves ?? Array.Empty<string>()).Concat(fighter.moves?.Values ?? Enumerable.Empty<string>()).ToArray();
                Check(arts.All(art => moves.Contains(art.move)) && fighter.attack > 0,
                    $"{friend.name} starting arts appear in battle ({string.Join("、", moves)})");
                var loaded = JsonUtility.FromJson<DiscipleData>(JsonUtility.ToJson(friend));
                Check(state.DiscipleCombatStats(loaded, loaded.lines).Attack == stats.Attack, $"{friend.name} levels survive save/load");
            }
        }

        private static void InnerAndMusic(GameData data)
        {
            var catalog = new BattleCatalog();
            var wound = catalog.Statuses["wound"];
            Check(wound.label == "內傷" && wound.turns == 2 && Mathf.Approximately(wound.attack, .85f) &&
                Mathf.Approximately(wound.defense, .85f) && Mathf.Approximately(wound.incoming, 1.15f) && wound.speed == -12 &&
                wound.dot == 0 && wound.qi == 0 && !wound.skip && !wound.seal && !wound.evade && wound.Harmful && !wound.Boon,
                "內傷: 2 turns, 攻擊 ×0.85, 防禦 ×0.85, 受傷 ×1.15, 速度 −12, dot 0, qi 0");
            var confuse = catalog.Statuses["confuse"];
            Check(confuse.label == "混亂" && confuse.turns == 2 && confuse.seal && !confuse.skip && Mathf.Approximately(confuse.attack, .9f) &&
                confuse.incoming == 1 && confuse.defense == 1 && confuse.speed == 0 && confuse.qi == 0 && confuse.dot == 0 && !confuse.Boon,
                "混亂: 2 turns, 封招, 攻擊 ×0.9");
            var madness = catalog.Statuses["madness"];
            Check(madness.label == "瘋狂" && madness.turns == 2 && Mathf.Approximately(madness.attack, 1.3f) &&
                Mathf.Approximately(madness.incoming, 1.25f) && madness.defense == 1 && !madness.skip && !madness.seal &&
                madness.qi == 0 && madness.dot == 0 && madness.Harmful && !madness.Boon, "瘋狂: 2 turns, 攻擊 ×1.3, 受傷 ×1.25");
            Check(catalog.Statuses["focus"].Boon && catalog.Statuses["guard"].Boon && catalog.Statuses["haste"].Boon &&
                !catalog.Statuses["poison"].Boon, "buff colouring unchanged for 專注/護體/疾風");
            Check(wound.Describe() == "攻擊 −15%、防禦 −15%、受傷 +15%、速度 −12" &&
                madness.Describe() == "攻擊 +30%、受傷 +25%" && confuse.Describe().Contains("封招"), "status text: " + wound.Describe());

            BattleCombatant Unit(bool player, int speed) => new BattleCombatant
            {
                isPlayer = player, name = player ? "甲" : "乙", hp = 500, maxHp = 500, qi = 100, maxQi = 100, speed = speed,
                attack = 60, internalAttack = 60, outerDefense = 20, innerDefense = 20, hit = 1, element = "金", enemyProfile = player ? null : "scout"
            };
            (int min, int max) Preview(bool woundAttacker, bool woundVictim)
            {
                var hero = Unit(true, 100);
                var foe = Unit(false, 10);
                if (woundAttacker) hero.statuses["wound"] = 2;
                if (woundVictim) foe.statuses["wound"] = 2;
                var model = new BattleModel(new System.Collections.Generic.List<BattleCombatant> { hero },
                    new System.Collections.Generic.List<BattleCombatant> { foe }, catalog, 1129, null, null);
                var preview = model.PreviewMove("attack", foe);
                return (preview.minDamage, preview.maxDamage);
            }
            var clean = Preview(false, false);
            var weak = Preview(true, false);
            var exposed = Preview(false, true);
            Check(weak.max < clean.min && exposed.min > clean.max, $"內傷 lowers the bearer's attack ({clean.min}→{weak.min}) and defense/raises damage taken ({clean.min}→{exposed.min})");

            var fast = Unit(false, 50);
            fast.statuses["wound"] = 2;
            var slow = Unit(true, 45);
            var order = new BattleModel(new System.Collections.Generic.List<BattleCombatant> { slow },
                new System.Collections.Generic.List<BattleCombatant> { fast }, catalog, 1129, null, null);
            Check(order.RemainingTurns.First() == slow, "內傷 −12 speed lets a 45-speed fighter act before a 50-speed one");

            var bearer = Unit(true, 100);
            bearer.statuses["wound"] = 2;
            var dummy = Unit(false, 1);
            dummy.hp = dummy.maxHp = 100000;
            var tick = new BattleModel(new System.Collections.Generic.List<BattleCombatant> { bearer },
                new System.Collections.Generic.List<BattleCombatant> { dummy }, catalog, 1129, null, null);
            int hp = bearer.hp, qi = bearer.qi;
            var log = tick.Step("attack", dummy);
            Check(bearer.hp == hp && bearer.qi == qi && !log.Any(entry => entry.Text?.Contains("持續傷害") == true),
                "內傷 does not tick HP or 內力 at turn start");

            var neigong = SkillMoveCatalog.MovesFor("neigong").Where(move => move.power > 0).ToArray();
            var music = SkillMoveCatalog.MovesFor("music").Where(move => move.power > 0).ToArray();
            Check(neigong.Length == 3 && music.Length == 3 && neigong.Zip(music, (inner, song) => inner.unlockLv == song.unlockLv &&
                    inner.power >= song.power + .09f).All(ok => ok),
                "內功 offensive power clearly above 音律 at Lv1/7/10: " + string.Join("、", neigong.Zip(music, (a, b) => $"Lv{a.unlockLv} {a.power}/{b.power}")));
            Check(neigong.Where(move => move.unlockLv >= 7).All(move => move.all && move.status == "wound") &&
                music.Where(move => move.unlockLv >= 7).All(move => move.all), "both lines stay group attacks; 內功 Lv7/10 inflict 內傷");
            Check(music.Select(move => move.status).SequenceEqual(new[] { "confuse", "madness", "shatter" }) &&
                music.Select(move => move.status).Where(id => id != "").Distinct().Count() >
                neigong.Select(move => move.status).Where(id => !string.IsNullOrEmpty(id)).Distinct().Count(),
                "音律 offensive ranks apply 混亂 / 瘋狂 / 破甲 (more statuses than 內功)");

            foreach (var (category, expected) in new[] { ("music", new[] { "confuse", "madness", "shatter" }), ("neigong", new[] { "", "wound", "wound" }) })
            {
                var book = SkillMastery.Skills.Values.First(skill => skill.category == category).id;
                var moves = new BattleCatalog();
                SkillMoveCatalog.RegisterCombatantMoves(moves, "t40_" + category, new[] { new SkillProgress { id = book, level = 10, mastered = true } },
                    new GameState(data).Protagonist.lines, false);
                var defs = (category == "music" ? music : neigong);
                for (int i = 0; i < defs.Length; i++)
                {
                    var move = moves.Skills.Values.Single(skill => skill.label == defs[i].label);
                    var caster = Unit(true, 100);
                    caster.qi = caster.maxQi = 200;
                    var victim = Unit(false, 1);
                    victim.hp = victim.maxHp = 100000;
                    var model = new BattleModel(new System.Collections.Generic.List<BattleCombatant> { caster },
                        new System.Collections.Generic.List<BattleCombatant> { victim }, moves, 1129, null, null);
                    model.Step(move.id, victim);
                    Check(expected[i] == "" ? victim.statuses.Count == 0 : victim.statuses.GetValueOrDefault(expected[i]) == 2,
                        $"{defs[i].label} applies {(expected[i] == "" ? "no status" : expected[i])} in battle");
                }
            }
        }

        private static void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            Debug.Log($"T40 CHECK: {label}");
        }
    }
}
#endif
