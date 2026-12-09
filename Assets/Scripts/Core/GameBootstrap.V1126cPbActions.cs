using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private string ActionPreview(ActionData action)
        {
            string detail = action.id switch
            {
                "council" when CouncilLocked(action) => "議事堂二級後才能整理門派紀錄。",
                "train" => $"全門各修習 1 路，基礎進度 +{BalanceV1126c.Martial.drillProgress}；授業 B 以上進度再 +{BalanceV1126c.Martial.teacherBonusPct}%",
                "study" => $"所選門人研讀 1 路，基礎進度 +{BalanceV1126c.Martial.practiceProgress}",
                "explore" => "武學奇遇與秘境入口分開判定。選人時可查成敗機率。",
                "lodge" => $"每月 1 次，弟子忠誠 +{GameState.LodgeLoyalty}、傷勢 −{GameState.LodgeHealing}",
                "medicine" => "主角與弟子傷勢下降，減幅依選派門人的醫術而定",
                "feast" => $"弟子忠誠 +{GameState.FeastLoyalty}；主角傷勢 −{state.RecoveryAmount(null).Hero + GameState.FeastExtraHealing}、弟子傷勢 −{state.RecoveryAmount(null).Members}",
                "decree" => $"弟子忠誠 +{GameState.DecreeLoyalty}",
                "forge_gear" => "鍛成裝備 1 件，選人時可查看各品級的機率",
                "gather_rumors" => $"下次奇遇的傳聞加成 {state.Story.rumorBonus:P0} → {state.NextRumorBonus:P0}，另有機會探得秘境",
                "talk" => "門中問敘，銀兩、糧食、聲望皆 +0",
                _ => action.summary
            };
            string numbers = ExpectedChanges(action, 1f);
            if (!string.IsNullOrEmpty(numbers))
                detail += "　基礎：" + numbers;
            string skill = AssignmentSystem.Relevance(action.id).Skill;
            if (skill != null && !RankSystem.IsCombat(skill))
                detail += $"　{EffectText.LineName(skill)}經驗 +{GameState.LifeXpForSkill(skill)}";
            return detail;
        }

        private string AssignedPreview(ActionData action, string worker)
        {
            var parts = new List<string> { ExpectedChanges(action, AssignmentSystem.Predict(state, action.id, worker).Quality) };
            if (action.id == "council")
                parts.Insert(0, $"花費 {TutorialAdvice.Cost(action)}　{action.summary}");
            if (action.id == "train")
            {
                var line = state.CurrentStudyLine(GameState.HeroId);
                float baseGain = state.DrillGain(worker);
                float heroGain = GameState.PracticeProgressFor(line, baseGain * state.StudyMultiplier(line?.id ?? ""));
                var gains = state.SparCandidates.Where(id => id != GameState.HeroId && !state.IsDispatched(id) && id != state.Story.delegateId)
                    .Select(id => GameState.PracticeProgressFor(state.CurrentStudyLine(id), baseGain)).DefaultIfEmpty(0).ToArray();
                parts.Add($"各自修習 1 路　主角進度 +{heroGain:0.#}／弟子 +{gains.Min():0.#}～{gains.Max():0.#}");
            }
            if (action.id == "study")
                parts.Add($"{state.StudyLabel(worker)}　進度 +{GameState.PracticeProgressFor(state.CurrentStudyLine(worker), state.TrainingGain(worker, state.CurrentStudyLine(worker), state.CurrentStudy(worker, out _))):0.#}");
            if (action.id == "medicine")
            {
                var heal = state.RecoveryAmount(worker);
                int visits = state.HasTech("craft1") ? 2 : 1;
                parts.Add($"主角傷勢 −{heal.Hero * visits}、弟子傷勢 −{heal.Members * visits}");
            }
            return string.Join("　", parts.Where(text => !string.IsNullOrEmpty(text)));
        }

        // v1129 X: per-旬 yield = base × quality × 1/3 with fractional carry (see GameState.V1129Xun.cs).
        private Yield AssignedYield(ActionData action, float quality, bool commit = false) =>
            state.ActionYield(action, quality, commit);

        /// <summary>v1129 X: expected per-旬 yield with one decimal (the carry makes the long-run average exact).</summary>
        private string ExpectedChanges(ActionData action, float quality)
        {
            var parts = new List<string>();
            void Add(string label, int value)
            {
                if (value == 0) return;
                float v = GameState.ExpectedActionYield(value, quality);
                parts.Add($"{label} {(v >= 0 ? "+" : "")}{v:0.#}");
            }
            var e = action.effect ?? new Yield();
            Add("銀兩", e.silver); Add("糧食", e.food); Add("材料", e.materials);
            int fame = state.ReputationEffect(AssignedYield(action, quality).reputation);
            if (e.reputation != 0)
                parts.Add($"本旬{(action.id == "medicine" ? "善名" : "中立名氣")} {fame:+0;-0;0}");
            return parts.Count == 0 ? "" : "每旬約 " + string.Join("、", parts);
        }

        private IEnumerable<string> DrillSect(string leader)
        {
            float gain = state.DrillGain(leader);
            foreach (string id in state.SparCandidates.Where(id => !state.IsDispatched(id) && id != state.Story.delegateId))
            {
                if (id == GameState.HeroId)
                {
                    var line = state.CurrentStudyLine(id);
                    string result = state.TrainMartial(id, fixedGain: gain * state.StudyMultiplier(line?.id ?? ""));
                    int breakthrough = result.IndexOf("突破：", StringComparison.Ordinal);
                    if (breakthrough >= 0) yield return result.Substring(breakthrough);
                }
                else state.PracticeMartial(id, gain);
            }
        }

        private Dictionary<(string Owner, string Stat), string> ActionSnapshot()
        {
            var readings = new Dictionary<(string Owner, string Stat), string>
            {
                [(null, "行動力")] = state.ActionPoints.ToString(), [(null, "銀兩")] = state.Silver.ToString(),
                [(null, "糧食")] = state.Food.ToString(), [(null, "聲望")] = state.Reputation.ToString(),
                [(null, "材料")] = state.Story.materials.ToString(), [(null, "傳聞加成")] = $"{state.Story.rumorBonus:P0}",
                [(null, "門人")] = state.Disciples.Count.ToString(), [(GameState.HeroId, "傷勢")] = state.Protagonist.injury.ToString()
            };
            foreach (var member in state.Disciples)
            {
                readings[(member.id, "忠誠")] = member.loyalty.ToString();
                readings[(member.id, "傷勢")] = member.injury.ToString();
            }
            foreach (var id in new[] { GameState.HeroId }.Concat(state.Disciples.Select(member => member.id)))
            {
                readings[(id, "本月餘次")] = AssignmentSystem.Remaining(state, id).ToString();
                foreach (var line in state.MemberLines(id).Where(line => line != null))
                {
                    bool martial = RankSystem.IsCombat(line.id);
                    float progress = martial ? line.progress : state.WorkPractice(id, line.id)?.xp ?? 0;
                    int max = martial ? GameState.MartialProgressMaxFor(line) : GameState.LifeProgressMaxFor(line);
                    bool atCap = !GameState.CanAdvance(line) && RankSystem.Index(line.rank) < RankSystem.Count - 1;
                    readings[(id, EffectText.LineName(line.id))] = atCap
                        ? $"{line.rank}／{line.cap}　蘊蓄 {progress:0.#}"
                        : $"{line.rank}／{line.cap}　{progress:0.#}／{max}";
                }
            }
            return readings;
        }

        private List<string> ActionChanges(Dictionary<(string Owner, string Stat), string> before) =>
            ActionSnapshot().Where(entry => before.TryGetValue(entry.Key, out var old) && old != entry.Value)
                .Select(entry =>
                {
                    var (owner, stat) = entry.Key;
                    string label = owner == null ? stat : $"{state.SparName(owner)}・{stat}";
                    return $"{label}　{before[entry.Key]} → {entry.Value}";
                }).ToList();

        private void ShowActionResult(string name, Dictionary<(string Owner, string Stat), string> before, string note,
            Action after = null, string speakerId = null, string spokenLine = null)
        {
            var changes = ActionChanges(before);
            // Default to advisor (軍師) if no specific worker was passed, so EVERY completed task report has a portrait.
            string effectiveId = !string.IsNullOrEmpty(speakerId) ? speakerId : state.FriendId;
            bool isHero = effectiveId == GameState.HeroId;
            string speakerName, speakerTitle, portraitId, gender;
            if (isHero)
            {
                speakerName = state.Protagonist.name;
                speakerTitle = "代掌門";
                portraitId = PortraitService.IdOrDefault(state.Protagonist.portrait, state.Protagonist.lookId);
                gender = state.Protagonist.gender;
            }
            else
            {
                var d = state.Disciples.FirstOrDefault(m => m.id == effectiveId);
                if (d != null)
                {
                    speakerName = d.name;
                    speakerTitle = d.title;
                    portraitId = PortraitService.IdOrDefault(d.portrait, d.id);
                    gender = d.gender ?? "男";
                }
                else
                {
                    var friend = StoryCharacters.FirstOrDefault(c => c.id == state.FriendId);
                    speakerName = friend?.name ?? "軍師";
                    speakerTitle = "門派軍師";
                    portraitId = state.FriendId;
                    gender = state.FriendId == "friend_m" ? "男" : "女";
                }
            }

            string line = !string.IsNullOrWhiteSpace(spokenLine) ? spokenLine
                : isHero ? (name.Contains("修習") ? "一番運功演練下來，氣息更見圓融，對武理又多了幾分體悟。" : $"「{name}」一事已親手處置妥當。")
                : $"回稟掌門，「{name}」一事已經辦妥，請掌門過目。";

            ui.ShowActionReport(name, speakerName, speakerTitle, portraitId, gender, line, note, changes, after);
        }

        private void OpenStudyOrders(string member, Action back)
        {
            var arts = state.TrainingManuals(member)
                .OrderByDescending(a => RankSystem.Index(a.tier))
                .ThenBy(a => a.name)
                .ToArray();
            var studying = state.CurrentStudy(member, out _);
            var memberLines = state.MemberLines(member);
            var skillLevels = state.MemberSkillLevels(member);
            ui.ShowCreation("指派修習", new[] { state.StudyLabel(member),
                arts.Length == 0 ? "尚無已習得的功法，可先修習基礎武學。" : "點選要優先精進的武學；撞到目前上限時仍可修習，心得將持續蘊蓄待突破後厚積薄發。" },
                new[] { ("恢復自選", (Action)(() => Select(null))), ("返回", back) }, null);
            foreach (var art in arts)
            {
                var line = memberLines.FirstOrDefault(entry => entry.id == art.category);
                bool canTrain = state.CanTrainArt(member, art);
                bool active = studying?.id == art.id;
                string shortLv = GameState.MartialArtShortLevel(art, memberLines, skillLevels);
                string detailLv = GameState.MartialArtDetailLevel(art, memberLines, skillLevels);
                string capHint = !GameState.CanAdvance(line) && canTrain ? "（續練蘊蓄，破境即發）" : "";
                string title = $"{GameState.MartialArtTierBadge(art)}{art.name}　{shortLv}{(active ? "　【修習中】" : "")}";
                string sub = $"{GameState.MartialLineProgress(line)}{capHint}{(string.IsNullOrEmpty(detailLv) ? "" : "　｜　" + detailLv)}";
                Action run = canTrain ? () => Select(art.id) : null;
                ui.CreationChoice(title, sub, null, run, icon: UiKit.SkillIcon(art.category),
                    hoverTip: () => ui.MartialArtTip(art, memberLines, state, member));
            }
            void Select(string id)
            {
                if (!state.AssignStudy(member, id)) return;
                if (!capturing) state.Save();
                back();
            }
        }
#if UNITY_EDITOR
        public static void AuditMartialArtTips()
        {
            var host = new GameObject("ARTTIP Bootstrap");
            host.SetActive(false);
            var game = host.AddComponent<GameBootstrap>();
            game.state = new GameState(GameData.Load());
            game.ui = new SectUI(() => { });
            var root = GameObject.Find("Sect UI");
            try
            {
                var state = game.state;
                var hero = state.Protagonist;
                var art = MartialArts.All.First(entry => entry.Combat && SkillMastery.Find(entry.id)?.cost == 1);
                hero.skills = new[] { art.id };
                hero.skillLevels = SkillMastery.InitCreationLevels(hero.skills);
                var line = state.MemberLines(GameState.HeroId).Single(entry => entry.id == art.category);
                line.rank = "B";
                line.cap = "A";
                LegacySystem.AddInventory(state.Story, GameState.StoredManualPrefix + art.id, 1);

                game.OpenStudyOrders(GameState.HeroId, () => { });
                Hover("study orders");
                game.ShowProtagonist();
                Hover("character page");
                game.ShowSectInventory(2);
                Hover("inventory");
                Debug.Log("ARTTIP PASS");

                void Hover(string page)
                {
                    Canvas.ForceUpdateCanvases();
                    var card = root.GetComponentsInChildren<TalentTipHover>()
                        .First(chip => chip.Text().StartsWith("【" + art.name + "】"));
                    card.OnPointerEnter(null);
                    var panel = root.GetComponentsInChildren<RectTransform>()
                        .Single(rect => rect.name == "屬性提示");
                    var text = panel.GetComponentInChildren<UnityEngine.UI.Text>().text;
                    var canvas = (RectTransform)panel.GetComponentInParent<Canvas>().rootCanvas.transform;
                    var corners = new Vector3[4];
                    panel.GetWorldCorners(corners);
                    if (!new[] { "效果：", "品階：", "下階：", "招式：" }.All(text.Contains) ||
                        !text.Contains(art.desc) ||
                        (page != "inventory" && (!text.Contains("目前第 3／10 級") || !text.Contains("下級："))) ||
                        panel.rect.width <= 0 || panel.rect.height <= 0 ||
                        panel.GetSiblingIndex() != panel.parent.childCount - 1 ||
                        corners.Any(corner => !canvas.rect.Contains(canvas.InverseTransformPoint(corner))))
                        throw new InvalidOperationException("ARTTIP " + page + " " + text);
                    card.OnPointerExit(null);
                    if (panel.gameObject.activeSelf) throw new InvalidOperationException("ARTTIP hover exit");
                }
            }
            finally
            {
                game.ui.CloseModal(force: true);
                DestroyImmediate(root);
                DestroyImmediate(host);
            }
        }
#endif
    }
}
