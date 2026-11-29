using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace Wuxia
{
    public sealed partial class SectUI
    {
        /// <summary>
        /// Koei Shinsei style 「天賦修行」 screen for the protagonist:
        /// 1. Pending replacement ("散功易悟") when 8/8 full and a new talent was enlightened
        /// 2. Owned talents (X/8) with live in-place upgrade chains & negative flaw cleansing
        /// 3. Common talent growth roadmap showing logical conditions & live progress
        /// </summary>
        internal void ShowTalentGrowth(GameState state, Action back)
        {
            var cfg = GameState.TalentGrowth;
            var owned = state.OwnedTalentsOf(GameState.HeroId);
            string pending = state.PendingHeroTalentId;
            string header = $"已握天賦 {owned.Length}／{cfg.heroMaxTalents} 格　｜　歷練達標後每旬有機率領悟通用天賦，同源天賦可原地進階（不佔新格），負面缺陷亦可克服洗除。";
            ShowCreation("主角・天賦修行", new[] { header }, new[] { ("返回主角", back) }, null);

            // ── 1. Pending Replacement Banner (散功易悟) ──
            if (!string.IsNullOrEmpty(pending))
            {
                var pOpt = TalentTips.Find(pending);
                SectionBanner($"◆ 【靈光乍現・散功易悟】新悟天賦：{pOpt?.name ?? pending}", KoeiUiKit.CrimsonMid);
                string pDesc = pOpt != null ? (pOpt.summary ?? pOpt.desc ?? "") : "";
                GrowthCard($"新悟【{pOpt?.name ?? pending}】（{pDesc}）",
                    "天賦已滿 8 格。可點選下方任一非傳說舊天賦將其替換，或選擇放棄此次新悟。",
                    "放棄新悟", () =>
                    {
                        state.SetPendingHeroTalent(null);
                        ShowTalentGrowth(state, back);
                    }, accent: false);
            }

            // ── 2. Owned Talents + In-Place Upgrade + Flaw Cleansing ──
            SectionBanner($"◆ 已握天賦（{owned.Length}／{cfg.heroMaxTalents}）", KoeiUiKit.IndigoDeep);
            if (owned.Length == 0)
            {
                GrowthCard("尚未持有創角或後天領悟之天賦", "多參與修練、督造、經商、外交與實戰，每旬皆有機會領悟通用天賦。", null, null);
            }
            foreach (string tid in owned)
            {
                var opt = TalentTips.Find(tid);
                string tName = opt?.name ?? tid;
                string rarity = opt != null ? TalentTips.Rarity(opt) : "常見";
                string desc = opt != null ? (opt.summary ?? opt.desc ?? "") : "";
                bool isLegendary = opt?.rarity == "legendary";
                bool isNegative = (opt?.cost ?? 0) < 0;

                var upg = (cfg.upgrades ?? Array.Empty<TalentUpgradeRule>()).FirstOrDefault(u => u.fromId == tid && !state.HasTalent(GameState.HeroId, u.toId));
                var flaw = isNegative ? (cfg.cleanseNegative ?? Array.Empty<TalentCleanseRule>()).FirstOrDefault(c => c.flawId == tid) : null;

                string sub = $"效果：{desc}";
                string btnLabel = null;
                Action btnRun = null;
                bool accent = false;

                if (flaw != null)
                {
                    bool ready = state.MeetsCleanseRule(flaw);
                    string prog = state.ProgressText(GameState.HeroId, flaw.skillId, flaw.minRank, flaw.attrKey, flaw.minAttr, flaw.activity, flaw.minCount);
                    sub += $"\n【洗除條件】{flaw.hint}" + (string.IsNullOrEmpty(prog) ? "" : $"（目前：{prog}）");
                    if (ready)
                    {
                        btnLabel = "洗除缺陷";
                        accent = true;
                        var capturedFlaw = flaw;
                        btnRun = () =>
                        {
                            if (!state.HeroCleanseTalent(capturedFlaw.flawId)) return;
                            ShowActionReport("洗除舊疾", state.Protagonist.name, "掌門",
                                PortraitService.IdOrDefault(state.Protagonist.portrait, state.Protagonist.lookId), state.Protagonist.gender,
                                capturedFlaw.quote, $"負面天賦【{tName}】已徹底洗除。",
                                new[] { $"移除負面天賦：【{tName}】" }, () => ShowTalentGrowth(state, back));
                        };
                    }
                }
                else if (upg != null)
                {
                    bool ready = state.MeetsUpgradeRule(GameState.HeroId, upg);
                    string toName = TalentTips.Name(upg.toId);
                    string prog = state.ProgressText(GameState.HeroId, upg.skillId, upg.minRank, upg.attrKey, upg.minAttr, upg.activity, upg.minCount);
                    sub += $"\n【原地進階 → {toName}】{upg.hint}" + (string.IsNullOrEmpty(prog) ? "" : $"（目前：{prog}）");
                    if (ready)
                    {
                        btnLabel = $"進階為{toName}";
                        accent = true;
                        var capturedUpg = upg;
                        btnRun = () =>
                        {
                            if (!state.HeroUpgradeTalent(capturedUpg.fromId, capturedUpg.toId)) return;
                            ShowActionReport("天賦進階", state.Protagonist.name, "掌門",
                                PortraitService.IdOrDefault(state.Protagonist.portrait, state.Protagonist.lookId), state.Protagonist.gender,
                                capturedUpg.quote, $"【{tName}】已原地進階為【{toName}】（不佔新格）。",
                                new[] { $"天賦進階：【{tName}】→【{toName}】" }, () => ShowTalentGrowth(state, back));
                        };
                    }
                }

                // If hero has a pending talent to swap in and this slot is replaceable (non-legendary)
                if (btnRun == null && !string.IsNullOrEmpty(pending) && !isLegendary)
                {
                    string pName = TalentTips.Name(pending);
                    btnLabel = $"替換為{pName}";
                    accent = true;
                    string capturedOld = tid;
                    string capturedNew = pending;
                    btnRun = () =>
                    {
                        if (!state.HeroReplaceTalent(capturedOld, capturedNew)) return;
                        ShowActionReport("散功易悟", state.Protagonist.name, "掌門",
                            PortraitService.IdOrDefault(state.Protagonist.portrait, state.Protagonist.lookId), state.Protagonist.gender,
                            $"捨去舊法【{tName}】，以多年體悟融會貫通【{pName}】！",
                            $"天賦替換完成：【{tName}】→【{pName}】。",
                            new[] { $"替換舊天賦：【{tName}】→【{pName}】" }, () => ShowTalentGrowth(state, back));
                    };
                }

                GrowthCard($"【{tName}】{rarity}天賦", sub, btnLabel, btnRun, accent);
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
                float h = linesCount >= 2 ? 108 : 82;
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
