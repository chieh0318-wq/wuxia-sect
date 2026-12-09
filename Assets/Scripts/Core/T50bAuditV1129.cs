#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public static class T50bAuditV1129
    {
        private static readonly (string line, string a, string s, string ss)[] Paths =
        {
            ("fist", "lanhua_fuxue", "yinglong_zhang", "jiuyao_luoxing"),
            ("blade", "tiedan_dao", "sect_jinyang_biao_kaishan", "pojun_zhanyue"),
            ("sword", "hangu_ziqi", "longquan_qixing", "art_3a375b88"),
            ("hidden", "meihua_zhen", "qianshou_biao", "liuguang_xingyu"),
            ("qinggong", "shuishang_piao", "tiyun_zong", "xinghe_tayue"),
            ("neigong", "art_c5721511", "zhoutian_banyun", "chunyang_wuji"),
            ("polearm", "liuhe_qiang", "bawang_ji", "art_dc7742b0"),
            ("music", "xiaoxiang_shuiyun", "nichang_yuyi", "juntian_guangyue"),
            ("medicine", "qianjin", "s_huimai", "ss_qihuang"),
            ("alchemy", "huanhun_dan", "taiyi_huandan", "ss_jindan"),
            ("forging", "bailian", "jiangshen_cuiren", "ss_lianjin"),
            ("commerce", "silu", "s_dazong", "ss_shanhai"),
            ("farming", "quyuanli", "s_yinquan", "ss_jiurang"),
            ("construction", "luban_chi", "s_gongliang", "ss_tiangong"),
            ("teaching", "chuandeng", "dengxia_lunbing", "ss_chuanxin"),
        };

        public static void Run()
        {
            var data = GameData.Load();
            bool live = GameState.ShareUiLive;
            var random = UnityEngine.Random.state;
            try
            {
                GameState.ShareUiLive = false;
                UnityEngine.Random.InitState(1150);
                Check(Paths.Select(path => path.line).OrderBy(id => id)
                    .SequenceEqual(RankSystem.Categories.Select(category => category.id).OrderBy(id => id)), "all 15 lines");
                Check(!MartialArts.All.Any(art => art.tier == "SSS"), "no SSS manuals");
                Check(T48ManualSources.SelectedPriceTier == T48ManualSources.PriceTier.Mid &&
                    T48ManualSources.PriceCMid == 12 && T48ManualSources.PriceBMid == 18, "Mid 12/18");
                Check(Mathf.Approximately(SiegeTuning.AttackStrengthRatioMin, .72f), "attack ratio 0.72");
                foreach (var (line, a, s, ss) in Paths)
                {
                    var combat = RankSystem.IsCombat(line);
                    VerifyPath(data, line, a, s, ss, GameState.HeroId);
                    VerifyPath(data, line, a, s, ss, "t50b_disciple");
                    if (!combat) VerifyProductionManual(ss);
                }
                foreach (var id in new[] { "s_huimai", "s_dazong", "s_yinquan", "s_gongliang" })
                    VerifyProductionManual(id);
                OldSave(data);
                Debug.Log("T50B PASS");
            }
            finally
            {
                GameState.ShareUiLive = live;
                UnityEngine.Random.state = random;
            }
        }

        public static void RunRegressions()
        {
            T50AuditV1129.RunRegressions();
            Run();
        }

        private static void VerifyPath(GameData data, string category, string a, string s, string ss, string reader)
        {
            var state = new GameState(data);
            var line = new SkillLine { id = category, rank = "D", cap = "C" };
            bool combat = RankSystem.IsCombat(category);
            if (reader == GameState.HeroId)
                state.Protagonist.lines = new[] { line };
            else
                state.Disciples.Add(new DiscipleData { id = reader, name = "領用者", lines = new[] { line } });

            var low = T48ManualSources.Rows.Where(row =>
                MartialArts.Find(row.art) is MartialArt art && art.category == category && art.tier == "C").ToArray();
            Check(low.Length == 2, $"{category} has both C manuals");
            var b = T48ManualSources.Rows.FirstOrDefault(row =>
                MartialArts.Find(row.art) is MartialArt art && art.category == category && art.tier == "B");
            foreach (var c in low)
                state.ResolveRoad(GameState.PoolChoice(c, 0), true, reader);
            string bId = category == "music" ? "pingsha_luoyan" : b.art;
            if (category == "music") Obtain(state, bId, reader);
            else state.ResolveRoad(GameState.PoolChoice(b, 0), true, reader);
            foreach (string id in low.Select(row => row.art).Append(bId))
                Check(state.AssignStoredManual(reader, id).StartsWith("習得") && line.rank == "D", $"{id} gives XP only");
            Check(line.cap == (combat ? "A" : "B"), $"{category} {reader} builds potential before practice");

            void Practice()
            {
                if (!combat) state.PracticeWork(reader, category);
                else if (reader != GameState.HeroId && !GameState.CanAdvance(line))
                    state.PracticeMartial(reader, BalanceV1126c.Martial.drillProgress);
                else state.TrainMartial(reader, low[0].art);
            }

            foreach (var (id, tier, gate) in new[] { (a, "A", "B"), (s, "S", "A"), (ss, "SS", "S") })
            {
                var art = MartialArts.Find(id);
                Check(art?.category == category && art.tier == tier, $"{category} {tier} {id} exists");
                if (Count(state, id) == 0) Obtain(state, id, reader);
                Check(Count(state, id) == 1, $"{id} was granted by a live source");
                string before = line.rank;
                if (RankSystem.Index(before) < RankSystem.Index(gate))
                    Check(state.StoredManualBlock(reader, id)?.Contains($"需達 {gate}") == true, $"{id} requires {gate}");
                // A disciple's solo practice raises combat potential only through A+. Model further earned cap XP.
                if (combat && reader != GameState.HeroId && tier == "SS")
                    RankSystem.AddCapProgress(line, 1000, RankSystem.Index("SS"));
                for (int i = 0; i < 1000 && (RankSystem.Index(line.rank) < RankSystem.Index(gate) ||
                    (tier == "A" && RankSystem.Index(line.cap) < RankSystem.Index("A+"))); i++)
                    Practice();
                if (tier == "A")
                    Check(RankSystem.Index(line.cap) >= RankSystem.Index("A+"), $"{category} {reader} built A+ potential");
                int prior = RankSystem.Index(line.rank);
                Check(prior >= RankSystem.Index(gate), $"{category} {reader} can reach {gate} ({line.rank}/{line.cap})");
                var expected = JsonUtility.FromJson<SkillLine>(JsonUtility.ToJson(line));
                int xp = GameState.ManualClaimXp(tier);
                if (combat) RankSystem.AddCapProgress(expected, xp, RankSystem.Index("SS"));
                else RankSystem.AddLifeCapProgress(expected, xp);
                var result = state.AssignStoredManual(reader, id);
                Check(result.StartsWith("習得") && Count(state, id) == 0 && line.cap == expected.cap &&
                    Mathf.Approximately(line.capProgress, expected.capProgress) && (!combat || line.rank == expected.rank),
                    $"{category} {reader} claimed {id} for {xp} XP ({line.rank}/{line.cap}): {result}");
            }
            string peak = combat ? "SS" : "SSS";
            for (int i = 0; i < 1000 && line.rank != peak; i++) Practice();
            Check(line.rank == peak && line.cap == peak, $"{category} {reader} can train to {peak} ({line.rank}/{line.cap})");
        }

        private static void Obtain(GameState state, string id, string reader)
        {
            bool Gives(GameEffect effect) => effect.key == "art" && effect.@ref == id;
            var site = RealmContent.Data.treasures.FirstOrDefault(realm => realm.rewards.Any(Gives));
            if (site != null)
            {
                Check(!state.TreasureClaimed(site.id), $"{site.name} can be cleared once");
                state.ClaimTreasure(site, reader, attributeRoll: _ => 1);
                return;
            }

            var choice = RealmContent.Data.roadEvents.SelectMany(road => road.choices)
                .FirstOrDefault(option => option.successEffects?.Any(Gives) == true);
            if (choice != null)
            {
                state.ResolveRoad(choice, true, reader);
                return;
            }

            var faction = GameState.FactionArtSets().FirstOrDefault(set => set.all.Any(art => art.id == id));
            if (faction.faction != null)
            {
                if (faction.ss.Any(art => art.id == id))
                    state.Tie(faction.faction.id, true).status |= Diplomacy.Vassal;
                else
                    state.Story.heldNodes = (state.Story.heldNodes ?? Array.Empty<string>()).Append(faction.faction.seat).ToArray();
                state.GrantFactionUltimates();
                return;
            }

            // Some former fixed rewards moved to repeatable exploration. Use the real reward pool with the audit seed.
            int tier = MartialArts.Find(id).tier switch { "S" => 1, "SS" => 2, _ => 0 };
            var realm = SecretRealms.All.First(entry => entry.tier == tier);
            var rewards = new GameState(state.Data);
            for (int attempt = 0; attempt < 200 && Count(rewards, id) == 0; attempt++)
                SecretRealms.Claim(rewards, new RealmRun { realm = realm, score = realm.stages.Length }, gearRoll: 1);
            Check(Count(rewards, id) == 1, $"{id} appears in the tier {tier} realm pool");
            state.StoreRealmManual(id);
        }

        private static void VerifyProductionManual(string id)
        {
            var art = MartialArts.Find(id);
            Check(!art.Combat && string.IsNullOrEmpty(art.move) && SkillMastery.Find(id) == null &&
                !string.IsNullOrEmpty(art.desc) && !art.desc.Contains("待裕傑定") &&
                MartialArts.All.Count(other => other.id == id || other.name == art.name) == 1 &&
                GameState.TechTree.All(node => node.name != art.name) && !string.IsNullOrEmpty(art.how),
                $"{id}: unique name and documented production effect");
        }

        private static void OldSave(GameData data)
        {
            const string site = "tr_hengshan_fire", missing = "ss_qihuang", owned = "s_huimai";
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", $"t50b-{Guid.NewGuid():N}.json");
            try
            {
                var preT50b = new GameState(data);
                preT50b.ClaimTreasure(new TreasureSite { id = site, rewards = Array.Empty<GameEffect>() });
                preT50b.StoreRealmManual(owned);
                Check(preT50b.Save(path), "write old save with cleared site");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.TreasureClaimed(site) && Count(loaded, missing) == 1 &&
                    Count(loaded, owned) == 1, "old clear gets only the missing manual");
                Check(loaded.Save(path), "save after migration");
                var reloaded = GameState.LoadSave(data, path);
                Check(reloaded != null && Count(reloaded, missing) == 1 && Count(reloaded, owned) == 1 &&
                    reloaded.Story.realmsCleared == preT50b.Story.realmsCleared, "reload does not replay realm or duplicate rewards");
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static int Count(GameState state, string id) =>
            LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + id);

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[T50B] " + message);
            Debug.Log("[T50B] " + message);
        }
    }
}
#endif
