using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class StoryProgress
    {
        public WorkPracticePb[] workPracticePb = Array.Empty<WorkPracticePb>();
        public StudyOrderPb[] studyOrdersPb = Array.Empty<StudyOrderPb>();
        public int martialProgressScalePb;
    }

    [Serializable] public sealed class WorkPracticePb
    {
        public string member, skill;
        public int initialCap, tasks, xp;
    }

    [Serializable] public sealed class StudyOrderPb
    {
        public string member, art;
    }

    public sealed partial class GameState
    {
        internal static int MartialProgressMax => Mathf.Max(1, BalanceV1126c.Martial.progressMax);
        internal static int MartialProgressMaxFor(SkillLine line) => BalanceV1126c.ProgressMaxFor(RankSystem.Index(line?.rank));
        internal static int LifeProgressMax => Mathf.Max(1, BalanceV1126c.LifeSkill.xpPerLevel);

        internal static int LifeProgressMaxFor(SkillLine line) =>
            BalanceV1126c.LifeProgressMaxFor(RankSystem.Index(line?.rank));

        internal static int LifeXpForSkill(string skill)
        {
            int baseXp = Mathf.Max(1, BalanceV1126c.LifeSkill.xpPerTask);
            return skill is "construction" or "forging" ? baseXp * 2 : baseXp;
        }
        internal SkillLine[] MemberLines(string id) => (id == HeroId ? Protagonist.lines :
            Disciples.Find(member => member.id == id)?.lines) ?? Array.Empty<SkillLine>();
        internal SkillProgress[] MemberSkillLevels(string id) => (id == HeroId ? Protagonist.skillLevels :
            Disciples.Find(member => member.id == id)?.skillLevels) ?? Array.Empty<SkillProgress>();
        internal WorkPracticePb WorkPractice(string id, string skill) =>
            Story.workPracticePb?.FirstOrDefault(record => record?.member == id && record.skill == skill);

        internal void MigrateMartialProgress()
        {
            int previousScale = Story.martialProgressScalePb;
            if (previousScale == MartialProgressMax) return;
            // Earlier saves stored the fraction of a two-point martial experience tier.
            float ratio = MartialProgressMax / (float)(previousScale > 0 ? previousScale : 2);
            foreach (var line in MemberLines(HeroId).Concat(Disciples.SelectMany(member => MemberLines(member.id))))
                if (line != null && RankSystem.IsCombat(line.id))
                    line.progress = Mathf.Clamp(line.progress * ratio, 0, MartialProgressMax - .01f);
            Story.martialProgressScalePb = MartialProgressMax;
        }

        internal static bool CanAdvance(SkillLine line) => line != null &&
            RankSystem.Index(line.rank) < RankSystem.Index(line.cap);

        internal bool CanTrainLineFurther(string memberId, SkillLine line, MartialArt art = null)
        {
            if (line == null || !RankSystem.IsCombat(line.id)) return false;
            if (RankSystem.Index(line.rank) < RankSystem.Count - 1) return true;
            var levels = MemberSkillLevels(memberId);
            if (art != null && levels.Any(s => s != null && s.id == art.id && s.level < SkillMastery.MaxLevel))
                return true;
            return levels.Any(s => s != null && s.level < SkillMastery.MaxLevel &&
                (SkillMastery.Find(s.id)?.category == line.id || MartialArts.Find(s.id)?.category == line.id));
        }

        internal bool CanTrainArt(string memberId, MartialArt art)
        {
            if (art == null || !art.Combat) return false;
            var line = MemberLines(memberId).FirstOrDefault(entry => entry?.id == art.category);
            return CanTrainLineFurther(memberId, line, art);
        }

        internal void EnsureAllSkillLevels()
        {
            static SkillProgress[] SyncOwner(IEnumerable<MartialArt> arts, SkillLine[] lines, SkillProgress[] current)
            {
                var list = (current ?? Array.Empty<SkillProgress>()).Where(s => s != null && !string.IsNullOrEmpty(s.id)).ToList();
                var known = new HashSet<string>(list.Select(s => s.id));
                foreach (var art in arts)
                {
                    if (art == null || !art.Combat || !known.Add(art.id)) continue;
                    var line = lines?.FirstOrDefault(l => l?.id == art.category);
                    int lv = Mathf.Clamp(SkillMoveCatalog.LevelFromRank(line?.rank), 1, SkillMastery.MaxLevel);
                    list.Add(new SkillProgress { id = art.id, level = lv, mastered = lv >= SkillMastery.MaxLevel });
                }
                return list.ToArray();
            }

            Protagonist.skillLevels = SyncOwner(ProtagonistArts, Protagonist.lines, Protagonist.skillLevels);
            foreach (var d in Disciples)
            {
                if (d == null) continue;
                d.skillLevels = SyncOwner(ArtsOf(d), d.lines, d.skillLevels);
            }
        }

        internal static (int level, bool exact, bool mastered, float xp, int xpNeed, string sourceTag) MartialArtLevelInfo(
            MartialArt art, SkillLine[] lines, SkillProgress[] skillLevels)
        {
            if (art == null) return (0, false, false, 0f, 0, "");
            int cost = SkillMastery.Find(art.id)?.cost
                ?? (RankSystem.Index(art.tier) >= RankSystem.Index("A") ? 3 : RankSystem.Index(art.tier) >= RankSystem.Index("B") ? 2 : 1);
            var prog = skillLevels?.FirstOrDefault(e => e != null && e.id == art.id);
            if (prog != null)
            {
                int lv = Mathf.Clamp(prog.level, 1, SkillMastery.MaxLevel);
                int need = SkillMastery.XpForNextLevel(lv, cost);
                return (lv, true, lv >= SkillMastery.MaxLevel, prog.xp, need, "功法等級");
            }
            if (art.Combat)
            {
                var line = lines?.FirstOrDefault(l => l?.id == art.category);
                int lv = Mathf.Clamp(SkillMoveCatalog.LevelFromRank(line?.rank), 1, SkillMastery.MaxLevel);
                return (lv, false, lv >= SkillMastery.MaxLevel, 0f, 0, $"隨{EffectText.LineName(art.category)}品階");
            }
            return (0, false, false, 0f, 0, "");
        }

        internal static string MartialArtTierBadge(MartialArt art)
        {
            if (art == null || string.IsNullOrEmpty(art.tier)) return "";
            string hex = ColorUtility.ToHtmlStringRGB(Color.Lerp(RankSystem.Color(art.tier), Color.white, 0.25f));
            return $"<color=#{hex}>【{art.tier} 階】</color>";
        }

        internal static string MartialArtShortLevel(MartialArt art, SkillLine[] lines, SkillProgress[] skillLevels)
        {
            var info = MartialArtLevelInfo(art, lines, skillLevels);
            if (info.level > 0)
                return info.mastered ? $"第 {SkillMastery.MaxLevel}／{SkillMastery.MaxLevel} 級（圓滿）" : $"第 {info.level}／{SkillMastery.MaxLevel} 級";
            if (art?.category == "music") return "音律參悟";
            if (art != null && !art.Combat)
            {
                var ll = lines?.FirstOrDefault(l => l?.id == art.category);
                return ll != null ? $"{EffectText.LineName(art.category)} {ll.rank}／{ll.cap}" : $"{art.tier} 階";
            }
            return "未入門";
        }

        internal static string MartialArtDetailLevel(MartialArt art, SkillLine[] lines, SkillProgress[] skillLevels)
        {
            var info = MartialArtLevelInfo(art, lines, skillLevels);
            if (info.exact)
                return info.mastered ? $"功法已達 {SkillMastery.MaxLevel}／{SkillMastery.MaxLevel} 級圓滿" : $"第 {info.level}／{SkillMastery.MaxLevel} 級（經驗 {info.xp:0.#}／{info.xpNeed}）";
            if (info.level > 0)
                return info.mastered ? $"已達 {SkillMastery.MaxLevel}／{SkillMastery.MaxLevel} 級圓滿" : $"第 {info.level}／{SkillMastery.MaxLevel} 級（{info.sourceTag}）";
            return "";
        }

        internal int FlushLifeBank(string id, string skill)
        {
            if (string.IsNullOrEmpty(skill) || RankSystem.IsCombat(skill)) return 0;
            var line = MemberLines(id).FirstOrDefault(entry => entry?.id == skill);
            var record = WorkPractice(id, skill);
            if (line == null || record == null) return 0;
            int gained = 0;
            while (CanAdvance(line))
            {
                int need = LifeProgressMaxFor(line);
                if (record.xp < need) break;
                RankSystem.Shift(line, 1, false);
                record.xp -= need;
                gained++;
            }
            if (RankSystem.Index(line.rank) >= RankSystem.Count - 1)
                record.xp = Mathf.Min(record.xp, LifeProgressMaxFor(line) - 1);
            return gained;
        }

        internal void PracticeWork(string id, string skill)
        {
            if (skill == null || RankSystem.IsCombat(skill)) return;
            SyncProductionMastery(id);
            var line = MemberLines(id).FirstOrDefault(entry => entry?.id == skill);
            if (line == null) return;
            var record = WorkPractice(id, skill);
            if (record == null)
            {
                record = new WorkPracticePb { member = id, skill = skill, initialCap = RankSystem.Index(line.cap) };
                Story.workPracticePb = (Story.workPracticePb ?? Array.Empty<WorkPracticePb>()).Append(record).ToArray();
            }
            record.tasks++;
            float witFactor = AttributeSystem.StudyFactor(AssignmentSystem.Attribute(this, id, "wit"));
            float capGain = (skill is "construction" or "forging" ? 24f : 12f) * witFactor;
            RankSystem.AddLifeCapProgress(line, capGain);

            float gain = LifeXpForSkill(skill) *
                (id == HeroId ? StudyMultiplier(skill) : DiscipleProductionStudy(id, skill)) *
                witFactor;
            AdvanceProductionMastery(id, skill, gain);
            int whole = Mathf.FloorToInt(gain);
            if (UnityEngine.Random.value < gain - whole) whole++;
            record.xp += whole;
            FlushLifeBank(id, skill);
        }

        internal MartialArt CurrentStudy(string id, out bool assigned)
        {
            var lines = MemberLines(id);
            var arts = TrainingManuals(id);
            var order = Story.studyOrdersPb?.FirstOrDefault(entry => entry?.member == id);
            var manual = arts.FirstOrDefault(art => art.id == order?.art && CanTrainArt(id, art));
            assigned = manual != null;
            if (assigned) return manual;
            return arts.Where(CanStudy).OrderByDescending(art => id == HeroId && art.category == Protagonist.major)
                .ThenByDescending(art => RankSystem.Index(Line(art).rank))
                .ThenByDescending(art => RankSystem.Index(art.tier)).FirstOrDefault()
                ?? arts.Where(art => CanTrainArt(id, art)).OrderByDescending(art => id == HeroId && art.category == Protagonist.major)
                    .ThenByDescending(art => RankSystem.Index(Line(art)?.rank))
                    .ThenByDescending(art => RankSystem.Index(art.tier)).FirstOrDefault();

            SkillLine Line(MartialArt art) => lines.FirstOrDefault(line => line?.id == art.category);
            bool CanStudy(MartialArt art) => CanAdvance(Line(art));
        }

        internal SkillLine CurrentStudyLine(string id)
        {
            var lines = MemberLines(id);
            var art = CurrentStudy(id, out _);
            if (art != null) return lines.FirstOrDefault(line => line?.id == art.category);
            var major = id == HeroId ? RankSystem.Major(lines, Protagonist.major) : null;
            if (CanAdvance(major)) return major;
            var nextAdvance = lines.Where(line => RankSystem.IsCombat(line?.id) && CanAdvance(line))
                .OrderByDescending(line => RankSystem.Index(line.rank)).FirstOrDefault();
            if (nextAdvance != null) return nextAdvance;
            if (major != null && RankSystem.Index(major.rank) < RankSystem.Count - 1) return major;
            return lines.Where(line => RankSystem.IsCombat(line?.id) && RankSystem.Index(line.rank) < RankSystem.Count - 1)
                .OrderByDescending(line => RankSystem.Index(line.rank)).FirstOrDefault();
        }

        public bool AssignStudy(string memberId, string artId)
        {
            if (MemberLines(memberId).Length == 0) return false;
            if (!string.IsNullOrEmpty(artId))
            {
                var art = TrainingManuals(memberId).FirstOrDefault(entry => entry.id == artId);
                if (art == null || !CanTrainArt(memberId, art))
                    return false;
            }
            var orders = (Story.studyOrdersPb ?? Array.Empty<StudyOrderPb>()).Where(entry => entry?.member != memberId);
            if (!string.IsNullOrEmpty(artId)) orders = orders.Append(new StudyOrderPb { member = memberId, art = artId });
            Story.studyOrdersPb = orders.ToArray();
            return true;
        }

        public bool GrantManual(string memberId, string artId) =>
            GrantManual(memberId, MartialArts.Find(artId), out _);

        private bool GrantManual(string memberId, MartialArt art, out string refusal)
        {
            refusal = ManualReaderBlock(memberId, art);
            if (refusal != null) return false;
            var line = Array.Find(MemberLines(memberId), entry => entry?.id == art.category);
            if (line == null) return RecordRewardArt(art, memberId);
            // v1168: records the art only (no cap／rank +1); AssignStoredManual adds the claim XP afterwards.
            return memberId == HeroId
                ? RecordRewardArt(art, memberId)
                : LearnDiscipleArt(Disciples.Find(entry => entry.id == memberId), art.id, false).Length > 0;
        }

        private string ManualReaderBlock(string memberId, MartialArt art)
        {
            var member = Disciples.Find(entry => entry.id == memberId);
            if (art == null) return "找不到此秘笈對應的武藝，秘笈仍存庫房。";
            if (memberId != HeroId && member == null) return "找不到指定的領用成員，秘笈仍存庫房。";
            if (memberId == HeroId ? KnowsArt(art.id) : ArtsOf(member).Contains(art))
                return "此人已習得此藝，秘笈仍存庫房。";
            if (art.Combat && !MemberLines(memberId).Any(entry => entry?.id == art.category))
                return $"此人未習{EffectText.LineName(art.category)}，秘笈仍存庫房。";
            return null;
        }

        internal string StudyLabel(string id, bool compact = false)
        {
            var art = CurrentStudy(id, out bool assigned);
            var line = CurrentStudyLine(id);
            string prefix = compact ? "" : "修習中　";
            if (line == null) return prefix + "已達上限";
            string title = art?.name ?? $"基礎{EffectText.LineName(line.id)}";
            string lvTag = art != null ? $"（{MartialArtShortLevel(art, MemberLines(id), MemberSkillLevels(id))}）" : "";
            string prog = CanAdvance(line)
                ? $"{line.progress:0.#}／{MartialProgressMaxFor(line)}"
                : RankSystem.Index(line.rank) < RankSystem.Count - 1
                    ? (line.progress >= 0.1f ? $"蘊蓄 {line.progress:0.#}" : "達上限・續練蘊蓄")
                    : "已達極境";
            string mode = assigned ? "掌門指定" : "自選";
            return $"{prefix}{title}{lvTag}　{prog}{(compact ? "\n" : "　")}{mode}";
        }

        internal static string MartialLineProgress(SkillLine line) => line == null ? "已達極境" :
            $"{EffectText.LineName(line.id)} {line.rank}／{line.cap}　" +
            (CanAdvance(line) ? $"{line.progress:0.#}／{MartialProgressMaxFor(line)}"
                : RankSystem.Index(line.rank) < RankSystem.Count - 1
                    ? (line.progress >= 0.1f ? $"蘊蓄 {line.progress:0.#}" : "達上限・續練蘊蓄")
                    : "已達極境");

        // v1129 S: a disciple whose rank has reached its cap has no advanceable line (CurrentStudyLine → null), so drills
        // did nothing and the cap could never grow — sim disciples sat at C/C for 15 years. Fall back to the disciple's
        // best combat line still under 天生上限 A+, so the slow cap growth in PracticeMartialLine applies.
        internal string PracticeMartial(string id, float amount) => PracticeMartialLine(id, CurrentStudyLine(id) ?? (id == HeroId ? null :
            MemberLines(id).Where(line => RankSystem.IsCombat(line?.id) && RankSystem.Index(line.cap) < RankSystem.Index(RankSystem.CreationMaxCap))
                .OrderByDescending(line => RankSystem.Index(line.rank)).FirstOrDefault()), amount);

        private string PracticeMartialLine(string id, SkillLine line, float amount)
        {
            string before = MartialLineProgress(line);
            // v1129 S: disciples' cap grows slowly with practice (up to 天生上限 A+); the hero's cap grows in AdvanceHeroSkillLevel.
            if (id != HeroId && line != null && amount > 0 && BalanceV1126c.Martial.discipleCapXpPerExp > 0)
                RankSystem.AddCapProgress(line, amount * BalanceV1126c.Martial.discipleCapXpPerExp, RankSystem.Index(RankSystem.CreationMaxCap));
            TrainLine(line, amount / Mathf.Max(1, BalanceV1126c.Martial.drillProgress));
            if (line != null && !CanAdvance(line))
            {
                var order = Story.studyOrdersPb?.FirstOrDefault(entry => entry?.member == id);
                var orderedArt = MartialArts.Find(order?.art);
                if (orderedArt != null && orderedArt.category == line.id && !CanTrainArt(id, orderedArt))
                    AssignStudy(id, null);
            }
            string after = MartialLineProgress(line);
            return before == after ? after : $"{before} → {after}";
        }

        internal static float PracticeProgressFor(SkillLine line, float points) => CanAdvance(line)
            ? ProgressFor(line, points / Mathf.Max(1, BalanceV1126c.Martial.drillProgress)) : 0;

        // v1129 X: × TurnScale — 督促操練 can now run every 旬 (3× a month), so one drill gives a third of the monthly-era gain.
        // v1129 T: 修習進度 bonuses (聞鐘即起、傳道之才、劍／外功 tech) count for the drill too, as for 研讀 and 切磋.
        internal float DrillGain(string teacher) => TurnScale * BalanceV1126c.Martial.drillProgress *
            Mathf.Max(.1f, 1 + Story.trainBonusPct / 100f) *
            AssignmentSystem.Predict(this, "train", teacher).Quality *
            (1 + AssignmentSystem.RankOf(this, teacher).TeachingPct / 100f) *
            (AssignmentSystem.Skill(this, teacher, "teaching") >= RankSystem.Index("B")
                ? 1 + BalanceV1126c.Martial.teacherBonusPct / 100f : 1);
    }
}
