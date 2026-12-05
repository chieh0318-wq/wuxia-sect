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
            if (!hero) return practice;
            string skillNotice = AdvanceHeroSkillLevel(line.id, experience);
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
        private string AdvanceHeroSkillLevel(string category, float experience)
        {
            if (experience <= 0f || string.IsNullOrEmpty(category)) return "";
            if (Protagonist.skillLevels == null || Protagonist.skillLevels.Length == 0)
                Protagonist.skillLevels = SkillMastery.InitCreationLevels(Protagonist.skills);
            var line = Array.Find(Protagonist.lines ?? Array.Empty<SkillLine>(), l => l?.id == category);
            if (line != null && RankSystem.Index(line.cap) < RankSystem.Index(RankSystem.NormalMaxCap))
                RankSystem.AddCapProgress(line, experience * BalanceV1126c.Martial.capXpPerExp, RankSystem.Index(RankSystem.NormalMaxCap));

            var target = Protagonist.skillLevels
                .Where(s => s != null && s.level < SkillMastery.MaxLevel)
                .Select(s => (prog: s, opt: SkillMastery.Find(s.id)))
                .Where(x => x.opt != null && x.opt.category == category)
                .OrderByDescending(x => x.opt.cost)
                .FirstOrDefault();
            if (target.prog == null) return "";

            return AdvanceSkillLevel(target.prog, target.opt, experience);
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

        private string AdvanceSkillLevel(SkillProgress prog, CreationOption opt, float experience, string worker = HeroId)
        {
            if (prog == null || opt == null || prog.level >= SkillMastery.MaxLevel || experience <= 0f) return "";
            int before = prog.level;
            // v1129: experience is already ~35-60 per session; scale cleanly (~1.1x) so 1-10 leveling spans multiple turns.
            prog.xp += experience * BalanceV1126c.Martial.skillXpPerExp;
            while (prog.level < SkillMastery.MaxLevel)
            {
                int need = SkillMastery.XpForNextLevel(prog.level, opt.cost);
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
                    ApplySkillMasteryEffects(worker, opt);
                    string reward = string.Join("・", (opt.effects ?? Array.Empty<GameEffect>()).Select(e => EffectText.Describe(e)).Where(s => s.Length > 0));
                    return $"【{opt.name}】修至十重圓滿！" + (reward.Length > 0 ? $"獲得滿級獎勵：{reward}" : "");
                }
            }
            return prog.level > before ? $"【{opt.name}】精進至第 {prog.level}／{SkillMastery.MaxLevel} 級" : "";
        }

        internal float TrainingGain(string worker, SkillLine line, MartialArt art)
        {
            if (!CanAdvance(line)) return 0;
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
            if (line == null || RankSystem.Index(line.rank) >= RankSystem.Index(line.cap))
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
                    break;
                }
                gained += need;
                left -= need / perUnit;
                line.progress = 0;
                RankSystem.Shift(line, 1, false);
            }
            if (RankSystem.Index(line.rank) >= RankSystem.Index(line.cap))
                line.progress = Mathf.Min(line.progress, ProgressMaxFor(line) - 1);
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
            string rare = TryRareInsight(worker, entry.name, id == "mentor_master_return" ? "mentor" : null);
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
                    target.cap = RankSystem.At(Mathf.Min(normalMax, curCap + delta));
                if (step.breakthrough == "duel_milestone_3") TrainLine(target, 15f);
                else if (step.breakthrough == "conquest_milestone_10") TrainLine(target, 18f);
                else if (step.breakthrough == "duel_milestone_6") TrainLine(target, 25f);
                hero.breakthroughs = hero.breakthroughs.Append(step.breakthrough).ToArray();
                string insight = TryRareInsight(HeroId, entry?.name ?? "武學精進", step.breakthrough == "mentor_master_return" ? "mentor" : null);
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
    }
}
