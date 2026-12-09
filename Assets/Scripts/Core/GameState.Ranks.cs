using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class GameState
    {
        internal float ProductionMultiplier(string id)
        {
            float best = IsDispatched(HeroId) ? 0 : WorkerProduction(HeroId, Protagonist.lines);
            foreach (var disciple in Disciples.Where(member => member.id != Story.delegateId && !IsDispatched(member.id)))
            {
                best = Mathf.Max(best, WorkerProduction(disciple.id, disciple.lines));
            }
            return best > 0 ? best : RankSystem.Multiplier("E");

            float WorkerProduction(string worker, SkillLine[] lines) =>
                RankSystem.Multiplier(lines?.FirstOrDefault(line => line?.id == id)?.rank) *
                (1 + TalentValue(worker, id, 20) / 100f) *
                (1f + WorkerProductionBonus(worker, id));
        }

        private float UnroundedBuildSilver(int amount) =>
            amount * (1 + Story.buildCostPct / 100f) / ProductionMultiplier("construction");

        internal int BuildSilver(int amount, string worker = null) =>
            Mathf.Max(0, Mathf.RoundToInt(UnroundedBuildSilver(amount) * ConstructionManualFactor(worker)));

        private int SupervisedBuildSilver(float unrounded, float quality, string worker)
        {
            float factor = ConstructionManualFactor(worker);
            float quote = factor == 1f ? Mathf.Max(0, Mathf.RoundToInt(unrounded)) : unrounded * factor;
            return Mathf.Max(0, Mathf.CeilToInt(quote / Mathf.Max(1f, quality)));
        }

        internal int WeaponRankDelta(string weapon)
        {
            if (string.IsNullOrEmpty(weapon))
                return 0;
            return RankSystem.Catalog.breakthroughs?.FirstOrDefault(entry => entry.id == weapon && entry.type == "weapon")
                ?.effectiveRankDelta ?? 1;
        }

        internal IEnumerable<MartialArt> TrainingManuals(string worker) =>
            (worker == HeroId ? ProtagonistArts : ArtsOf(Disciples.Find(member => member.id == worker)))
                .Where(art => art.Combat).GroupBy(art => art.id).Select(group => group.First());

        internal string TrainMartial(string worker = HeroId, string manual = null, float? fixedGain = null)
        {
            bool hero = worker == HeroId;
            var lines = hero ? Protagonist.lines : Disciples.Find(member => member.id == worker)?.lines;
            if (lines == null) return "";
            var art = manual == null ? CurrentStudy(worker, out _) : TrainingManuals(worker).FirstOrDefault(entry => entry.id == manual);
            if (manual != null && art == null) return "";
            var line = art != null ? Array.Find(lines, entry => entry.id == art.category) : CurrentStudyLine(worker);
            if (line == null) return "";

            float experience = fixedGain ?? TrainingGain(worker, line, art);
            string practice = PracticeMartialLine(worker, line, experience);
            if (art != null) AddManualExperience(worker, art, experience);
            if (!hero)
            {
                string discipleNotice = AdvanceDiscipleSkillLevel(worker, line.id, experience, art?.id);
                return string.IsNullOrEmpty(discipleNotice) ? practice : $"{practice}　{discipleNotice}";
            }
            string skillNotice = AdvanceHeroSkillLevel(line.id, experience, art?.id);
            Protagonist.martialTraining++;
            int monthKey = Year * 12 + Month;
            if (Protagonist.lastTrainingMonth != monthKey)
            {
                Protagonist.lastTrainingMonth = monthKey;
                Protagonist.trainingMonths++;
            }
            string pathNotice = CheckMartialPath(false);
            return string.Join("　", new[] { practice, skillNotice, pathNotice }.Where(s => !string.IsNullOrEmpty(s)));
        }

        /// <summary>
        /// v1129: training also levels the protagonist's learned 1–10 skills in that category and builds gradual potential cap.
        /// Reaching Level 10 unlocks the skill's full mastery attribute/sect rewards.
        /// </summary>
        private string AdvanceHeroSkillLevel(string category, float experience, string preferredArtId = null)
        {
            if (experience <= 0f || string.IsNullOrEmpty(category)) return "";
            EnsureAllSkillLevels();
            var line = Array.Find(Protagonist.lines ?? Array.Empty<SkillLine>(), l => l?.id == category);
            if (line != null && RankSystem.Index(line.cap) < RankSystem.Index(RankSystem.NormalMaxCap))
                RankSystem.AddCapProgress(line, experience * BalanceV1126c.Martial.capXpPerExp, RankSystem.Index(RankSystem.NormalMaxCap));

            var target = (Protagonist.skillLevels ?? Array.Empty<SkillProgress>())
                .Where(s => s != null && s.level < SkillMastery.MaxLevel)
                .Select(s => (prog: s, opt: SkillMastery.Find(s.id), art: MartialArts.Find(s.id)))
                .Where(x => (x.opt?.category ?? x.art?.category) == category && (x.opt != null || x.art != null))
                .OrderByDescending(x => x.prog.id == preferredArtId ? 1 : 0)
                .ThenByDescending(x => x.opt?.cost ?? (RankSystem.Index(x.art?.tier) >= RankSystem.Index("A") ? 3 : 1))
                .FirstOrDefault();
            if (target.prog == null)
            {
                bool anyMax = (Protagonist.skillLevels ?? Array.Empty<SkillProgress>())
                    .Any(s => s != null && s.level >= SkillMastery.MaxLevel &&
                        ((SkillMastery.Find(s.id)?.category ?? MartialArts.Find(s.id)?.category) == category));
                return anyMax ? "（該系招式皆已十重圓滿）" : "";
            }

            return AdvanceSkillLevel(target.prog, target.opt, experience, HeroId, target.art);
        }

        private string AdvanceDiscipleSkillLevel(string worker, string category, float experience, string preferredArtId = null)
        {
            if (experience <= 0f || string.IsNullOrEmpty(category) || string.IsNullOrEmpty(worker)) return "";
            var member = Disciples.Find(d => d.id == worker);
            if (member == null) return "";
            EnsureAllSkillLevels();
            var target = (member.skillLevels ?? Array.Empty<SkillProgress>())
                .Where(s => s != null && s.level < SkillMastery.MaxLevel)
                .Select(s => (prog: s, opt: SkillMastery.Find(s.id), art: MartialArts.Find(s.id)))
                .Where(x => (x.opt?.category ?? x.art?.category) == category && (x.opt != null || x.art != null))
                .OrderByDescending(x => x.prog.id == preferredArtId ? 1 : 0)
                .ThenByDescending(x => x.opt?.cost ?? (RankSystem.Index(x.art?.tier) >= RankSystem.Index("A") ? 3 : 1))
                .FirstOrDefault();
            if (target.prog == null)
            {
                bool anyMax = (member.skillLevels ?? Array.Empty<SkillProgress>())
                    .Any(s => s != null && s.level >= SkillMastery.MaxLevel &&
                        ((SkillMastery.Find(s.id)?.category ?? MartialArts.Find(s.id)?.category) == category));
                return anyMax ? "（該系招式皆已十重圓滿）" : "";
            }
            return AdvanceSkillLevel(target.prog, target.opt, experience, worker, target.art);
        }

        internal ManualPractice ManualExperience(string worker, MartialArt art) =>
            Story.manualTraining?.FirstOrDefault(entry => entry?.id == worker + ":" + art.id);

        private void AddManualExperience(string worker, MartialArt art, float experience)
        {
            var record = ManualExperience(worker, art);
            if (record == null)
            {
                record = new ManualPractice { id = worker + ":" + art.id };
                Story.manualTraining = (Story.manualTraining ?? Array.Empty<ManualPractice>()).Append(record).ToArray();
            }
            record.experience += experience;
        }

        private string AdvanceSkillLevel(SkillProgress prog, CreationOption opt, float experience, string worker = HeroId, MartialArt art = null)
        {
            if (prog == null || (opt == null && art == null) || prog.level >= SkillMastery.MaxLevel || experience <= 0f) return "";
            int cost = opt?.cost ?? (RankSystem.Index(art?.tier) >= RankSystem.Index("A") ? 3 : RankSystem.Index(art?.tier) >= RankSystem.Index("B") ? 2 : 1);
            string artName = opt?.name ?? art?.name ?? prog.id;
            int before = prog.level;
            // v1129: experience is already ~35-60 per session; scale cleanly (~1.1x) so 1-10 leveling spans multiple turns.
            prog.xp += experience * BalanceV1126c.Martial.skillXpPerExp;
            while (prog.level < SkillMastery.MaxLevel)
            {
                int need = SkillMastery.XpForNextLevel(prog.level, cost);
                if (prog.xp < need) break;
                prog.xp -= need;
                prog.level++;
            }
            if (prog.level >= SkillMastery.MaxLevel)
            {
                prog.xp = 0f;
                if (!prog.mastered)
                {
                    prog.mastered = true;
                    if (opt != null) ApplySkillMasteryEffects(worker, opt);
                    string reward = opt == null ? "" : string.Join("・", (opt.effects ?? Array.Empty<GameEffect>()).Select(e => EffectText.Describe(e)).Where(s => s.Length > 0));
                    return $"【{artName}】修至十重圓滿！" + (reward.Length > 0 ? $"獲得滿級獎勵：{reward}" : "");
                }
            }
            if (prog.level > before)
                return $"【{artName}】精進至第 {prog.level}／{SkillMastery.MaxLevel} 級";
            int nextNeed = SkillMastery.XpForNextLevel(prog.level, cost);
            return $"【{artName}】第 {prog.level}／{SkillMastery.MaxLevel} 級（熟練 {Mathf.FloorToInt(prog.xp)}／{nextNeed}）";
        }

        internal float TrainingGain(string worker, SkillLine line, MartialArt art)
        {
            if (!CanAdvance(line) && !CanTrainLineFurther(worker, line, art)) return 0;
            bool hero = worker == HeroId;
            var lines = MemberLines(worker);
            // v1129 X: × TurnScale (研讀／修習 can run every 旬).
            float experience = TurnScale * BalanceV1126c.Martial.practiceProgress * Mathf.Max(.1f, 1 + Story.trainBonusPct / 100f) *
                AssignmentSystem.Predict(this, "train", worker).Quality *
                AttributeSystem.StudyFactor(AssignmentSystem.Attribute(this, worker, "wit"));
            // v1126b 決定 1: training speed comes from 悟性 only (武力 no longer adds its own share).
            if (hero)
                experience *= StudyMultiplier(line.id);
            // v1129 T: the protagonist's 大器晚成 now lives in StudyMultiplier (every martial gain: 研讀、操練、切磋、實戰、閉關).
            if (!hero) experience *= GrowthFactor(worker);
            string major = hero ? Protagonist.major : RankSystem.BestCombat(lines)?.id;
            if (line.id == major) experience *= 1.2f;
            if (art != null) experience *= 1 + TalentValue(worker, "read", 43) / 100f;
            return experience * (1 + AssignmentSystem.RankOf(this, worker).TrainingPct / 100f);
        }

        /// <summary>v1124 C13: talent study speed, e.g. 劍癡 +30% on 劍, 天縱奇才 on every combat line.</summary>
        internal float StudyMultiplier(string lineId)
        {
            var study = Protagonist.study ?? Array.Empty<StoryValue>();
            int StudyBonus(string id) => Mathf.Clamp(ValueOf(study, id), -100, 100);
            int pct = StudyBonus(lineId) + (RankSystem.IsCombat(lineId) ? StudyBonus("all") : 0)
                + (lineId == Protagonist.major ? StudyBonus("martial") : 0);
            return Mathf.Max(.25f, 1 + pct / 100f) * (RankSystem.IsCombat(lineId) ? GrowthFactor(HeroId) : 1f);
        }

        /// <summary>大器晚成（growth）: 修練 ×0.9 in years 1–3, ×1.3 from year 4 (as the talent says).</summary>
        internal float GrowthFactor(string worker) => TalentValue(worker, "growth", 1) > 0 ? (Year <= 3 ? .9f : 1.3f) : 1f;

        /// <summary>Study keys: "all" every combat line (ref ""), "martial" the 主修, otherwise a line id.</summary>
        private static string StudyKey(string id) => string.IsNullOrEmpty(id) ? "all" : id;

        /// <summary>
        /// v1126c PA3: 修習進度 points that <paramref name="experience"/> (one 督促操練 ≈ 1) adds to a line at its current
        /// tier — martial.drillProgress per unit × martial.tierGainPct[tier] (higher tiers learn slower).
        /// </summary>
        internal static float ProgressFor(SkillLine line, float experience) =>
            experience * BalanceV1126c.Martial.drillProgress * BalanceV1126c.TierGainPct(RankSystem.Index(line?.rank)) / 100f;

        /// <summary>Progress points needed for one tier (v1128 tiered curve: E=60 … SS=1600).</summary>
        internal static int ProgressMax => MartialProgressMax;
        internal static int ProgressMaxFor(SkillLine line) => BalanceV1126c.ProgressMaxFor(RankSystem.Index(line?.rank));

        internal static float TrainLine(SkillLine line, float experience)
        {
            if (line == null || experience <= 0f)
                return 0;
            float gained = 0;
            // Each tier needs ProgressMaxFor(tier) points; higher tiers require substantially more XP.
            float left = experience;
            while (left > 0 && RankSystem.Index(line.rank) < RankSystem.Index(line.cap))
            {
                float perUnit = ProgressFor(line, 1);
                if (perUnit <= 0) break;
                int tierMax = ProgressMaxFor(line);
                float need = tierMax - line.progress;
                float gain = left * perUnit;
                if (gain < need)
                {
                    line.progress += gain;
                    gained += gain;
                    left = 0;
                    break;
                }
                gained += need;
                left -= need / perUnit;
                line.progress = 0;
                RankSystem.Shift(line, 1, false);
            }
            if (left > 0)
            {
                if (RankSystem.Index(line.rank) < RankSystem.Count - 1)
                {
                    float banked = left * ProgressFor(line, 1);
                    line.progress += banked;
                    gained += banked;
                }
                else
                {
                    line.progress = Mathf.Min(line.progress, ProgressMaxFor(line) - 1);
                }
            }
            return gained;
        }

        internal string TryBreakthrough(string id, float bonus, float fortune = 1, string worker = HeroId,
            IEnumerable<string> party = null)
        {
            float chance = BreakthroughChance(id, bonus, fortune, worker);
            if (chance <= 0 || (chance < 1 && UnityEngine.Random.value >= chance))
                return "";
            var entry = RankSystem.Catalog.breakthroughs.First(value => value.id == id);
            string xp = string.Join("　", OutingCapRewards(entry.capDelta * OutingCapXp,
                worker, RealmPartyMembers(party, worker)));
            if (entry.oneTime)
            {
                SetValue(ref Story.flags, BreakthroughFlag(id), 1, false);
                if (worker == HeroId)
                    Protagonist.breakthroughs = (Protagonist.breakthroughs ?? Array.Empty<string>()).Append(id).ToArray();
            }
            string rare = TryRareInsight(worker, entry.name, id == "mentor_master_return" ? "mentor" : null, rewardTier: entry.capDelta >= 2 ? 3 : 2);
            return $"突破：{entry.name}　{xp}" + RecordArt(BreakthroughArt(entry, worker), worker) +
                (string.IsNullOrEmpty(rare) ? "" : "　" + rare);
        }

        /// <summary>
        /// v1129 T40: the art a breakthrough teaches <paramref name="worker"/>. A pooled entry (斷崖古洞) draws uniformly
        /// from the arts in its pool the recipient does not know yet — never from their 主修 — and returns null once
        /// they know them all (the cap XP is still granted). Entries without a pool keep their fixed art.
        /// </summary>
        internal string BreakthroughArt(Breakthrough entry, string worker = HeroId)
        {
            if (entry?.artPool == null || entry.artPool.Length == 0)
                return entry?.art;
            var member = worker == HeroId ? null : Disciples.Find(d => d.id == worker);
            var unknown = BreakthroughArtPool(entry).Where(art => worker == HeroId ? !KnowsArt(art.id) :
                member != null && !ArtsOf(member).Contains(art)).ToArray();
            return unknown.Length == 0 ? null : unknown[UnityEngine.Random.Range(0, unknown.Length)].id;
        }

        /// <summary>The existing martial arts named by a breakthrough's pool (unknown ids are dropped).</summary>
        internal static MartialArt[] BreakthroughArtPool(Breakthrough entry) =>
            (entry?.artPool ?? Array.Empty<string>()).Select(MartialArts.Find).Where(art => art != null).Distinct().ToArray();

        private string CheckMartialPath(bool monthEnd)
        {
            var hero = Protagonist;
            var strongest = RankSystem.Major(hero.lines, hero.major);
            if (strongest == null) return "";
            bool atTop = RankSystem.Index(strongest.cap) >= RankSystem.Index(RankSystem.Top);
            if (atTop && (!monthEnd || Month != 1 || Year < BalanceV1126c.Martial.masterReturnYear ||
                hero.breakthroughs.Contains("mentor_master_return"))) return "";
            bool learnedCombat = (M2Data.Load<SkillCatalog>("skills").skills ?? Array.Empty<CreationOption>())
                .Any(art => hero.skills.Contains(art.id) && RankSystem.IsCombat(art.category));
            bool martialTalent = (M2Data.Load<TalentCatalog>("talents").talents ?? Array.Empty<CreationOption>())
                .Any(talent => hero.talents.Contains(talent.id) && (talent.effects ?? Array.Empty<GameEffect>())
                    .Any(effect => effect.key == "trainBonusPct" || effect.key == "rank" || effect.key == "studyPct" ||
                        effect.key == "str" || effect.@ref == "martial" || RankSystem.IsCombat(effect.@ref)));
            if (!learnedCombat && !martialTalent)
                return "";

            var path = RankSystem.Catalog.protagonistPath?.martialFocusSteps ?? new[]
            {
                new FocusStep { breakthrough = "seclusion_houshan" },
                new FocusStep { breakthrough = "duel_milestone_3" },
                new FocusStep { breakthrough = "conquest_milestone_10" },
                new FocusStep { breakthrough = "manual_xiaoshan_full" },
                new FocusStep { breakthrough = "duel_milestone_6" },
                new FocusStep { breakthrough = "mentor_master_return" }
            };
            foreach (var step in path)
            {
                if (hero.breakthroughs.Contains(step.breakthrough) ||
                    (atTop && step.breakthrough != "mentor_master_return"))
                    continue;
                bool eligible = step.breakthrough switch
                {
                    "seclusion_houshan" => !monthEnd && hero.trainingMonths >= BalanceV1126c.Martial.seclusionTrainingMonths,
                    "duel_milestone_3" => MastersDefeated >= 3 && RankSystem.Index(strongest.cap) < RankSystem.Index("SS"),
                    "conquest_milestone_10" => ConqueredNodeCount >= 10 && RankSystem.Index(strongest.cap) < RankSystem.Index("SSS"),
                    "manual_xiaoshan_full" => !monthEnd && hero.breakthroughs.Contains("seclusion_houshan") &&
                        (RankSystem.Index(strongest.rank) >= RankSystem.Index("S") || hero.trainingMonths >= BalanceV1126c.Martial.manualTrainingMonths),
                    "duel_milestone_6" => MastersDefeated >= 6 && RankSystem.Index(strongest.cap) < RankSystem.Index("SSS"),
                    "mentor_master_return" => monthEnd && Year >= BalanceV1126c.Martial.masterReturnYear && Month == 1 &&
                        hero.trainingMonths >= BalanceV1126c.Martial.seclusionTrainingMonths,
                    _ => false
                };
                if (!eligible)
                    continue;
                var entry = RankSystem.Catalog.breakthroughs?.FirstOrDefault(value => value.id == step.breakthrough);
                var target = entry == null || entry.target == "martial" ? strongest :
                    Array.Find(hero.lines, value => value.id == entry.target);
                if (target == null)
                    continue;
                // General milestones cap at SS; only 藏經閣【門派傳承】 unlocks SSS.
                int normalMax = RankSystem.Index(RankSystem.NormalMaxCap);
                int curCap = RankSystem.Index(target.cap);
                int delta = entry?.capDelta ?? 1;
                if (curCap < normalMax)
                {
                    target.cap = RankSystem.At(Mathf.Min(normalMax, curCap + delta));
                    RankSystem.FlushProgress(target);
                }
                if (step.breakthrough == "duel_milestone_3") TrainLine(target, 15f);
                else if (step.breakthrough == "conquest_milestone_10") TrainLine(target, 18f);
                else if (step.breakthrough == "duel_milestone_6") TrainLine(target, 25f);
                hero.breakthroughs = hero.breakthroughs.Append(step.breakthrough).ToArray();
                string insight = TryRareInsight(HeroId, entry?.name ?? "武學精進", step.breakthrough == "mentor_master_return" ? "mentor" : null,
                    rewardTier: RankSystem.Index(target.rank) >= RankSystem.Index("A+") ? 3 : 2);
                return $"突破：{entry?.name ?? "武學精進"}　{target.rank}／{target.cap}" + RecordArt(entry?.art) +
                    (string.IsNullOrEmpty(insight) ? "" : "　" + insight);
            }
            return "";
        }
        internal void RecoverInjuries(string worker = null, int extra = 0)
        {
            var (hero, amount) = RecoveryAmount(worker);
            Protagonist.injury = Mathf.Max(0, Protagonist.injury - hero - extra);
            foreach (var member in Disciples)
                member.injury = Mathf.Max(0, member.injury - amount - extra);
        }

        internal static string AutoTitle(DiscipleData d)
        {
            if (d == null) return "門下弟子";
            switch (d.id)
            {
                case "spec_fugitive": return "飛石孤雛";
                case "spec_monk": return "掃階行者";
                case "spec_noble": return "出逃名媛";
                case "spec_blade": return "安西刀客";
                case "spec_doctor": return "青囊醫手";
                case "spec_smith": return "千錘神匠";
                case "spec_scholar": return "青衫狂士";
            }

            string bestLine = d.lines?
                .Where(line => line != null && !string.IsNullOrEmpty(line.id) && RankSystem.Index(line.rank) >= 0)
                .OrderByDescending(line => RankSystem.Index(line.rank))
                .Select(line => line.id)
                .FirstOrDefault();

            string[] pool = bestLine switch
            {
                "sword" => new[] { "青鋒少俠", "快劍新秀", "山門劍客", "寒鋒弟子" },
                "blade" => new[] { "橫刀悍客", "鐵膽刀手", "破風刀客", "冷刃壯士" },
                "fist" => new[] { "鐵掌新銳", "開碑拳手", "剛勁武徒", "赤拳好漢" },
                "polearm" => new[] { "銀槍衛士", "長矛驍客", "鐵槍新銳", "折衝槍手" },
                "hidden" => new[] { "飛針巧手", "流影暗手", "追風飛石", "玄翎奇徒" },
                "neigong" or "qinggong" => new[] { "踏雪輕俠", "清氣修士", "飛簷巧徒", "吐納門生" },
                "medicine" or "alchemy" => new[] { "百草藥童", "懸壺靈手", "丹爐學士", "青囊醫徒" },
                "forging" or "construction" => new[] { "爐火鐵匠", "百工巧匠", "精鋼鑄手", "營造妙手" },
                "farming" => new[] { "青禾耕士", "山疇農手", "勤墾門人", "田舍巧手" },
                "commerce" => new[] { "算盤才俊", "行商妙手", "籌策管事", "通商雅客" },
                "teaching" or "music" => new[] { "書劍雅士", "清音琴客", "講武助教", "文雅劍生" },
                _ => new[] { "山門新銳", "江湖客徒", "俠義門生", "青衿弟子" }
            };

            string key = d.id ?? d.name ?? "";
            int hash = 17;
            foreach (char ch in key) hash = unchecked(hash * 31 + ch);
            return pool[Math.Abs(hash) % pool.Length];
        }

        internal static string DisplayTitle(GameState state, DiscipleData d)
        {
            if (d == null) return "門下弟子";
            string t = string.IsNullOrWhiteSpace(d.title) ? AutoTitle(d) : d.title;
            if (state != null && t is "外門弟子" or "記名弟子" or "入門弟子" or "雜役" or "雜役弟子")
            {
                int grade = AssignmentSystem.Grade(state, d.id);
                if (grade >= 2) return AssignmentSystem.RankOf(state, d.id).Name;
                if (t is "入門弟子" or "記名弟子" or "雜役" or "雜役弟子") return AutoTitle(d);
            }
            return t;
        }
    }
}
