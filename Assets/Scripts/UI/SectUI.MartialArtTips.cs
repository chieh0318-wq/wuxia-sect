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
            GameState state = null, string member = null, Color? textColor = null)
        {
            var art = MartialArts.Find(name);
            var skillLevels = state != null && !string.IsNullOrEmpty(member) ? state.MemberSkillLevels(member) : null;
            string label = art == null ? name : $"{GameState.MartialArtTierBadge(art)}{art.name}　[{GameState.MartialArtShortLevel(art, lines, skillLevels)}]";
            AddLine(list, label, 19);
            var entryText = list.GetChild(list.childCount - 1).GetComponent<UnityEngine.UI.Text>();
            entryText.supportRichText = true;
            if (textColor.HasValue)
                entryText.color = textColor.Value;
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
            var ownerLevels = hero ? state.Protagonist.skillLevels
                : state?.Disciples.FirstOrDefault(d => d.id == member)?.skillLevels;
            var progress = ownerLevels?.FirstOrDefault(entry => entry?.id == art.id);
            bool hasProgress = progress != null || (hero && (state.Protagonist.skills?.Contains(art.id) ?? false));
            bool leveled = option != null && (hasProgress || creation);
            int level = leveled ? SkillMastery.LevelOf(progress == null ? null : new[] { progress }, art.id) : 0;
            var rows = new List<string>
            {
                $"【{art.name}】{art.tier} 階",
                $"效果：{(string.IsNullOrWhiteSpace(art.desc) ? "研習此門武學。" : art.desc)}",
                $"品階：{(line == null ? $"{EffectText.LineName(art.category)}　{art.tier} 階" : GameState.MartialLineProgress(line))}"
            };
            if (art.attributeBonus != 0)
                rows.Add("參悟屬性：" + AttributeSystem.FormatBonus(art.attribute, art.attributeBonus));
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
            else
            {
                var bonus = SkillMastery.Compute(null, null, new[] { art.id });
                var stats = new List<string>();
                Add("外功", bonus.FlatAttack); Add("內功", bonus.FlatQiPower);
                Add("氣血", bonus.FlatHp); Add("內力", bonus.FlatQi);
                Add("外防", bonus.FlatOuterDef); Add("內防", bonus.FlatInnerDef);
                Add("先手", bonus.Speed); Add("回氣", bonus.QiRegen);
                Add("閃避", 100 * bonus.Dodge, "%"); Add("命中", 100 * bonus.Hit, "%"); Add("暴擊", 100 * bonus.Crit, "%");
                if (stats.Count > 0) rows.Add("參悟加成：" + string.Join("、", stats));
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
                rows.Add(RankSystem.Index(line.rank) < RankSystem.Count - 1
                    ? $"下階：已達目前瓶頸（{line.cap}），續練心得將持續蘊蓄（已蓄 {line.progress:0.#}），突破上限後厚積薄發。"
                    : "下階：已達極境（SSS）。");
            else if (!leveled)
                rows.Add("下階：需有修習者才能估算進度。");

            var skills = (martialTipCatalog ??= new BattleCatalog()).Skills;
            var moves = new[] { art.move }.Concat(art.techniques ?? Array.Empty<string>())
                .Where(id => !string.IsNullOrEmpty(id)).Distinct()
                .Select(id => skills.TryGetValue(id, out var move)
                    ? (string.IsNullOrEmpty(move.element) ? move.label : $"[{move.element}]{move.label}") : id).ToList();
            int moveLevel = leveled ? level : art.category == "music"
                ? (state != null && ((hero && state.KnowsArt(art.id)) || (!hero && member != null && state.ArtsOf(state.Disciples.Find(d => d.id == member)).Contains(art))) ? 4 : 0)
                : SkillMoveCatalog.LevelFromRank(line?.rank);
            if (!leveled && art.Combat && art.category != "music" && moveLevel > 0)
                rows.Add($"目前第 {moveLevel}／{SkillMastery.MaxLevel} 級（隨{EffectText.LineName(art.category)}品階提升）");
            var tiers = SkillMoveCatalog.MovesFor(art.category);
            if (moves.Count > 0)
                rows.Add("本門專招：" + string.Join("、", moves.Distinct()));
            if (tiers.Count > 0)
            {
                rows.Add("招式解鎖路線：");
                foreach (var move in tiers.OrderBy(m => m.unlockLv))
                {
                    bool unlocked = move.unlockLv <= moveLevel;
                    bool evolved = move.evolveAllAtLv > 0 && move.evolveAllAtLv <= moveLevel;
                    string scope = (move.all || evolved) ? "群體" : "單體";
                    string evolveNote = move.evolveAllAtLv > 0 && !evolved ? $"（第{move.evolveAllAtLv}級轉群體）" : "";
                    string status = unlocked ? "✔" : "🔒";
                    string elem = string.IsNullOrEmpty(move.element) ? "" : $"[{move.element}] ";
                    rows.Add($"{status} 第{move.unlockLv}級　{elem}{move.label}〔{scope}・×{move.power:0.##}〕{evolveNote}");
                }
            }
            else if (moves.Count == 0)
            {
                rows.Add("招式：尚無記載");
            }
            return string.Join("\n", rows);
        }
    }
}
