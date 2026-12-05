using System;
using System.Collections.Generic;
using System.Linq;

namespace Wuxia
{
    public sealed partial class GameState
    {
        private IEnumerable<string> WorkerArtIds(string worker) => worker == HeroId
            ? Protagonist.arts ?? Array.Empty<string>()
            : Disciples.Find(member => member.id == worker)?.learnedArts ?? Array.Empty<string>();

        internal bool HasProductionManual(string worker, string id) => !string.IsNullOrEmpty(worker) && WorkerArtIds(worker).Contains(id);

        internal float WorkerProductionBonus(string worker, string category)
        {
            var ids = WorkerArtIds(worker);
            if (worker == HeroId) ids = ids.Concat(Protagonist.skills ?? Array.Empty<string>());
            return SkillMastery.ProductionBonus(category, ids, WorkerSkillLevels(worker));
        }

        private SkillProgress[] WorkerSkillLevels(string worker) => worker == HeroId
            ? Protagonist.skillLevels : Disciples.Find(member => member.id == worker)?.skillLevels;

        private void SyncProductionMastery(string worker)
        {
            var levels = WorkerSkillLevels(worker) ?? Array.Empty<SkillProgress>();
            var additions = WorkerArtIds(worker).Distinct().Select(SkillMastery.Find)
                .Where(option => option != null && option.cost > 0 && !RankSystem.IsCombat(option.category) &&
                    (worker != HeroId || !(Protagonist.skills?.Contains(option.id) ?? false)) &&
                    !levels.Any(progress => progress?.id == option.id)).ToArray();
            if (additions.Length == 0) return;

            var newLevels = SkillMastery.InitCreationLevels(additions.Select(option => option.id));
            var combined = levels.Concat(newLevels).ToArray();
            if (worker == HeroId)
                Protagonist.skillLevels = combined;
            else
                Disciples.Find(member => member.id == worker).skillLevels = combined;

            foreach (var progress in newLevels.Where(progress => progress.mastered))
                ApplySkillMasteryEffects(worker, SkillMastery.Find(progress.id));
        }

        private void ApplySkillMasteryEffects(string worker, CreationOption option) =>
            ApplyEffects(worker == HeroId ? option.effects : option.effects?.Where(effect => effect?.key != "studyPct").ToArray(), worker);

        private void AdvanceProductionMastery(string worker, string skill, float experience)
        {
            var target = (WorkerSkillLevels(worker) ?? Array.Empty<SkillProgress>())
                .Where(progress => progress != null && progress.level < SkillMastery.MaxLevel)
                .Select(progress => (prog: progress, opt: SkillMastery.Find(progress.id)))
                .Where(entry => entry.opt != null && entry.opt.cost > 0 && entry.opt.category == skill)
                .OrderByDescending(entry => entry.opt.cost)
                .FirstOrDefault();
            AdvanceSkillLevel(target.prog, target.opt, experience, worker);
        }

        private float DiscipleProductionStudy(string worker, string skill) =>
            1f + (WorkerSkillLevels(worker) ?? Array.Empty<SkillProgress>())
                .Where(progress => progress?.mastered == true)
                .Select(progress => SkillMastery.Find(progress.id))
                .Where(option => option != null && option.cost > 0 && option.category == skill)
                .SelectMany(option => option.effects ?? Array.Empty<GameEffect>())
                .Where(effect => effect?.key == "studyPct" && effect.@ref == skill)
                .Sum(effect => effect.value) / 100f;

        internal float FarmingManualQuality(string worker) =>
            HasProductionManual(worker, "ss_jiurang") ? 2 * AttributeSystem.WorkQualityRankStep :
            HasProductionManual(worker, "s_yinquan") ? AttributeSystem.WorkQualityRankStep : 0f;

        private float ConstructionManualFactor(string worker) =>
            HasProductionManual(worker, "ss_tiangong") ? 0.85f :
            HasProductionManual(worker, "s_gongliang") ? 0.90f : 1f;

        private float CommerceManualRate()
        {
            string specialist = SpecialistForSkill("commerce");
            if (string.IsNullOrEmpty(specialist) || IsDispatched(specialist) || specialist == Story.delegateId)
                return 0f;

            // The commerce post qualifies the buildings. The existing commerce production pool
            // supplies the best available manual once for that settlement.
            var workers = Disciples.Select(member => member.id).Where(id => id != Story.delegateId).Prepend(HeroId)
                .Where(id => !IsDispatched(id) && MemberLines(id).Any(line => line?.id == "commerce")).ToArray();
            return workers.Any(id => HasProductionManual(id, "ss_shanhai")) ? 0.25f :
                workers.Any(id => HasProductionManual(id, "s_dazong")) ? 0.15f : 0f;
        }
    }
}
