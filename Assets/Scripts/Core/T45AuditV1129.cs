#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1129 T45 audit — 刀法 SS「破軍斬月刀」: fields and battle move in the 九曜落星掌 band, a 內傷 strike that resolves in
    /// <see cref="BattleModel"/>, the guarded 寶物秘境「潼關斷刀冢」on a free node (no faction / 安西 tie), the 斷崖古洞 pool
    /// entry and draw, 刀法 now holding two SS (one not conquest-gated), JSON uniqueness, old saves and a new game.
    /// Entry: Wuxia.T45AuditV1129.Run (muted batch, m2_unity.ps1 -Mode setup). Report: C:\Dev\wuxia-ops\v1129_t45_check.md.
    /// </summary>
    public static class T45AuditV1129
    {
        internal const string Art = "pojun_zhanyue", Site = "tr_tongguan_blade", Node = "tongguan";
        private const string Hero = GameState.HeroId;
        private static readonly List<string> report = new();
        private static int failures;

        private static void Check(bool ok, string label)
        {
            report.Add($"- {(ok ? "OK  " : "FAIL")} {label}");
            if (ok) Debug.Log("[T45] ok " + label);
            else { failures++; Debug.LogError("[T45] FAIL " + label); }
        }

        public static void Run()
        {
            report.Clear();
            failures = 0;
            var random = UnityEngine.Random.state;
            string directory = Path.Combine(Path.GetTempPath(), "wuxia-t45-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                UnityEngine.Random.InitState(1145);
                var data = GameData.Load();
                Fields();
                Battle();
                Realm(data);
                NotFactionBound();
                CavePool(data);
                Uniqueness();
                OldSaveAndNewGame(data, directory);
            }
            catch (Exception error)
            {
                failures++;
                report.Add("- FAIL exception: " + error);
                Debug.LogError("[T45] exception " + error);
            }
            finally
            {
                UnityEngine.Random.state = random;
                Directory.Delete(directory, true);
            }
            File.WriteAllText(@"C:\Dev\wuxia-ops\v1129_t45_check.md",
                $"# v1129 T45 編輯器檢查\n\n產生時間 {DateTime.Now:yyyy-MM-dd HH:mm}，失敗 {failures} 項。\n\n" + string.Join("\n", report) + "\n");
            Debug.Log(failures == 0 ? "T45 PASS" : $"T45 FAIL ({failures})");
            if (failures > 0) throw new InvalidOperationException($"[T45] {failures} check(s) failed");
        }

        private static BattleSkill Move(BattleCatalog catalog, string id) => catalog.Skills.TryGetValue(id, out var move) ? move : null;

        private static void Fields()
        {
            var art = MartialArts.Find(Art);
            Check(art != null && art.name == "破軍斬月刀" && art.category == "blade" && art.tier == "SS" && art.source == "realm" &&
                art.slot == "skill" && art.Combat && art.move == "mv_" + Art && art.techniques?.SequenceEqual(new[] { "mv_" + Art + "_variant" }) == true &&
                art.attribute == "str" && art.attributeBonus == 1 && !string.IsNullOrEmpty(art.desc),
                "破軍斬月刀: blade SS realm art, skill slot, main + 變式, 力 +1");
            Check(art != null && art.how.Contains("潼關斷刀冢") && art.how.Contains(RealmContent.Treasure(Site)?.guardian?.name ?? "?") && art.how.Contains("斷崖古洞") && !art.how.Contains("安西") &&
                !art.how.Contains("勢力"), $"how names the 秘境 and the cave: {art?.how}");

            var catalog = new BattleCatalog();
            var main = Move(catalog, "mv_" + Art);
            var variant = Move(catalog, "mv_" + Art + "_variant");
            var model = Move(catalog, "mv_jiuyao_luoxing");
            var modelVariant = Move(catalog, "mv_jiuyao_luoxing_variant");
            Check(main != null && main.label == "破軍斬月刀" && Mathf.Approximately(main.power, 1.9f) && main.qi == 28 &&
                main.status == "wound" && !main.all && !main.inner && main.element == "火" && catalog.Statuses.ContainsKey(main.status),
                "main move 1.90 / 28 氣 / 內傷 / 單體 / 火");
            Check(variant != null && variant.label == "破軍斬月刀・變式" && Mathf.Approximately(variant.power, 2.23f) && variant.qi == 36 &&
                !variant.all, "變式 2.23 / 36 氣 單體");
            Check(model != null && modelVariant != null && Mathf.Approximately(main.power, model.power) && main.qi == model.qi &&
                main.all == model.all && Mathf.Approximately(variant.power, modelVariant.power) && variant.qi == modelVariant.qi,
                "same band as 九曜落星掌 (main and 變式)");
            Check(main.power > Move(catalog, "mv_kuangcao_dao").power && main.power > Move(catalog, "mv_anxi_zhendao").power &&
                main.power <= 1.92f, "above the S single-target 刀法 (狂草刀 / 安西軍陣刀 1.80), inside the S–SS band");
            Check(catalog.Statuses["wound"].label == "內傷" && new[] { "hengdao", "modao", "kuangcao_dao", "art_0dd80a42" }
                .All(id => Move(catalog, MartialArts.Find(id).move).status == "wound"), "內傷 is the existing 刀法 status identity");

            var hero = new GameState(GameData.Load());
            hero.Protagonist.arts = new[] { Art };
            var picked = MartialArts.Moves(hero.ProtagonistArts, "blade", catalog.Skills.ContainsKey);
            Check(picked.TryGetValue("skill", out string skill) && skill == "mv_" + Art, "a hero who knows it puts it in the skill slot");
        }

        private static void Battle()
        {
            var catalog = new BattleCatalog();
            foreach (var (id, status) in new[] { ("mv_" + Art, "wound"), ("mv_" + Art + "_variant", "") })
            {
                var caster = new BattleCombatant { isPlayer = true, name = "甲", hp = 500, maxHp = 500, qi = 200, maxQi = 200, speed = 100,
                    attack = 60, internalAttack = 60, outerDefense = 20, innerDefense = 20, hit = 1, element = "土" };
                var victim = new BattleCombatant { name = "乙", hp = 100000, maxHp = 100000, qi = 100, maxQi = 100, speed = 1,
                    attack = 60, internalAttack = 60, outerDefense = 20, innerDefense = 20, hit = 1, element = "金", enemyProfile = "scout" };
                var model = new BattleModel(new List<BattleCombatant> { caster }, new List<BattleCombatant> { victim }, catalog, 1145, null, null);
                int qi = caster.qi;
                model.Step(id, victim);
                Check(victim.hp < victim.maxHp && caster.qi < qi &&
                    (status == "" ? !victim.statuses.ContainsKey("wound") : victim.statuses.GetValueOrDefault(status) == 2),
                    $"{catalog.Skills[id].label} resolves in battle: {victim.maxHp - victim.hp} damage{(status == "" ? "" : ", 內傷 2 turns")}");
            }
        }

        private static void Realm(GameData data)
        {
            var site = RealmContent.Treasure(Site);
            var map = WorldMapData.Load();
            Check(site != null && site.node == Node && map.Nodes.ContainsKey(Node) && site.Guarded && site.treasureType == "manual" &&
                site.name == "潼關斷刀冢" && site.stages.Length > 0 && site.stages.All(stage => stage.choices.Length >= 2) &&
                RealmContent.Data.treasures.Count(other => other.node == Node) == 1,
                "潼關斷刀冢: guarded manual 秘境 alone on the existing 潼關 node");
            Check(site != null && site.guardian.name == "斷刀老卒" && site.guardian.rank == "S" && site.guardian.line == "blade" &&
                site.guardian.boss && RealmContent.Battle(site.guardian) is { } battle && battle.fighterLine == "blade" && battle.fighterRank == "S",
                "guardian 斷刀老卒 S 刀法 builds a boss battle");
            Check(site != null && RealmContent.Scene(site.scene) != null && RealmContent.Data.scenes.Count(scene => scene.id == site.scene) == 1,
                "scene realm_blade_mound is registered");
            Check(site != null && site.rewards.Count(effect => effect.key == "art" && effect.@ref == Art) == 1 &&
                site.treasure.Contains("破軍斬月刀"), "rewards exactly one 破軍斬月刀 manual");

            var state = new GameState(data);
            string block = state.TreasureBlock(site);
            Check(block != "秘寶已經取走。" && block != "沒有可通的道路。", $"open and reachable from a new game's 總舵 ({block ?? "可入"})");
            string key = GameState.StoredManualPrefix + Art;
            var lines = state.ClaimTreasure(site, attributeRoll: _ => 0);
            Check(lines.Any(line => line.Contains("破軍斬月刀")) && LegacySystem.GetInventory(state.Story, key) == 1 &&
                !state.KnowsArt(Art) && state.TreasureClaimed(Site) && state.TreasureBlock(site) == "秘寶已經取走。",
                "clearing it stores the manual once and closes the 秘境: " + string.Join(" / ", lines));
            foreach (var line in state.Protagonist.lines) line.rank = line.cap = "S";
            Check(state.AssignStoredManual(Hero, Art).Contains("習得《") && state.KnowsArt(Art) && LegacySystem.GetInventory(state.Story, key) == 0,
                "the manual teaches the 掌門 through the warehouse");
            var disciple = state.Disciples.FirstOrDefault(member => !state.IsGuestOfficer(member.id));
            if (disciple != null)
            {
                foreach (var line in disciple.lines) line.rank = line.cap = "S";
                state.StoreRealmManual(Art);
                Check(state.AssignStoredManual(disciple.id, Art).Contains("習得《") && state.ArtsOf(disciple).Any(art => art.id == Art),
                    "and can be assigned to a disciple");
            }
        }

        private static void NotFactionBound()
        {
            var blades = MartialArts.All.Where(art => art.category == "blade" && art.tier == "SS").ToArray();
            Check(blades.Select(art => art.id).ToHashSet().SetEquals(new[]
                { "art_0dd80a42", Art, "sect_xiyu_huotan_lundao", "sect_yinshan_lang_wandao" }) &&
                blades.Single(art => art.id == Art).source == "realm", "SS 刀法 includes the two new faction arts and the original two");
            var sets = GameState.FactionArtSets().ToArray();
            Check(sets.All(entry => entry.all.All(art => art.id != Art)) &&
                WorldMapData.Load().Factions.All(faction => !(faction.martialArts ?? Array.Empty<string>()).Contains(Art)) &&
                sets.All(entry => entry.faction.seat != Node), "破軍斬月刀 is in no faction's arts, and 潼關 is no faction seat (not conquest-gated)");
        }

        private static void CavePool(GameData data)
        {
            var entry = RankSystem.Catalog.breakthroughs.Single(value => value.id == GameState.PatrolBreakthrough);
            var pool = GameState.BreakthroughArtPool(entry);
            Check(pool.Length == 15 && entry.artPool.Length == 15 && entry.artPool.Count(id => id == Art) == 1 &&
                pool.Any(art => art.id == Art) && pool.All(art => art.source != "faction" && art.source != "mentor"),
                "斷崖古洞 pool has 15 arts including 破軍斬月刀 (no faction / mentor art)");
            Check(pool.Count(art => art.category == "blade") == 2 && pool.Any(art => art.category == "blade" && art.tier == "SS"),
                "the pool's 刀 entries are 鐵膽刀 and the new SS");

            var state = new GameState(data);
            state.Protagonist.arts = pool.Where(art => art.id != Art).Select(art => art.id).ToArray();
            Check(state.BreakthroughArt(entry) == Art, "with the rest of the pool known, the cave draws 破軍斬月刀");

            int hits = 0;
            for (int i = 0; i < 300; i++)
                if (new GameState(data).BreakthroughArt(entry) == Art) hits++;
            Check(hits > 0 && hits < 300, $"a fresh cave draw can yield it ({hits}/300)");

            // The real 外出遊歷 grant path, for a disciple who knows everything else in the pool.
            var trial = new GameState(data);
            var member = new DiscipleData { id = "t45_cave", name = "沈既白",
                lines = new[] { new SkillLine { id = "blade", rank = "B", cap = "A" } },
                learnedArts = pool.Where(art => art.id != Art).Select(art => art.id).ToArray() };
            trial.Disciples.Add(member);
            string text = trial.TryBreakthrough(GameState.PatrolBreakthrough, 1, worker: member.id);
            Check(text.Contains("破軍斬月刀") && member.learnedArts.Contains(Art), "TryBreakthrough(斷崖古洞) teaches it: " + text);
        }

        private static string DataText(string file) =>
            File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", file));

        private static int Count(string text, string needle)
        {
            int count = 0;
            for (int at = text.IndexOf(needle, StringComparison.Ordinal); at >= 0; at = text.IndexOf(needle, at + needle.Length, StringComparison.Ordinal))
                count++;
            return count;
        }

        private static void Uniqueness()
        {
            var arts = MartialArts.All;
            Check(arts.Select(art => art.id).Distinct().Count() == arts.Length && arts.Select(art => art.name).Distinct().Count() == arts.Length,
                "martial_arts ids and names are unique");
            string skills = DataText("battle_skills.json");
            Check(Count(skills, "\"id\":\"mv_" + Art + "\"") == 1 && Count(skills, "\"id\":\"mv_" + Art + "_variant\"") == 1 &&
                Count(skills, "\"label\":\"破軍斬月刀\"") == 1, "battle_skills ids / label for the new moves appear once");
            Check(new BattleCatalog().Skills.Values.Count(skill => skill.label == "破軍斬月刀") == 1 &&
                SkillMoveCatalog.MovesFor("blade").All(def => def.label != "破軍斬月刀" && def.label != "破軍斬月刀・變式"),
                "no skill-book move shares the name");
            var treasures = RealmContent.Data.treasures;
            var scenes = RealmContent.Data.scenes;
            Check(treasures.Select(t => t.id).Distinct().Count() == treasures.Length && treasures.Select(t => t.name).Distinct().Count() == treasures.Length &&
                scenes.Select(s => s.id).Distinct().Count() == scenes.Length, "treasure ids / names and scene ids are unique");
            var all = new[] { "martial_arts.json", "battle_skills.json", "realms.json", "ranks.json", "skills.json", "factions.json",
                "characters.json", "questlines.json", "worldmap.json" }.Select(DataText).ToArray();
            Check(all.Sum(text => Count(text, "破軍斬月刀")) == Count(DataText("martial_arts.json"), "破軍斬月刀") +
                Count(skills, "破軍斬月刀") + Count(DataText("realms.json"), "破軍斬月刀") &&
                Count(DataText("factions.json"), Art) == 0 && Count(DataText("worldmap.json"), Art) == 0,
                "the name is used only by the art, its moves and its 秘境");
        }

        private static void OldSaveAndNewGame(GameData data, string directory)
        {
            var site = RealmContent.Treasure(Site);
            var fresh = new GameState(data);
            Check(!fresh.KnowsArt(Art) && !fresh.TreasureClaimed(Site) &&
                LegacySystem.GetInventory(fresh.Story, GameState.StoredManualPrefix + Art) == 0, "new game: not known, 秘境 unclaimed");

            // A pre-T45 minimal save (as written by older builds).
            string path = Path.Combine(directory, "pre_t45.json");
            File.WriteAllText(path, "{\"version\":1,\"year\":2,\"month\":5,\"silver\":300,\"food\":300,\"reputation\":20,\"buildings\":[],\"disciples\":[],\"story\":{\"day\":1}}");
            var loaded = GameState.LoadSave(data, path);
            Check(loaded != null && !loaded.KnowsArt(Art) && !loaded.TreasureClaimed(Site) &&
                loaded.TreasureBlock(site) != "秘寶已經取走。" && loaded.TreasureBlock(site) != "沒有可通的道路。",
                "pre-T45 minimal save loads; 潼關斷刀冢 open");

            // A T42-era save that already cleared 碣石觀星臺 and used up 斷崖古洞: loads, the new 秘境 is still open.
            var legacy = new GameState(data);
            legacy.ClaimTreasure(RealmContent.Treasure("tr_linyu_star"), attributeRoll: _ => 0);
            foreach (var line in legacy.Protagonist.lines) line.rank = line.cap = "S";
            legacy.AssignStoredManual(Hero, "jiuyao_luoxing");
            legacy.Story.flags = (legacy.Story.flags ?? Array.Empty<StoryValue>())
                .Append(new StoryValue { id = "breakthrough_" + GameState.PatrolBreakthrough, value = 1 }).ToArray();
            string legacyPath = Path.Combine(directory, "t42_era.json");
            Check(legacy.Save(legacyPath), "T42-era fixture saved");
            var back = GameState.LoadSave(data, legacyPath);
            Check(back != null && back.KnowsArt("jiuyao_luoxing") && back.TreasureClaimed("tr_linyu_star") && !back.TreasureClaimed(Site) &&
                !back.KnowsArt(Art), "T42-era save loads with its arts and claims kept, 破軍斬月刀 not granted retroactively");
            var lines = back.ClaimTreasure(site, attributeRoll: _ => 0);
            Check(lines.Any(line => line.Contains("破軍斬月刀")) && back.AssignStoredManual(Hero, Art).Contains("習得《") && back.KnowsArt(Art),
                "the old save can still win it at 潼關");
            string after = Path.Combine(directory, "after.json");
            var again = back.Save(after) ? GameState.LoadSave(data, after) : null;
            Check(again != null && again.KnowsArt(Art) && again.TreasureClaimed(Site), "re-save / reload keeps it");
            Check(again?.EndMonth() != null, "the next 旬 settles without error");
        }
    }
}
#endif
