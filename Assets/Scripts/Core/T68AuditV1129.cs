#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// V1168 (裕傑 12/10): 1) manuals give XP only, never cap +1／rank +1; 2) same-key talents take the largest value;
    /// 3) 諸勢力 arts never reach the player; 4) the five former frontier powers stay unattackable; 5) SS manuals stay
    /// purchasable at the existing prices; 8) 福緣 never changes which realm tier appears.
    /// Run: Wuxia.T68AuditV1129.Run (this audit) or Wuxia.T68AuditV1129.RunRegressions (this + the T52 chain).
    /// </summary>
    public static class T68AuditV1129
    {
        private const string Hero = GameState.HeroId;

        public static void RunRegressions()
        {
            Exception failure = null;
            try { Run(); }
            catch (Exception e) { failure = e; Debug.LogError("T68AuditV1129 FAIL: " + e); }
            T52AuditV1129.RunRegressions();
            if (failure != null) throw new InvalidOperationException("T68 failed: " + failure.Message);
        }

        public static void Run()
        {
            var data = GameData.Load();
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(1168);
                Manuals(data);
                ManualOldSave(data);
                Talents(data);
                TalentSample(data);
                MinorPowerArts(data);
                NewSectArts(data);
                Unattackable(data);
                ExchangePrices(data);
                LuckKeepsRealmTier(data);
                Debug.Log("T68 PASS");
            }
            finally { UnityEngine.Random.state = random; }
        }

        // ── 1. manuals: XP only ──────────────────────────────────────────────────────────────────────────────────────

        private static void Manuals(GameData data)
        {
            foreach (string tier in new[] { "C", "B", "A", "A+", "S", "SS" })
            {
                var art = MartialArts.All.Where(a => a != null && a.Combat && a.tier == tier && !GameState.IsMinorPowerArt(a.id))
                    .OrderBy(a => a.id, StringComparer.Ordinal).FirstOrDefault();
                Check(art != null, $"a {tier} combat manual exists");
                foreach (string reader in new[] { Hero, "reader" })
                {
                    Claim(data, art, reader);
                    Direct(data, art, reader);
                }
            }
        }

        private static (GameState state, SkillLine line) Reader(GameData data, MartialArt art, string reader)
        {
            var state = new GameState(data);
            // Threshold rank so a gated claim is allowed, cap one tier above so the XP has room to move.
            string rank = GameState.ManualRequiredRank(art.tier) ?? "C";
            if (RankSystem.Index(rank) < RankSystem.Index("C")) rank = "C";
            var line = new SkillLine { id = art.category, rank = rank, cap = RankSystem.At(RankSystem.Index(rank) + 1) };
            if (reader == Hero)
            {
                state.Protagonist.arts = Array.Empty<string>();
                state.Protagonist.skills = Array.Empty<string>();
                state.Protagonist.lines = state.Protagonist.lines.Where(l => l?.id != art.category).Append(line).ToArray();
            }
            else
                state.Disciples.Add(new DiscipleData { id = reader, name = "領用者", lines = new[] { line } });
            return (state, line);
        }

        private static SkillLine Expected(SkillLine line, MartialArt art)
        {
            var copy = JsonUtility.FromJson<SkillLine>(JsonUtility.ToJson(line));
            RankSystem.AddCapProgress(copy, GameState.ManualClaimXp(art.tier), RankSystem.Index(RankSystem.NormalMaxCap));
            return copy;
        }

        private static void Same(SkillLine actual, SkillLine expected, string what)
        {
            Check(actual.rank == expected.rank && actual.cap == expected.cap &&
                  Mathf.Abs(actual.capProgress - expected.capProgress) < .01f && Mathf.Abs(actual.progress - expected.progress) < .01f,
                $"{what}: got {actual.rank}/{actual.cap} cap XP {actual.capProgress:0.#}, expected XP only " +
                $"{expected.rank}/{expected.cap} cap XP {expected.capProgress:0.#}");
        }

        private static void Claim(GameData data, MartialArt art, string reader)
        {
            var (state, line) = Reader(data, art, reader);
            var expected = Expected(line, art);
            string before = $"{line.rank}/{line.cap}";
            state.StoreRealmManual(art.id);
            string result = state.AssignStoredManual(reader, art.id);
            Debug.Log($"T68 claim {art.tier} {art.id} reader={reader} {before} → {line.rank}/{line.cap}: {result}");
            Check(result.StartsWith("習得") && result.Contains($"上限經驗 +{GameState.ManualClaimXp(art.tier)}"),
                $"{art.tier} claim teaches with XP ({reader}): {result}");
            Check(Count(state, art.id) == 0, $"{art.tier} claim consumed the copy");
            Same(line, expected, $"{art.tier} claim ({reader})");
        }

        private static void Direct(GameData data, MartialArt art, string reader)
        {
            var (state, line) = Reader(data, art, reader);
            var expected = Expected(line, art);
            string result = state.LearnArt(art.id, reader);
            Debug.Log($"T68 direct {art.tier} {art.id} reader={reader} → {line.rank}/{line.cap}: {result}");
            Check(result.StartsWith("習得"), $"{art.tier} direct learning works ({reader})");
            Same(line, expected, $"{art.tier} direct learning ({reader})");
        }

        private static void ManualOldSave(GameData data)
        {
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", $"t68-{Guid.NewGuid():N}.json");
            try
            {
                var ss = MartialArts.All.First(a => a.Combat && a.tier == "SS" && a.category == "sword" && !GameState.IsMinorPowerArt(a.id));
                var old = new GameState(data);
                // As the former rule left it: an SS manual already read, sword pushed to S／SS by its +1／+1.
                var sword = old.Protagonist.lines.First(l => l.id == "sword");
                sword.rank = "S";
                sword.cap = "SS";
                old.Protagonist.arts = (old.Protagonist.arts ?? Array.Empty<string>()).Append(ss.id).ToArray();
                var pupilLine = new SkillLine { id = "sword", rank = "A+", cap = "S" };
                old.Disciples.Add(new DiscipleData { id = "old_reader", name = "舊讀者", lines = new[] { pupilLine }, learnedArts = new[] { ss.id } });
                Check(old.Save(path), "write old-rule fixture");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null, "old save loads");
                var heroSword = loaded.Protagonist.lines.First(l => l.id == "sword");
                var pupil = loaded.Disciples.First(d => d.id == "old_reader").lines.First(l => l.id == "sword");
                Check(heroSword.rank == "S" && heroSword.cap == "SS" && pupil.rank == "A+" && pupil.cap == "S" &&
                      loaded.KnowsArt(ss.id), "old-rule cap／rank gains are kept as they were");
            }
            finally { File.Delete(path); }
        }

        // ── 2. talents: same key → largest ──────────────────────────────────────────────────────────────────────────

        private static string T(string name) => TalentRules.All.Single(t => t.name == name).id;

        private static void Talents(GameData data)
        {
            var state = new GameState(data);
            string heavy = T("勢大力沉"), focus = T("一門專精"), sidestep = T("側身讓鋒"), shirt = T("鐵布衫底子"), qigu = T("奇骨天成");
            state.Protagonist.talents = new[] { heavy, focus };
            Check(Mathf.Approximately(state.TalentValue(Hero, "attackPct", 80), 12), "attackPct 10 + 12 → 12 (largest, no sum)");
            state.Protagonist.talents = new[] { shirt, qigu };
            Check(Mathf.Approximately(state.UncappedTalentValue(Hero, "defense"), 6), "uncapped defense 5 + 6 → 6");
            state.Protagonist.talents = new[] { focus, sidestep };
            Check(Mathf.Approximately(state.TalentValue(Hero, "crit", 75), 8) && Mathf.Approximately(state.TalentValue(Hero, "dodge", 55), 8),
                "different keys still stack side by side");
            Check(Mathf.Approximately(TalentRules.Sum(new[] { heavy, focus }, "attackPct", 5, true), 5), "the existing cap still clamps");
            Check(Mathf.Approximately(TalentRules.Combine(new[] { 10f, 12f, -3f, -2f }), 7), "negative values keep adding (12 − 3 − 2)");
            Check(AssignmentSystem.Limit(state, Hero) == 1, "no 兼程 → one action");
            state.Protagonist.talents = new[] { T("兼程"), T("天機算策") };
            Check(AssignmentSystem.Limit(state, Hero) == 2, "兼程 still means at most 2 (1 + max 1)");

            var ap = new GameState(data);
            int baseAp = ap.ApMax;
            ap.Protagonist.talents = new[] { "wenji", "wangzuo" };
            foreach (string id in ap.Protagonist.talents) ap.ApplyCreationTalent(id);
            Check(ap.Story.apBonus == 2 && ap.ApMax == baseAp + 1, "talent AP takes the maximum of two saved +1 effects");
            ap.ApplyEffects(new[] { new GameEffect { key = "apMax", value = 1 } });
            Check(ap.ApMax == baseAp + 2, "non-talent AP still stacks with talent AP");

            // Talents, arts and attribute points stack with each other.
            var fresh = new GameState(data);
            fresh.Protagonist.talents = Array.Empty<string>();
            int plain = fresh.HeroStats.Attack;
            var swordArt = MartialArts.All.First(a => a.Combat && a.category == "sword" && a.tier == "A" && !fresh.KnowsArt(a.id));
            fresh.Protagonist.arts = (fresh.Protagonist.arts ?? Array.Empty<string>()).Append(swordArt.id).ToArray();
            int withArt = fresh.HeroStats.Attack;
            fresh.Protagonist.attrs[AttributeSystem.Index("str")] += 3;
            int withPoints = fresh.HeroStats.Attack;
            Check(withArt > plain && withPoints > withArt, $"art and points both raise attack ({plain} → {withArt} → {withPoints})");
            fresh.Protagonist.talents = new[] { heavy, focus };
            var unit = fresh.ApplyBattleTalents(Hero, new BattleCombatant { attack = withPoints, maxHp = 100, hp = 100, maxQi = 50 });
            int expected = Mathf.RoundToInt((withPoints + 8) * (1 + 12 / 100f));
            Check(unit.attack == expected, $"talent on top of arts + points: ({withPoints} + 8) × 1.12 = {expected}, got {unit.attack}");
        }

        /// <summary>Calculated (not estimated) before／after for a realistic hero build with overlapping talents.</summary>
        private static void TalentSample(GameData data)
        {
            var state = new GameState(data);
            string[] picks = { T("勢大力沉"), T("劍癡"), T("一門專精"), T("天選之人") };
            state.Protagonist.talents = picks;
            int budget = picks.Sum(id => TalentRules.Option(id).cost);
            bool legal = picks.All(id => TalentRules.Compatible(id, picks, oneLegend: true));
            Debug.Log($"T68 sample hero talents {string.Join("、", picks.Select(id => TalentRules.Option(id).name))} cost {budget}/25 compatible={legal}");
            Check(legal && budget <= 25, "sample build is a legal creation pick");
            foreach (var key in new[] { "attack", "attackPct", "crit", "critDmg", "hit", "dodge" })
            {
                float oldSum = picks.Sum(id => TalentRules.Value(TalentRules.Option(id), key, true));
                float now = state.UncappedTalentValue(Hero, key);
                Debug.Log($"T68 sample key {key}: old sum {oldSum:0.#} → new max {now:0.#}");
            }
            var s = state.HeroStats;
            var baseUnit = new BattleCombatant
            {
                attack = Math.Max(28, s.Attack), speed = Math.Max(15, s.Speed), hp = s.MaxHp, maxHp = s.MaxHp,
                qi = s.MaxQi, maxQi = s.MaxQi, outerDefense = s.OuterDefense, innerDefense = s.InnerDefense,
                dodge = s.Dodge, hit = s.Hit, crit = s.Crit, internalAttack = s.QiPower
            };
            var now2 = state.ApplyBattleTalents(Hero, Copy(baseUnit));
            var was = OldRule(picks, Copy(baseUnit));
            Debug.Log($"T68 sample panel base 攻擊 {baseUnit.attack} 內功攻擊 {baseUnit.internalAttack} 氣血 {baseUnit.maxHp} 外防 {baseUnit.outerDefense} 內防 {baseUnit.innerDefense} 閃避 {baseUnit.dodge:P1} 暴擊 {baseUnit.crit:P1}");
            Debug.Log($"T68 sample panel OLD 攻擊 {was.attack} 內功攻擊 {was.internalAttack} 氣血 {was.maxHp} 外防 {was.outerDefense} 閃避 {was.dodge:P1} 暴擊 {baseUnit.crit + was.talentCrit:P1} 暴傷 ×{1.5f + was.talentCritDmg:0.##} 命中+ {was.talentHit:P0}");
            Debug.Log($"T68 sample panel NEW 攻擊 {now2.attack} 內功攻擊 {now2.internalAttack} 氣血 {now2.maxHp} 外防 {now2.outerDefense} 閃避 {now2.dodge:P1} 暴擊 {baseUnit.crit + now2.talentCrit:P1} 暴傷 ×{1.5f + now2.talentCritDmg:0.##} 命中+ {now2.talentHit:P0}");
            Check(now2.attack < was.attack && now2.talentCritDmg < was.talentCritDmg, "sample: overlapping talents no longer add up");
        }

        private static BattleCombatant Copy(BattleCombatant unit) => new BattleCombatant
        {
            attack = unit.attack, speed = unit.speed, hp = unit.hp, maxHp = unit.maxHp, qi = unit.qi, maxQi = unit.maxQi,
            outerDefense = unit.outerDefense, innerDefense = unit.innerDefense, dodge = unit.dodge, hit = unit.hit, crit = unit.crit,
            internalAttack = unit.internalAttack
        };

        /// <summary>The pre-V1168 formula (same-key talents summed, then capped) — for the before／after report only.</summary>
        private static BattleCombatant OldRule(string[] ids, BattleCombatant unit)
        {
            float Sum(string key, float cap) => Mathf.Min(cap, ids.Sum(id => TalentRules.Value(TalentRules.Option(id), key, true)));
            float attackBonus = Sum("attack", float.MaxValue);
            float multiplier = 1 + Sum("attackPct", 80) / 100f;
            unit.attack = Mathf.RoundToInt((unit.attack + attackBonus) * multiplier);
            if (unit.internalAttack > 0) unit.internalAttack = Mathf.RoundToInt((unit.internalAttack + attackBonus) * multiplier);
            unit.hp = unit.maxHp += Mathf.RoundToInt(Sum("hp", float.MaxValue));
            int defense = Mathf.RoundToInt(Sum("defense", float.MaxValue));
            unit.outerDefense += defense;
            unit.innerDefense += defense;
            unit.dodge += Sum("dodge", 55) / 100f;
            unit.talentHit = Sum("hit", 60) / 100f;
            unit.talentCrit = Sum("crit", 75) / 100f;
            unit.talentCritDmg = Sum("critDmg", 200) / 100f;
            return unit;
        }

        // ── 3. 諸勢力 arts ──────────────────────────────────────────────────────────────────────────────────────────

        private static void NewSectArts(GameData data)
        {
            string[] ids = { "tianshan_jian", "xiyu_huotan", "kunlun_guan", "yinshan_lang", "mobei_ying",
                "youyan_tie", "jinyang_biao", "bianliang_bang", "shuzhong_tang", "lingnan_gu" };
            var factions = ids.Select(id => WorldMapData.Load().Factions.Single(f => f.id == id)).ToArray();
            var catalog = new BattleCatalog();
            var moves = catalog.Skills.Keys.ToHashSet();
            Check(factions.SelectMany(f => f.martialArts).Distinct().Count() == 24, "V1168T lists 24 unique names");
            foreach (var faction in factions)
            {
                var arts = faction.martialArts.Select(MartialArts.Find).ToArray();
                Check(arts.All(a => a != null && a.source == "faction" && moves.Contains(a.move) &&
                    a.techniques.All(moves.Contains) && !GameState.IsMinorPowerArt(a.id)), faction.id + ": catalog and battle moves");
                Check(arts[0].tier == "SS" && arts.Skip(1).All(a => a.tier == "S"), faction.id + ": one SS and remaining S");
                var state = new GameState(data);
                state.SeedFactionWorld();
                var roster = state.FactionCombatRoster(faction);
                for (int i = 0; i < 2; i++)
                {
                    string name = i == 0 ? faction.leader : faction.notables[0].name;
                    var person = roster.Single(p => p.name == name);
                    Check(BattleSetup.Member(state, person, catalog, false).knownMoves.Contains(arts[i].move),
                        faction.id + ": signature move selected for " + name);
                }
                state.Tie(faction.id, true).status |= Diplomacy.Vassal;
                state.GrantFactionUltimates();
                Check(Count(state, arts[0].id) == 1 && arts.Skip(1).All(a => Count(state, a.id) == 0),
                    faction.id + ": vassal gets SS only");
                state.Story.heldNodes = (state.Story.heldNodes ?? Array.Empty<string>()).Append(faction.seat).ToArray();
                state.GrantFactionUltimates();
                Check(arts.All(a => Count(state, a.id) == 1), faction.id + ": conquest adds all remaining manuals");
                var direct = new GameState(data);
                direct.Story.heldNodes = new[] { faction.seat };
                direct.GrantFactionUltimates();
                Check(arts.All(a => Count(direct, a.id) == 1), faction.id + ": direct conquest grants the full set");
            }

            var old = new GameState(data);
            var example = factions[0];
            var signature = MartialArts.Find(example.martialArts[0]);
            var leader = old.FactionFighter(example, example.leader);
            leader.signatureSkills = new[] { "longquan_qixing" };
            old.Tie(example.id, true).status |= Diplomacy.Vassal;
            string oldRank = old.FighterRank(leader);
            string path = Path.Combine(Directory.GetCurrentDirectory(), "Temp", "v1168t_legacy_roster_" + Guid.NewGuid() + ".json");
            try
            {
                Check(old.Save(path), "V1168T write legacy roster");
                var loaded = GameState.LoadSave(data, path);
                Check(loaded != null && loaded.HasTie(example.id, Diplomacy.Vassal), "V1168T preserves faction status");
                var restored = loaded.FactionFighter(example, example.leader);
                Check(loaded.FighterRank(restored) == oldRank && restored.signatureSkills.Contains("longquan_qixing") &&
                    restored.signatureSkills.Contains(signature.id) && Count(loaded, signature.id) == 1,
                    "V1168T legacy roster keeps rank and moves, gains signature and vassal manual");
            }
            finally { if (File.Exists(path)) File.Delete(path); }

            // An art already in an AI 探索 stash uses the existing trade and duplicate paths.
            var exchange = new GameState(data);
            exchange.SeedFactionWorld();
            exchange.SetFactionKnown(example.id);
            exchange.ShiftAttitude(example, 40 - exchange.Attitude(example));
            exchange.Apply(new Yield { silver = 1000 });
            exchange.FactionWorld.realms.Single(r => r.id == example.id).capturedManuals = new[] { signature.id };
            int silver = exchange.Silver;
            Check(exchange.AiTradeableManuals(example.id).Contains(signature), "V1168T art can be traded from AI stash");
            exchange.ExchangeAiManual(example, signature.id);
            Check(Count(exchange, signature.id) == 1 && exchange.Silver == silver - 360, "V1168T purchase at attitude 40");
            bool live = GameState.ShareUiLive;
            try
            {
                GameState.ShareUiLive = true;
                exchange.Tie(example.id, true).status |= Diplomacy.Vassal;
                exchange.GrantFactionUltimates();
                Check(Count(exchange, signature.id) == 1 && exchange.PendingShareBags.Length == 1,
                    "V1168T duplicate becomes shares");
            }
            finally { GameState.ShareUiLive = live; }
            Debug.Log("V1168T PASS: 24 arts, 10 faction rosters and grants, legacy save");
        }

        private static void MinorPowerArts(GameData data)
        {
            var map = WorldMapData.Load();
            var minor = map.Factions.Where(f => f.IsMinorPower).ToArray();
            var minorArts = MartialArts.All.Where(a => GameState.IsMinorPowerArt(a.id)).Select(a => a.id).ToArray();
            foreach (var f in minor)
                Debug.Log($"T68 諸勢力 {f.id} {f.Label} seat {f.seat}: " + string.Join("、", (f.martialArts ?? Array.Empty<string>())
                    .Select(n => MartialArts.Find(n) is { } a ? $"{a.name}({a.id}/{a.tier}{(GameState.IsMinorPowerArt(a.id) ? "/封" : "/通用")})" : $"{n}(無資料)")));
            Check(minor.Length == 15, $"15 諸勢力 (got {minor.Length})");
            Check(minorArts.Length == 20 && minorArts.Contains("art_0dd80a42") && minorArts.Contains("art_5ddc04c6"),
                $"20 諸勢力-only arts incl. 大漠陌刀陣 / 鐵甲騎陣 (got {minorArts.Length})");
            Check(!GameState.IsMinorPowerArt("modao") && !GameState.IsMinorPowerArt("yanmen_qiang"), "general arts a 諸勢力 lists stay open");

            // Conquest: 龜茲 is 安西都護府's seat inside 高昌祆火壇 land.
            var state = new GameState(data);
            state.SeedFactionWorld();
            state.Story.heldNodes = (state.Story.heldNodes ?? Array.Empty<string>()).Append("qiuci").ToArray();
            var anxi = map.Factions.Single(f => f.id == "anxi_dhf");
            Check(anxi.seat == "qiuci" && state.ConqueredSeat(anxi), "holding 龜茲 is holding 安西都護府's seat");
            var stockBefore = Stock(state);
            var news = state.GrantFactionUltimates();
            Check(minorArts.All(id => Count(state, id) == 0 && !state.FactionUltimateIssued(id)), "龜茲 issues no 諸勢力 manual");
            Check(GameState.FactionArtSets().All(e => !e.faction.IsMinorPower) && state.FactionArtsUnlockText(anxi) == null,
                "諸勢力 have no unlock rule");
            var holder = map.Factions.Single(f => f.id == "xiyu_huotan");
            var holderArts = (holder.martialArts ?? Array.Empty<string>()).Select(MartialArts.Find).Where(a => a != null).Select(a => a.id).ToHashSet();
            Check(Stock(state).Except(stockBefore).All(holderArts.Contains), "only 高昌祆火壇's own arts can come from 龜茲");
            Debug.Log($"T68 qiuci grant lines: {news.Count} ({string.Join(" / ", news)}); 高昌祆火壇 arts in data: {holderArts.Count}");

            // Every other source.
            Check(state.StoreRealmManual("art_0dd80a42") == "" && Count(state, "art_0dd80a42") == 0, "warehouse refuses a 諸勢力 manual");
            Check(state.StoreOrConvertManual("art_5ddc04c6", Hero, new[] { Hero }) == "" && state.PendingShareBags.Length == 0,
                "no copy and no duplicate shares");
            Check(state.LearnArt("art_a11c105b") == "" && !state.KnowsArt("art_a11c105b"), "no direct learning");
            Check(state.RecordArt("art_a11c105b") == "" && !state.KnowsArt("art_a11c105b"), "no breakthrough／story record");
            var treasureArts = RealmContent.Data.treasures.SelectMany(t => t.rewards ?? Array.Empty<GameEffect>())
                .Where(e => e?.key == "art").Select(e => e.@ref);
            var rewardArts = (M2Data.Load<QuestCatalog>("questlines") is { } q ? JsonUtility.ToJson(q) : "");
            Check(treasureArts.All(id => !GameState.IsMinorPowerArt(id)), "realm treasure pool has no 諸勢力 art");
            Check(minorArts.All(id => !rewardArts.Contains($"\"{id}\"")), "quest reward pool has no 諸勢力 art");
            Check(RankSystem.Catalog.breakthroughs.SelectMany(b => (b.artPool ?? Array.Empty<string>()).Append(b.art))
                .All(id => !GameState.IsMinorPowerArt(id)), "breakthrough pools have no 諸勢力 art");
            Check(T48ManualSources.Rows.Select(r => r.channel).Distinct().SelectMany(T48ManualSources.Pool)
                .All(r => !GameState.IsMinorPowerArt(r.art)) &&
                T48ManualSources.Pool(T48ManualSources.TempleId).All(r => r.art != "art_c3d8ae35"), "bookstall／temple pools drop 不良人緝捕術");

            // Exchange／loot of AI-captured manuals.
            var realm = state.FactionWorld.realms.First(r => r.id == "huayue");
            var ssTreasure = treasureArts.Select(MartialArts.Find).First(a => a != null && a.tier == "SS");
            realm.capturedManuals = new[] { "art_0dd80a42", ssTreasure.id };
            state.SetFactionKnown("huayue");
            var huayue = map.Factions.Single(f => f.id == "huayue");
            state.ShiftAttitude(huayue, 70 - state.Attitude(huayue));
            Check(state.AiTradeableManuals("huayue").Select(a => a.id).SequenceEqual(new[] { ssTreasure.id }), "trade list hides 諸勢力 arts");
            state.Apply(new Yield { silver = 2000 });
            Check(state.ExchangeAiManual(huayue, "art_0dd80a42") == "對方庫中已無此秘笈。" && Count(state, "art_0dd80a42") == 0,
                "exchange refuses a 諸勢力 art");
            var loot = state.LootAiCapturedManuals(realm);
            Check(Count(state, "art_0dd80a42") == 0 && Count(state, ssTreasure.id) == 1 && loot.Count == 1, "loot skips 諸勢力 arts");

            // NPCs still fight with them.
            var fighter = state.FactionFighter(anxi, anxi.leader);
            Check((fighter.signatureSkills ?? Array.Empty<string>()).Select(MartialArts.Find).Any(a => a?.id == "art_0dd80a42"),
                "安西都護府's leader still carries 大漠陌刀陣");

            // Old saves keep what they already hold.
            var old = new GameState(data);
            LegacySystem.AddInventory(old.Story, GameState.StoredManualPrefix + "art_0dd80a42", 1);
            var blade = old.Protagonist.lines.First(l => l.id == "blade");
            blade.rank = "S";
            blade.cap = "SS";
            Check(old.AssignStoredManual(Hero, "art_0dd80a42").StartsWith("習得") && old.KnowsArt("art_0dd80a42"),
                "a copy already in an old warehouse can still be read (no revocation)");
        }

        // ── 4. the five former frontier powers ──────────────────────────────────────────────────────────────────────

        private static void Unattackable(GameData data)
        {
            var map = WorldMapData.Load();
            var state = new GameState(data);
            state.SeedFactionWorld();
            state.RegisterHomeTerritory();
            foreach (string id in new[] { "heishan", "tubo", "huihe", "tuqishi", "nanzhao" })
            {
                var f = map.Factions.Single(x => x.id == id);
                state.SetFactionKnown(id);
                state.ShiftAttitude(f, -80 - state.Attitude(f));
                Check(f.IsMinorPower && (f.territory ?? Array.Empty<string>()).Length == 0, $"{id} is a 諸勢力 without territory");
                Check(state.CampaignBlock(map.Nodes[f.seat], f)?.Contains("諸勢力") == true, $"{id}: 攻城／攻山 blocked");
                Check(state.DeclareWarBlock(f)?.Contains("諸勢力") == true, $"{id}: 下戰書 blocked");
                foreach (string action in new[] { "intimidate", "vassal", "merge", "alliance" })
                    Check(state.DiploBlock(GameState.DiploActionById(action), f) != null, $"{id}: {action} blocked");
                Check(map.Nodes.Values.All(n => !state.FactionControllers(n).Any(c => c.id == id)), $"{id}: controls no node");
                Check(GameState.RegionalResources.All(r => state.ResourceHolder(r) != id), $"{id}: holds no resource point");
                Check(!state.LeagueCandidatesAgainstPlayer(true).Contains(id), $"{id}: never in a 包圍網");
                Check(state.FactionWorld.realms.First(r => r.id == id).holdings.Length == 0, $"{id}: AI realm holds nothing");
            }
        }

        // ── 5. manual exchange prices (unchanged) and SS purchasable ───────────────────────────────────────────────

        private static void ExchangePrices(GameData data)
        {
            var state = new GameState(data);
            state.SeedFactionWorld();
            var map = WorldMapData.Load();
            var huayue = map.Factions.Single(f => f.id == "huayue");
            MartialArt Of(string tier) => MartialArts.All.First(a => a.tier == tier && !GameState.IsMinorPowerArt(a.id));
            Check(state.ManualExchangeSilver(Of("SS"), huayue, true) == 120 && state.ManualExchangeSilver(Of("S"), huayue, true) == 80 &&
                  state.ManualExchangeSilver(Of("A"), huayue, true) == 40 && state.ManualExchangeSilver(Of("SS"), huayue, false) == 360,
                "price table SS 120 / S 80 / other 40, no copy ×3");
            var ss = RealmContent.Data.treasures.SelectMany(t => t.rewards ?? Array.Empty<GameEffect>())
                .Where(e => e?.key == "art").Select(e => MartialArts.Find(e.@ref)).First(a => a != null && a.tier == "SS");
            state.FactionWorld.realms.First(r => r.id == "huayue").capturedManuals = new[] { ss.id };
            state.SetFactionKnown("huayue");
            state.ShiftAttitude(huayue, 40 - state.Attitude(huayue));
            Check(state.ManualExchangeBlock(huayue) == null, "友善 40 opens the exchange");
            state.Apply(new Yield { silver = 1000 });
            int silver = state.Silver;
            string result = state.ExchangeAiManual(huayue, ss.id);
            Check(Count(state, ss.id) == 1 && state.Silver == silver - 360, $"SS can be bought at 友善 40 (厚禮 360): {result}");
        }

        // ── 8. 福緣 never changes the realm tier ────────────────────────────────────────────────────────────────────

        private static void LuckKeepsRealmTier(GameData data)
        {
            int[] Tiers(int luck)
            {
                var state = new GameState(data);
                state.Protagonist.attrs[AttributeSystem.Index("luk")] = luck;
                UnityEngine.Random.InitState(4120);
                return Enumerable.Range(0, 200).Select(_ => SecretRealms.Pick(state).tier).ToArray();
            }
            var low = Tiers(5);
            Check(low.SequenceEqual(Tiers(20)) && low.SequenceEqual(Tiers(30)), "realm tier draws are identical at luck 5 / 20 / 30");
        }

        private static string[] Stock(GameState state) => (state.Story.inventory ?? Array.Empty<StoryValue>())
            .Where(v => v != null && v.value > 0 && v.id.StartsWith(GameState.StoredManualPrefix, StringComparison.Ordinal))
            .Select(v => v.id.Substring(GameState.StoredManualPrefix.Length)).ToArray();

        private static int Count(GameState state, string art) =>
            LegacySystem.GetInventory(state.Story, GameState.StoredManualPrefix + art);

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("[T68] " + message);
        }
    }
}
#endif
