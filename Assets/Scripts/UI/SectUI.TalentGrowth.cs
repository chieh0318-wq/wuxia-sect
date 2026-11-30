using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        internal void ShowTalentGrowth(GameState state, Action back, string focusedOffer = null)
        {
            var cfg = GameState.TalentGrowth;
            var owned = state.OwnedTalentsOf(GameState.HeroId).Where(id => !TalentRules.Innate.Contains(id)).ToArray();
            var pending = state.PendingHeroTalents;
            string header = $"已握 {owned.Length}／{state.HeroTalentCap}　｜　{state.NextHeroTalentCap}";
            ShowCreation("主角・天賦修行", new[] { header }, new[] { ("返回主角", back) }, null);

            void Refresh() => ShowTalentGrowth(state, back);
            void Commit(Func<bool> change)
            {
                if (change()) state.Save();
                Refresh();
            }

            if (focusedOffer != null && pending.Contains(focusedOffer))
            {
                string name = TalentTips.Name(focusedOffer);
                SectionBanner($"◆ 新悟待定・{name}", KoeiUiKit.CrimsonMid);
                bool canAccept = state.CanAcceptHeroTalent(focusedOffer);
                string note = canAccept ? "" : state.HeroTalentCount >= state.HeroTalentCap
                    ? "\n天賦格已滿，可先取代或散功。" : "\n目前無法放進空格，可查看相容的取代選項。";
                GrowthCard("收下新悟", TalentDescription(focusedOffer) + note,
                    canAccept ? "收下" : null,
                    () => Commit(() => state.AcceptHeroTalent(focusedOffer)), accent: true);
                foreach (string old in owned.Where(id => state.CanAcceptHeroTalent(focusedOffer, id)))
                {
                    string previous = TalentTips.Name(old);
                    GrowthCard($"失去【{previous}】，取得【{name}】",
                        $"失去：{TalentDescription(old, lastingOnly: true)}\n取得：{TalentDescription(focusedOffer)}",
                        "確認替換", () => Commit(() => state.AcceptHeroTalent(focusedOffer, old)));
                }
                GrowthCard("保留新悟，稍後再選", "可先遺忘舊天賦，騰出空格後再收下。", "返回天賦", Refresh);
                bool mentor = state.IsPendingMentorTalent(focusedOffer);
                GrowthCard(mentor ? "放棄這個師門候選" : "放棄新悟",
                    mentor ? "可回到候選清單選擇其他師門天賦。" : "日後符合條件仍有機會領悟。",
                    "確認放棄", () =>
                    {
                        state.ResolveHeroTalentOffer(focusedOffer, !mentor);
                        state.Save();
                        Refresh();
                    });
                return;
            }

            if (pending.Length > 0)
            {
                SectionBanner("◆ 新悟待定", KoeiUiKit.CrimsonMid);
                foreach (string id in pending)
                {
                    bool mentor = state.IsPendingMentorTalent(id);
                    GrowthCard($"【{TalentTips.Name(id)}】" + (mentor ? "・師門候選（擇一）" : ""),
                        TalentDescription(id), "查看選擇", () => ShowTalentGrowth(state, back, id), accent: true);
                }
            }

            SectionBanner($"◆ 已握 {owned.Length}／{state.HeroTalentCap}", KoeiUiKit.IndigoDeep);
            foreach (string tid in owned)
            {
                var opt = TalentTips.Find(tid);
                string name = TalentTips.Name(tid);
                string desc = TalentDescription(tid, lastingOnly: true);
                var upg = (cfg.upgrades ?? Array.Empty<TalentUpgradeRule>())
                    .FirstOrDefault(u => u.fromId == tid && !state.HasTalent(GameState.HeroId, u.toId));
                if (upg != null)
                {
                    bool ready = state.MeetsUpgradeRule(GameState.HeroId, upg);
                    string next = TalentTips.Name(upg.toId);
                    string progress = state.ProgressText(GameState.HeroId, upg.heroSkillId ?? upg.skillId,
                        upg.heroMinRank ?? upg.minRank, null, 0, null, 0);
                    GrowthCard($"【{name}】→【{next}】", $"{progress}\n取得：{TalentDescription(upg.toId)}",
                        ready ? "查看進階" : null, () =>
                        {
                            ShowCreation("確認天賦進階",
                                new[] { $"失去【{name}】　{desc}", $"取得【{next}】　{TalentDescription(upg.toId)}" },
                                new[] { ("暫不進階", (Action)Refresh), ("確認取代", () =>
                                    Commit(() => state.HeroUpgradeTalent(tid, upg.toId))) }, null);
                        }, accent: ready);
                }
                var flaw = (cfg.cleanseNegative ?? Array.Empty<TalentCleanseRule>()).FirstOrDefault(c => c.flawId == tid);
                string detail = flaw != null ? $"{desc}\n洗除條件：{flaw.hint}" : desc;
                bool canForget = state.CanForgetHeroTalent(tid);
                GrowthCard($"【{name}】{(opt != null ? TalentTips.Rarity(opt) : "")}", detail,
                    canForget ? (flaw != null ? "洗除缺陷" : "散功遺忘") : null, () =>
                {
                    ShowCreation("確認散功遺忘",
                        new[] { $"移除【{name}】與持續效果，空出一格。", desc, "不消耗行動力或銀兩。創角限定傳說遺忘後無法再取得。" },
                        new[] { ("保留天賦", (Action)Refresh), ("確認遺忘", () => Commit(() => state.HeroForgetTalent(tid))) }, null);
                });
            }

            SectionBanner("◆ 傳說天賦", KoeiUiKit.IndigoDeep);
            foreach (var legend in TalentRules.All.Where(t => t.rarity == "legendary"))
            {
                string status = state.HasTalent(GameState.HeroId, legend.id) ? "已持有"
                    : pending.Contains(legend.id) ? "新悟待定"
                    : legend.legendClass == "creationOnly" ? "僅創角可選"
                    : state.HeroTalentUnlocked(legend) ? "已達解鎖條件" : "尚未解鎖";
                string unlock = legend.unlockHint ?? (legend.legendClass == "ongoing" ? "創角可選，總體戰力 S 起可由機緣領悟" : "創角限定");
                GrowthCard($"【{legend.name}】{status}", $"{unlock}\n{TalentDescription(legend.id)}", null, null);
            }

            string TalentDescription(string id, bool lastingOnly = false)
            {
                var option = TalentTips.Find(id);
                if (option == null) return "";
                if (!string.IsNullOrEmpty(option.heroSummary)) return option.heroSummary;
                if (option.modifiers?.Length > 0 && !string.IsNullOrEmpty(option.summary)) return option.summary;
                var effects = option.effects ?? Array.Empty<GameEffect>();
                string numbers = EffectText.Describe(lastingOnly ? effects.Where(GameState.IsLastingTalentEffect) : effects);
                if (!string.IsNullOrEmpty(numbers)) return numbers;
                return lastingOnly && effects.Length > 0 ? "既得的一次性收益會保留。" : option.summary ?? option.desc ?? "";
            }

            // ── 3. Common Talent Growth Roadmap ──
            SectionBanner("◆ 可領悟通用天賦（歷練達標後每旬有機率頓悟）", KoeiUiKit.IndigoDeep);
            var unlearned = (cfg.commonLearn ?? Array.Empty<TalentLearnRule>())
                .Where(r => !state.HasTalent(GameState.HeroId, r.talentId))
                .OrderByDescending(r => state.MeetsLearnRule(GameState.HeroId, r) ? 100 : state.TalentActivityCount(GameState.HeroId, r.activity))
                .Take(8)
                .ToArray();
            foreach (var rule in unlearned)
            {
                var opt = TalentTips.Find(rule.talentId);
                string tName = opt?.name ?? rule.talentId;
                string desc = opt != null ? (opt.summary ?? opt.desc ?? "") : "";
                bool met = state.MeetsLearnRule(GameState.HeroId, rule);
                string prog = state.ProgressText(GameState.HeroId, rule.skillId, rule.minRank, rule.attrKey, rule.minAttr, rule.activity, rule.minCount);
                string tag = met ? "【已達標・靜待每旬頓悟】" : $"【進行中：{prog}】";
                GrowthCard($"【{tName}】{desc}　{tag}", $"條件：{rule.hint}", null, null, accent: met);
            }

            void SectionBanner(string title, Color bg)
            {
                var row = CreationRow("天賦分區", 40);
                var img = row.gameObject.AddComponent<Image>();
                img.color = bg;
                KoeiUiKit.AddKoeiCorners(row, 8, 1.5f, KoeiUiKit.GoldLine);
                var lbl = Label(row, title, 21, TextAnchor.MiddleLeft);
                lbl.font = UiKit.Font("Titles", font);
                lbl.color = KoeiUiKit.GoldBright;
                Anchor(lbl.rectTransform, Vector2.zero, Vector2.one, new(16, 0), new(-16, 0));
            }

            void GrowthCard(string title, string detail, string actionLabel, Action actionRun, bool accent = false)
            {
                bool hasBtn = !string.IsNullOrEmpty(actionLabel) && actionRun != null;
                int linesCount = detail.Count(c => c == '\n') + 1;
                float h = 82 + (linesCount - 1) * 26;
                var row = CreationRow("天賦條目", h);
                var bg = row.gameObject.AddComponent<Image>();
                bg.color = accent ? new Color(0.145f, 0.130f, 0.195f, 0.94f) : KoeiUiKit.IndigoButton;
                KoeiUiKit.AddKoeiCorners(row, 10, 1.6f, accent ? KoeiUiKit.GoldBright : KoeiUiKit.GoldLine);
                if (accent) UiKit.AccentStripe(row, KoeiUiKit.GoldBright, 5);

                float rightPad = hasBtn ? -210 : -16;
                var tLbl = Label(row, title, 20, TextAnchor.MiddleLeft);
                tLbl.font = UiKit.Font("Names", font);
                tLbl.color = accent ? KoeiUiKit.GoldBright : KoeiUiKit.Ivory;
                Anchor(tLbl.rectTransform, new(0, 1), new(1, 1), new(18, -36), new(rightPad, -6));

                var dLbl = Label(row, detail, 17, TextAnchor.UpperLeft);
                dLbl.color = KoeiUiKit.IvoryMuted;
                dLbl.resizeTextForBestFit = false;
                Anchor(dLbl.rectTransform, Vector2.zero, Vector2.one, new(18, 6), new(rightPad, -36));

                if (hasBtn)
                {
                    var btn = Button(row, actionLabel, actionRun);
                    StyleKoeiButton(btn, accent);
                    Anchor(btn, new(1, 0.5f), new(1, 0.5f), new(-196, -24), new(-14, 24));
                }
            }
        }
    }
}
