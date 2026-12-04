using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        private BattleCatalog martialTipCatalog;

        internal void MartialArtListEntry(RectTransform list, string name, SkillLine[] lines,
            GameState state = null, string member = null)
        {
            var art = MartialArts.Find(name);
            AddLine(list, art?.name ?? name, 19);
            if (art != null)
                TalentChip((RectTransform)list.GetChild(list.childCount - 1),
                    () => MartialArtTip(art, lines, state, member), clickable: false);
        }

        internal string MartialArtTip(MartialArt art, SkillLine[] lines, GameState state = null,
            string member = null, bool creation = false)
        {
            var line = lines?.FirstOrDefault(entry => entry?.id == art.category);
            var option = SkillMastery.Find(art.id);
            bool hero = state != null && member == GameState.HeroId;
            bool selectedSkill = hero && (state.Protagonist.skills?.Contains(art.id) ?? false);
            var progress = selectedSkill ? state.Protagonist.skillLevels?.FirstOrDefault(entry => entry?.id == art.id) : null;
            bool leveled = option != null && (selectedSkill || creation);
            int level = leveled ? SkillMastery.LevelOf(progress == null ? null : new[] { progress }, art.id) : 0;
            var rows = new List<string>
            {
                $"【{art.name}】{art.tier} 階",
                $"效果：{(string.IsNullOrWhiteSpace(art.desc) ? "研習此門武學。" : art.desc)}",
                $"品階：{(line == null ? EffectText.LineName(art.category) + " 未知" : GameState.MartialLineProgress(line))}"
            };
            if ((hero || member == null) && art.attributeBonus != 0)
                rows.Add("掌門參悟秘笈：" + AttributeSystem.FormatBonus(art.attribute, art.attributeBonus));
            if (leveled)
            {
                string bonus = SkillMastery.DescribePerLevel(option);
                if (bonus.Length > 0) rows.Add("功法加成：" + bonus);
                string mastery = EffectText.Describe(option.effects);
                if (mastery.Length > 0) rows.Add("十級圓滿：" + mastery);
                float xp = progress?.xp ?? 0f;
                rows.Add($"{(creation ? "開局" : "目前")}第 {level}／{SkillMastery.MaxLevel} 級" +
                    (level == SkillMastery.MaxLevel ? "（圓滿）" : $"（經驗 {xp:0.##}）"));
                if (level < SkillMastery.MaxLevel)
                    rows.Add($"下級：再需 {Mathf.Max(0, SkillMastery.XpForNextLevel(level, option.cost) - xp):0.##} 經驗，獲得上述每級加成。");
            }
            else if (hero || member == null)
            {
                var bonus = SkillMastery.Compute(null, null, new[] { art.id });
                var stats = new List<string>();
                Add("外功", bonus.FlatAttack); Add("內功", bonus.FlatQiPower);
                Add("氣血", bonus.FlatHp); Add("內力", bonus.FlatQi);
                Add("外防", bonus.FlatOuterDef); Add("內防", bonus.FlatInnerDef);
                Add("先手", bonus.Speed); Add("回氣", bonus.QiRegen);
                Add("閃避", 100 * bonus.Dodge, "%"); Add("命中", 100 * bonus.Hit, "%"); Add("暴擊", 100 * bonus.Crit, "%");
                if (stats.Count > 0) rows.Add("掌門參悟加成：" + string.Join("、", stats));
                void Add(string name, float value, string suffix = "")
                {
                    if (value != 0) stats.Add($"{name} +{value:0.##}{suffix}");
                }
            }
            if (state != null && member != null && state.ManualExperience(member, art) is { } practice)
                rows.Add($"秘笈累積修習經驗 {practice.experience:0.##}");
            if (GameState.CanAdvance(line))
                rows.Add($"下階：{RankSystem.At(RankSystem.Index(line.rank) + 1)} 階尚需 " +
                    $"{Mathf.Max(0, GameState.MartialProgressMaxFor(line) - line.progress):0.##} 品階進度。");
            else if (line != null)
                rows.Add("下階：已達潛力上限，須先提高上限。");
            else if (!leveled)
                rows.Add("下階：需有修習者才能估算進度。");

            var skills = (martialTipCatalog ??= new BattleCatalog()).Skills;
            var moves = new[] { art.move }.Concat(art.techniques ?? Array.Empty<string>())
                .Where(id => !string.IsNullOrEmpty(id)).Distinct()
                .Select(id => skills.TryGetValue(id, out var move) ? move.label : id).ToList();
            int moveLevel = leveled ? level : art.category == "music" ? 0 : SkillMoveCatalog.LevelFromRank(line?.rank);
            var tiers = SkillMoveCatalog.MovesFor(art.category);
            moves.AddRange(tiers.Where(move => move.unlockLv <= moveLevel).Select(move =>
                $"{move.label}〔{(move.all || (move.evolveAllAtLv > 0 && move.evolveAllAtLv <= moveLevel) ? "群體" : "單體")}〕"));
            rows.Add("招式：" + (moves.Count == 0 ? "尚無記載" : string.Join("、", moves.Distinct())));
            int next = tiers.SelectMany(move => new[] { move.unlockLv, move.evolveAllAtLv })
                .Where(required => required > moveLevel).DefaultIfEmpty(0).Min();
            if (next > 0 && (leveled || (line != null && art.category != "music")))
            {
                var added = tiers.Where(move => move.unlockLv == next || move.evolveAllAtLv == next)
                    .Select(move => move.label + (move.evolveAllAtLv == next ? "（轉為群體）" : ""));
                rows.Add($"招式第 {next} 級：{string.Join("、", added)}" + (leveled ? "" : "（隨品階解鎖）"));
            }
            return string.Join("\n", rows);
        }
    }
}
