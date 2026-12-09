using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    /// <summary>
    /// v1124 C15 / C16: 山道巡訪 and 秘境探尋 as scenes (background, encounter dialogue, optional turn battle, reward page)
    /// and the fixed one-time 寶物秘境 entered from the world map.
    /// </summary>
    public sealed partial class GameBootstrap
    {
        private TreasureRun treasureRun;
        private Dictionary<(string Owner, string Stat), string> roadReadings;

        // ---- Shared scene helpers ------------------------------------------------------------------

        private SceneLine HeroFigure(string text = null) => new()
        {
            name = state.Protagonist.name,
            subtitle = $"{state.SectLabel}　{state.Protagonist.title}",
            side = "left",
            text = Fill(text),
            figure = CharacterFactory.HeroOriginStandee(state.Protagonist.gender,
                state.Protagonist.lookId ?? state.Protagonist.portrait, state.Protagonist.backgroundId, state.Protagonist.title)
        };

        private static Texture2D FigureArt(string portrait, string gender, string standee)
        {
            if (!string.IsNullOrEmpty(standee)) return Resources.Load<Texture2D>(standee);
            if (string.IsNullOrEmpty(portrait) || portrait.StartsWith("beast_", StringComparison.Ordinal)) return null;
            return CharacterFactory.StandeeTexture(portrait, gender, portraitFallback: true);
        }

        private SceneLine NpcFigure(string name, string subtitle, string portrait, string gender, string standee, string text = null) => new()
        {
            name = name, subtitle = subtitle, side = "right", text = Fill(text), figure = FigureArt(portrait, gender, standee)
        };

        private static SceneLine Narration(string text) => new() { side = "narrator", text = text };

        /// <summary>Realm dialogue addresses the expedition leader.</summary>
        private string Fill(string text) => state.ExpeditionText(text, ExpeditionLeader)
            ?.Replace("{俠}", (ExpeditionMember?.gender ?? state.Protagonist.gender) == "女" ? "女俠" : "少俠")
            .Replace("{hero}", state.SparName(ExpeditionLeader));

        private SceneLine Speak(RealmLine line, SceneLine npc)
        {
            string text = StripRealmCue(line?.text);
            switch (line?.speaker)
            {
                case "hero": return ExpeditionFigure(text);
                case "npc":
                case "guardian":
                    if (npc == null) return Narration(Fill(text));
                    return new SceneLine { name = npc.name, subtitle = npc.subtitle, side = "right", figure = npc.figure, text = Fill(text) };
                default: return Narration(Fill(text));
            }
        }

        private static string StripRealmCue(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;
            string line = text.TrimStart();
            foreach (string cue in new[] { "[narrator]", "[npc]", "[hero]", "[guardian]" })
                if (line.StartsWith(cue, StringComparison.OrdinalIgnoreCase))
                    return line.Substring(cue.Length).TrimStart();
            return text;
        }

        private void LeaveCourtyardForScene()
        {
            if (choosingBuilding) CancelBuild();
            ui.CloseBuilding();
            ui.CloseDialogue();
            if (controls != null) controls.enabled = false;
            expeditionPendingBefore ??= new HashSet<string>(state.PendingHeroTalents);
        }

        private HashSet<string> expeditionPendingBefore;
        private string[] expeditionParty;

        private string[] NewUnseenHeroTalents() => state.UnseenPendingHeroTalents
            .Where(id => expeditionPendingBefore == null || !expeditionPendingBefore.Contains(id))
            .ToArray();
        private string ExpeditionLeader => expeditionParty?.FirstOrDefault() ?? GameState.HeroId;
        private DiscipleData ExpeditionMember => state.Disciples.Find(member => member.id == ExpeditionLeader);
        private string ExpeditionInjury => $"{state.SparName(ExpeditionLeader)}傷勢 {ExpeditionMember?.injury ?? state.Protagonist.injury}";

        private SceneLine ExpeditionFigure(string text = null)
        {
            var member = ExpeditionMember;
            if (member == null) return HeroFigure(text);
            return new SceneLine
            {
                name = member.name, subtitle = AssignmentSystem.RankOf(state, member.id).Name,
                side = "left", text = Fill(text),
                figure = CharacterFactory.StandeeTexture(PortraitService.IdOrDefault(member.portrait, member.id), member.gender,
                    portraitFallback: true)
            };
        }

        /// <summary>Hides the scene, fights on the battle screen, then returns to the scene with the result.</summary>
        private void SceneBattle(BattleRequest request, Action<bool> after)
        {
            request.realmBattle = realmRun != null || treasureRun != null;
            request.expeditionParty = request.sparParty == null
                ? state.RealmPartyMembers(expeditionParty, ExpeditionLeader) : expeditionParty;
            request.persistentVitals = realmRun?.partyVitals;
            ui.Scene.Hide();
            request.onComplete = won =>
            {
                if (controls != null) controls.enabled = false;
                ui.Refresh(state);
                if (won && request.expeditionParty != null)
                    foreach (string id in request.expeditionParty) AssignmentSystem.Credit(state, id, 2);
                if (request.realmBattle) AudioManager.Music("realm");
                after(won);
            };
            ui.StartTurnBattle(state, request, this);
        }

        private void CloseScene(string message = null)
        {
            expeditionParty = null;
            expeditionPendingBefore = null;
            roadReadings = null;
            AudioManager.Music("courtyard");
            ui.CloseModal(force: true);
            ui.Scene.Close();
            if (controls != null) controls.enabled = true;
            ui.Refresh(state);
            ShowCommands();
            if (!string.IsNullOrEmpty(message)) ui.Message(message);
            if (!capturing) state.Save();
            if (!capturing && state.PendingShareBags.Length > 0) ShowPendingShares(null); // v1129 T50: duplicate-manual shares
        }

        private static List<(string, string)> Rows(IEnumerable<GameEffect> effects, IList<string> texts)
        {
            var list = (effects ?? Array.Empty<GameEffect>()).Where(effect => effect != null).ToList();
            var rows = new List<(string, string)>();
            for (int i = 0; i < texts.Count; i++)
                rows.Add((i < list.Count ? SceneStage.RewardIcon(list[i]) : "act_item", texts[i]));
            return rows;
        }

        internal static string AttrTag(GameState state, string worker, string attr, float chance, IEnumerable<string> party)
        {
            var (actor, value) = SecretRealms.CheckActor(state, attr, worker, party);
            int success = Mathf.RoundToInt(chance * 100);
            return $"{SecretRealms.AttrName(attr)} {value}（{state.SparName(actor)}）・成功 {success}%／失手 {100 - success}%";
        }

        // ---- 山道巡訪 (C15) --------------------------------------------------------------------------

        /// <summary>Road patrol scene. AP / cost are already paid. Keeps the old 奇遇 breakthrough and realm discovery rolls.</summary>
        private void ExploreRoad(ActionData action, Dictionary<(string Owner, string Stat), string> before)
        {
            roadReadings = before;
            // v1126b 決定 1: 幸運 multiplies the odds (×1.04 per point) instead of adding a flat 1.2 points.
            float fortune = state.PatrolFortune(ExpeditionLeader);
            float rumor = state.ConsumeRumors();
            string breakthrough = state.TryBreakthrough(GameState.PatrolBreakthrough, state.Story.insightChance + rumor, fortune, ExpeditionLeader, expeditionParty);
            bool realm = UnityEngine.Random.value < state.PatrolRealmChance(ExpeditionLeader, rumor, expeditionParty);
            state.Apply(action.effect);
            var road = RealmContent.PickRoadEvent();
            if (road == null)
            {
                ui.Refresh(state);
                ShowCommands();
                ShowActionResult(action.name, before, breakthrough);
                if (realm) OfferSecretRealm("山道盡頭的藤蔓後，竟藏著一道幽深的石門——是一處江湖秘境的入口！");
                return;
            }
            PlayRoadEvent(road, breakthrough, realm);
        }

        private void PlayRoadEvent(RoadEvent road, string breakthrough, bool realm)
        {
            LeaveCourtyardForScene();
            var npc = road.speaker == null ? null
                : NpcFigure(road.speaker.name, road.speaker.subtitle, road.speaker.portrait, road.speaker.gender, road.speaker.standee);
            ui.Scene.Begin(road.title, $"山道巡訪　{state.DateWithDay}", road.scene, ExpeditionFigure(), npc);
            AudioManager.Play("page");
            var lines = (road.lines ?? Array.Empty<RealmLine>()).Select(line => Speak(line, npc)).ToList();
            var prompt = lines.LastOrDefault();
            if (lines.Count > 1) lines.RemoveAt(lines.Count - 1);
            else lines.Clear();
            ui.Scene.Say(lines, () => RoadChoices(road, npc, prompt, breakthrough, realm));
        }

        private void RoadChoices(RoadEvent road, SceneLine npc, SceneLine prompt, string breakthrough, bool realm)
        {
            var cards = state.RoadChoicesFor(road).Select(choice =>
            {
                string tags = choice.type switch
                {
                    "check" => AttrTag(state, ExpeditionLeader, choice.attr, state.RoadChance(choice, ExpeditionLeader, expeditionParty), expeditionParty),
                    "battle" => choice.battle != null
                        ? $"回合實戰：{state.SandboxOpposition(RealmContent.Battle(choice.battle, BattleGround.Road))}"
                        : "回合實戰",
                    _ => null
                };
                return new SceneChoice
                {
                    label = Fill(choice.label), desc = Fill(choice.text), tags = tags, impact = state.RoadImpact(choice, ExpeditionLeader, expeditionParty),
                    icon = choice.type == "battle" ? "act_attack" : choice.type == "check" ? UiKit.AttrIcon(AttributeSystem.Index(choice.attr)) : "act_item",
                    block = state.RoadChoiceBlock(choice),
                    run = () => ResolveRoadChoice(road, npc, choice, breakthrough, realm)
                };
            }).ToList();
            ui.Scene.Choose(prompt, new[] { ExpeditionInjury, $"行動力 {state.ActionPoints}／{state.ApMax}" }, cards,
                null, null);
        }

        private void ResolveRoadChoice(RoadEvent road, SceneLine npc, RoadChoice choice, string breakthrough, bool realm)
        {
            if (choice.cost != null && (choice.cost.silver > 0 || choice.cost.food > 0))
            {
                if (!state.CanPay(choice.cost)) return;
                state.Pay(choice.cost);
            }
            void Finish(bool success)
            {
                AudioManager.Play(success ? "complete" : "page");
                var effects = success ? choice.successEffects : choice.failureEffects;
                var gains = state.ResolveRoad(choice, success, ExpeditionLeader, expeditionParty);
                string story = Fill(success ? choice.success : choice.failure);
                ui.Scene.Say(new[] { Narration(story) }, () =>
                {
                    var log = new List<string> { $"【{road.title}】{choice.label}：{(choice.type == "plain" ? "" : success ? "成功。" : "失手。")}{story}" };
                    if (!string.IsNullOrEmpty(breakthrough)) log.Add("奇遇　" + breakthrough);
                    var roadInsights = success ? RollPartyInsights(road.title, "road", choice.type == "battle" ? 2 : 1) : new List<string>();
                    foreach (string ins in roadInsights) log.Add(ins);
                    if (realm) log.Add("山道盡頭的藤蔓後，竟藏著一道幽深的石門——是一處江湖秘境的入口！");
                    var rows = Rows(effects, gains);
                    foreach (string ins in roadInsights) rows.Add(("act_study", ins));
                    if (roadReadings != null) log.AddRange(ActionChanges(roadReadings));
                    if (rows.Count == 0) rows.Add(("act_item", "沒有額外所得"));
                    string summary = string.Join("、", gains.Take(2));
                    void ShowRoadResult()
                    {
                        ui.CloseModal(force: true);
                        var newTalents = NewUnseenHeroTalents();
                        if (realm)
                            ui.Scene.Result(road.title, rows, log, "深入秘境", () => EnterSecretRealm("巡山途中意外發現"), "改日再探",
                                () => CloseScene($"{road.title}：{summary}"));
                        else if (newTalents.Length > 0)
                            ui.Scene.Result(road.title, rows, log, "回山", () => CloseScene($"{road.title}：{summary}"),
                                "前往天賦修行取捨 ›", () => ui.ShowTalentGrowth(state, ShowRoadResult,
                                    newTalents.LastOrDefault(), backLabel: "← 返回結算"));
                        else
                            ui.Scene.Result(road.title, rows, log, "回山", () => CloseScene($"{road.title}：{summary}"));
                    }
                    ShowRoadResult();
                });
            }
            switch (choice.type)
            {
                case "check":
                    Finish(UnityEngine.Random.value < state.RoadChance(choice, ExpeditionLeader, expeditionParty));
                    break;
                case "battle" when choice.battle != null:
                    SceneBattle(RealmContent.Battle(choice.battle, BattleGround.Road), Finish);
                    break;
                default:
                    Finish(true);
                    break;
            }
        }

        // ---- 秘境探尋 (C15): the three-floor random realms as scenes --------------------------------------

        private string RealmRanks(RealmBattle boss) => boss == null ? null
            : state.SandboxOpposition(RealmContent.Battle(boss, BattleGround.MountainGate));

        private void EnterSecretRealm(string source, RealmData prePicked = null)
        {
            var realm = prePicked ?? SecretRealms.Pick(state);
            if (expeditionParty == null && !capturing)
            {
                ui.ChooseAssignment(state, "秘境探尋", "secret_realm", 3, party =>
                {
                    if (!AssignmentSystem.Commit(state, party)) return;
                    state.RecordTalentActivity(party, "secret_realm"); // v1129 T
                    expeditionParty = party;
                    foreach (string id in party) AssignmentSystem.Credit(state, id, 1);
                    StartSecretRealm(source, realm);
                }, preview: _ => RealmRanks(realm.boss));
                return;
            }
            StartSecretRealm(source, realm);
        }

        private void StartSecretRealm(string source, RealmData realm)
        {
            LeaveCourtyardForScene();
            ui.CloseModal(force: true);
            AudioManager.Music("realm");
            realmRun = new RealmRun { realm = realm.WithDepth() };
            realmRun.RollSpecials();
            realmRun.InitExpeditionState(state, state.RealmPartyMembers(expeditionParty, ExpeditionLeader));
            realmRun.log.Clear();
            ui.Scene.Begin(realmRun.realm.name, realmRun.realm.Heading, realmRun.realm.scene, ExpeditionFigure(), null);
            AudioManager.Play("page");
            ui.Scene.Say(new[] { Narration(Fill($"{source}，你來到{realmRun.realm.name}。{realmRun.realm.intro}\n{RealmRanks(realm.boss)}")) }, () => ShowRealmStage());
        }

        private string RealmPartyVitalsSummary(RealmRun run)
        {
            if (run == null || run.partyVitals.Count == 0) return "";
            long curHp = 0, maxHp = 0, curQi = 0, maxQi = 0;
            foreach (var kv in run.partyVitals)
            {
                var st = state.SparStats(kv.Key);
                curHp += Mathf.Clamp(kv.Value.hp, 0, Math.Max(1, st.MaxHp));
                maxHp += Math.Max(1, st.MaxHp);
                curQi += Mathf.Clamp(kv.Value.qi, 0, Math.Max(1, st.MaxQi));
                maxQi += Math.Max(1, st.MaxQi);
            }
            int hpPct = maxHp > 0 ? Mathf.RoundToInt(100f * curHp / maxHp) : 100;
            int qiPct = maxQi > 0 ? Mathf.RoundToInt(100f * curQi / maxQi) : 100;
            return $"氣血 {hpPct}%・內力 {qiPct}%";
        }

        private void DoRealmRest(RealmRun run)
        {
            if (run == null || run.restsLeft <= 0 || realmRun != run) return;
            run.restsLeft--;
            var members = state.RealmPartyMembers(expeditionParty, ExpeditionLeader);
            string bestHealer = members[0];
            int bestRank = -1;
            string style = "運功調息";
            foreach (string id in members)
            {
                var lines = state.MemberLines(id);
                int med = RankSystem.Index(lines.FirstOrDefault(l => l?.id == "medicine")?.rank);
                int nei = RankSystem.Index(lines.FirstOrDefault(l => l?.id == "neigong")?.rank);
                int mus = RankSystem.Index(lines.FirstOrDefault(l => l?.id == "music")?.rank);
                int top = Math.Max(med, Math.Max(nei, mus));
                if (top > bestRank)
                {
                    bestRank = top;
                    bestHealer = id;
                    style = med >= nei && med >= mus ? "醫術調理" : mus >= nei ? "撫琴寧神" : "運功調息";
                }
            }

            float hpPct = Mathf.Clamp(0.45f + Math.Max(0, bestRank) * 0.05f, 0.45f, 0.75f);
            float qiPct = 0.55f;
            foreach (string id in members)
            {
                var st = state.SparStats(id);
                var cur = run.partyVitals.TryGetValue(id, out var v) ? v : (hp: st.MaxHp, qi: st.MaxQi);
                int nextHp = Mathf.Clamp(cur.hp + Mathf.RoundToInt(st.MaxHp * hpPct), 1, Math.Max(1, st.MaxHp));
                int nextQi = Mathf.Clamp(cur.qi + Mathf.RoundToInt(st.MaxQi * qiPct), 0, Math.Max(0, st.MaxQi));
                run.partyVitals[id] = (nextHp, nextQi);
            }

            string injNote = "";
            if (bestRank >= RankSystem.Index("B"))
            {
                foreach (string id in members)
                {
                    if (id == GameState.HeroId && state.Protagonist.injury > 0)
                    {
                        state.Protagonist.injury--;
                        injNote = $"，並替{state.SparName(id)}減輕外傷";
                        break;
                    }
                    var d = state.Disciples.Find(x => x.id == id);
                    if (d != null && d.injury > 0)
                    {
                        d.injury--;
                        injNote = $"，並替{d.name}減輕外傷";
                        break;
                    }
                }
            }

            AudioManager.Play("page");
            string summary = $"{state.SparName(bestHealer)}施展「{style}」，全隊氣血回復 {Mathf.RoundToInt(hpPct * 100)}%、內力回復 {Mathf.RoundToInt(qiPct * 100)}%{injNote}（本趟尚餘 {run.restsLeft} 次修整）。";
            run.log.Add(summary);
            ui.Refresh(state);
            ui.Scene.Say(new[] { Narration(summary) }, () => ShowRealmStage(), "繼續探秘");
        }

        private void ShowRealmStage(string source = null)
        {
            var run = realmRun;
            if (run == null) return;
            if (run.specials.TryGetValue(run.stage, out var sp) && !sp.resolved)
            {
                OpenRealmSpecialEvent(run, sp);
                return;
            }
            var stage = run.realm.stages[run.stage];
            bool bossFloor = run.realm.bossStage == run.stage && run.realm.boss != null;
            var boss = bossFloor ? run.realm.boss : null;
            ui.Scene.SetFigures(ExpeditionFigure(), boss == null ? null : NpcFigure(boss.lead, "秘境守護", boss.portrait, "男", boss.standee));
            var cards = stage.choices.Select(choice => new SceneChoice
            {
                label = Fill(choice.label), desc = Fill(choice.text), icon = UiKit.AttrIcon(AttributeSystem.Index(choice.attr)),
                tags = AttrTag(state, ExpeditionLeader, choice.attr, SecretRealms.Chance(state, choice, run.stage, ExpeditionLeader, run.realm.tier, expeditionParty, run.guideBonus), expeditionParty),
                impact = $"成功　闖關成績 +1／失手　{state.ExpeditionInjuryPreview(1, ExpeditionLeader, expeditionParty)}",
                run = () => ResolveRealm(choice)
            }).ToList();
            if (boss != null)
                cards.Add(new SceneChoice
                {
                    label = $"拔劍一戰：{boss.lead}", desc = RealmRanks(boss), tags = "回合實戰", icon = "act_attack",
                    impact = $"得勝　闖關成績 +2／落敗　{state.ExpeditionInjuryPreview(1, ExpeditionLeader, expeditionParty)}",
                    run = () => SceneBattle(RealmContent.Battle(boss, BattleGround.MountainGate), won =>
                    {
                        var dummy = new RealmChoice { label = $"與{boss.lead}正面交鋒", attr = "str",
                            success = $"{boss.lead}轟然倒下，前路再無阻攔。", failure = $"{boss.lead}太過強悍，只得突圍。" };
                        if (won) run.score++;
                        RecordRealm(run, dummy, won);
                    })
                });
            var statusChips = new List<string> { $"闖關成績 {run.score}／{run.stage}", ExpeditionInjury, RealmPartyVitalsSummary(run) };
            if (run.guideBonus > 0f) statusChips.Add($"秘境指引 +{Mathf.RoundToInt(run.guideBonus * 100)}%");
            int prevShown = run.lastStageShown;
            ui.Scene.Choose(Narration(Fill($"【{SecretRealms.FloorTitle(run)}】{stage.text}")),
                statusChips.Where(s => !string.IsNullOrEmpty(s)).ToArray(),
                cards, $"撤出秘境（銀兩 {RetreatSilver(run)}）", LeaveRealm,
                run.RouteNodes(), prevShown,
                $"調息修整（餘 {run.restsLeft} 次）", run.restsLeft > 0 ? () => DoRealmRest(run) : null);
            run.lastStageShown = run.stage;
        }

        private void OpenRealmSpecialEvent(RealmRun run, RealmSpecialNode sp)
        {
            if (run == null || sp == null || sp.resolved || realmRun != run) { ShowRealmStage(); return; }
            int tier = run.realm.tier;
            var meta = SecretRealms.SpecialMeta(sp.kind);
            var members = state.RealmPartyMembers(expeditionParty, ExpeditionLeader);
            var cards = new List<SceneChoice>();

            void FinishSpecial(string summary, int scoreDelta = 1)
            {
                sp.resolved = true;
                if (scoreDelta > 0) run.score += scoreDelta;
                run.log.Add($"{SecretRealms.FloorTitle(run)}・{meta.title}：{summary}");
                run.stage++;
                ui.Refresh(state);
                AfterRealmFloor(run, scoreDelta > 0);
            }

            switch (sp.kind)
            {
                case RealmSpecialKind.Cache:
                {
                    int safeSilver = 4 * (tier + 1);
                    int highSilver = 8 * (tier + 1);
                    int mat = 3 * (tier + 1);
                    var lukChoice = new RealmChoice { label = "撬開暗格深探", attr = "luk", text = "摸索石龕夾層內的機關暗格" };
                    float lukOdds = SecretRealms.Chance(state, lukChoice, run.stage, ExpeditionLeader, tier, expeditionParty, run.guideBonus);
                    cards.Add(new SceneChoice
                    {
                        label = "直接取走盤纏", desc = "收下石龕表面留下的銀袋。", icon = "hud_silver", impact = $"銀兩 +{safeSilver}",
                        run = () =>
                        {
                            run.cacheClaimed = true;
                            state.ApplyEffects(new[] { new GameEffect { key = "silver", value = safeSilver } });
                            FinishSpecial($"從石龕中取出前人遺留盤纏，獲得銀兩 +{safeSilver}。");
                        }
                    });
                    cards.Add(new SceneChoice
                    {
                        label = lukChoice.label, desc = lukChoice.text, icon = UiKit.AttrIcon(AttributeSystem.Index("luk")),
                        tags = AttrTag(state, ExpeditionLeader, "luk", lukOdds, expeditionParty),
                        impact = $"成功　銀 +{highSilver}・建材 +{mat}／失手　銀 +{2 * (tier + 1)} 並觸發細針擦傷",
                        run = () =>
                        {
                            run.cacheClaimed = true;
                            if (UnityEngine.Random.value < lukOdds)
                            {
                                state.Apply(new Yield { silver = highSilver, materials = mat });
                                FinishSpecial($"巧手解開石龕暗格，起出銀兩 +{highSilver}、建材 +{mat}！");
                            }
                            else
                            {
                                int lowSilver = 2 * (tier + 1);
                                state.ApplyEffects(new[] { new GameEffect { key = "silver", value = lowSilver } });
                                string wound = state.RollExpeditionFloorInjuries(ExpeditionLeader, expeditionParty, null);
                                FinishSpecial($"誤觸暗格機簧受了點擦傷（{wound}），只搶出銀兩 +{lowSilver}。");
                            }
                        }
                    });
                    break;
                }
                case RealmSpecialKind.Spring:
                {
                    int mat = 2 * (tier + 1);
                    string pillId = tier >= 2 ? "item_jiuzhuan" : "item_jinchuang";
                    string pillName = EffectText.ItemName(pillId);
                    cards.Add(new SceneChoice
                    {
                        label = "汲泉調息療傷", desc = "以清冽靈泉替受傷同門洗濯調息，恢復氣血精神。", icon = "skill_medicine",
                        impact = "同行隊員傷勢 −1（無傷者則額外獲得秘境指引 +5%）",
                        run = () =>
                        {
                            int healed = 0;
                            foreach (string id in members)
                            {
                                var st = state.SparStats(id);
                                run.partyVitals[id] = (Mathf.Max(1, st.MaxHp), Mathf.Max(0, st.MaxQi));
                                if (id == GameState.HeroId)
                                {
                                    if (state.Protagonist.injury > 0) { state.Protagonist.injury--; healed++; }
                                }
                                else
                                {
                                    var d = state.Disciples.Find(x => x.id == id);
                                    if (d != null && d.injury > 0) { d.injury--; healed++; }
                                }
                            }
                            if (healed > 0)
                                FinishSpecial($"眾人汲取山腹靈泉調息，氣血內力全滿，共 {healed} 名同門傷勢減輕。", 1);
                            else
                            {
                                run.guideBonus += 0.05f;
                                var spInsights = RollPartyInsights("山腹靈泉", "realm", Mathf.Clamp(tier + 2, 2, 3));
                                FinishSpecial("隊伍氣血內力全滿且耳目清明（本趟後續檢定率 +5%）。" +
                                    (spInsights.Count == 0 ? "" : "\n" + string.Join("\n", spInsights)), 1);
                            }
                        }
                    });
                    cards.Add(new SceneChoice
                    {
                        label = "採集泉畔靈草", desc = "收攏靈泉邊生出的藥草與礦石帶回宗門。", icon = "act_item",
                        impact = $"{pillName} +1・建材 +{mat}",
                        run = () =>
                        {
                            LegacySystem.AddInventory(state.Story, pillId, 1);
                            state.Apply(new Yield { materials = mat });
                            FinishSpecial($"在靈泉畔採得【{pillName}】×1 與可用建材 +{mat}。");
                        }
                    });
                    break;
                }
                case RealmSpecialKind.Stele:
                {
                    var witChoice = new RealmChoice { label = "臨摹參悟武意", attr = "wit", text = "凝神辨讀殘碑上的前輩劍痕與心法" };
                    float witOdds = SecretRealms.Chance(state, witChoice, run.stage, ExpeditionLeader, tier, expeditionParty, run.guideBonus);
                    cards.Add(new SceneChoice
                    {
                        label = witChoice.label, desc = witChoice.text, icon = UiKit.AttrIcon(AttributeSystem.Index("wit")),
                        tags = AttrTag(state, ExpeditionLeader, "wit", witOdds, expeditionParty),
                        impact = $"成功　闖關成績 +1 與武學歷練大增／失手　小幅領悟",
                        run = () =>
                        {
                            if (UnityEngine.Random.value < witOdds)
                            {
                                var xpLines = state.OutingCapRewards(20 * (tier + 1), ExpeditionLeader, members);
                                var stInsights = RollPartyInsights("秘境古碑", "realm", Mathf.Clamp(tier + 2, 2, 3));
                                FinishSpecial($"豁然貫通殘碑奧義！{string.Join(" ", xpLines)}" +
                                    (stInsights.Count == 0 ? "" : "\n" + string.Join("\n", stInsights)), 1);
                            }
                            else
                            {
                                var xpLines = state.OutingCapRewards(8 * (tier + 1), ExpeditionLeader, members);
                                FinishSpecial($"碑文剝落過甚，僅記下片段招式。{string.Join(" ", xpLines)}", 0);
                            }
                        }
                    });
                    cards.Add(new SceneChoice
                    {
                        label = "拓印碑文帶回", desc = "穩妥拓印全碑供日後門人參詳，零風險提升門派清譽。", icon = "hud_rep",
                        impact = $"聲望 +{1 + tier}・武學歷練微增",
                        run = () =>
                        {
                            state.ApplyEffects(new[] { new GameEffect { key = "reputation", value = 1 + tier } });
                            var xpLines = state.OutingCapRewards(10 * (tier + 1), ExpeditionLeader, members);
                            FinishSpecial($"妥善拓印古碑攜回山門，聲望 +{1 + tier}。{string.Join(" ", xpLines)}");
                        }
                    });
                    break;
                }
                case RealmSpecialKind.Merchant:
                {
                    int price = 6 * (tier + 1);
                    var chaChoice = new RealmChoice { label = "以義相助・口才交涉", attr = "cha", text = "與奇商互通有無，請他指點避險路徑並贈與傷藥" };
                    float chaOdds = SecretRealms.Chance(state, chaChoice, run.stage, ExpeditionLeader, tier, expeditionParty, run.guideBonus);
                    cards.Add(new SceneChoice
                    {
                        label = $"出銀購得捷徑圖（銀 {price}）", desc = "向奇商買下其手繪的秘境避險圖冊。", icon = "hud_silver",
                        impact = "本趟後續所有檢定率 +15%・闖關成績 +1",
                        block = state.Silver < price ? $"銀兩不足（須 {price}）" : null,
                        run = () =>
                        {
                            if (!state.CanPay(new Cost { silver = price })) return;
                            state.Pay(new Cost { silver = price });
                            run.guideBonus += 0.15f;
                            FinishSpecial($"花費銀兩 {price} 購得秘境手繪圖，本趟後續過關率 +15%！", 1);
                        }
                    });
                    cards.Add(new SceneChoice
                    {
                        label = chaChoice.label, desc = chaChoice.text, icon = UiKit.AttrIcon(AttributeSystem.Index("cha")),
                        tags = AttrTag(state, ExpeditionLeader, "cha", chaOdds, expeditionParty),
                        impact = $"成功　金創靈藥 +1 並得指引 +10%／失敗　獲贈銀 +{3 * (tier + 1)}",
                        run = () =>
                        {
                            if (UnityEngine.Random.value < chaOdds)
                            {
                                LegacySystem.AddInventory(state.Story, "item_jinchuang", 1);
                                run.guideBonus += 0.10f;
                                FinishSpecial("奇商感佩貴派氣度，贈與【金創靈藥】×1 並口授避險捷徑（檢定率 +10%）。");
                            }
                            else
                            {
                                int gift = 3 * (tier + 1);
                                state.ApplyEffects(new[] { new GameEffect { key = "silver", value = gift } });
                                FinishSpecial($"雙方僅簡短寒暄，奇商臨別留下銀兩 +{gift} 作謝禮。");
                            }
                        }
                    });
                    break;
                }
                case RealmSpecialKind.SecretChamber:
                {
                    var agiChoice = new RealmChoice { label = "強破機關抄近路", attr = "agi", text = "乘機簧未合之際飛身穿過古陣密室，直抵下一層" };
                    float agiOdds = SecretRealms.Chance(state, agiChoice, run.stage, ExpeditionLeader, tier, expeditionParty, run.guideBonus);
                    cards.Add(new SceneChoice
                    {
                        label = agiChoice.label, desc = agiChoice.text, icon = UiKit.AttrIcon(AttributeSystem.Index("agi")),
                        tags = AttrTag(state, ExpeditionLeader, "agi", agiOdds, expeditionParty),
                        impact = $"成功　闖關成績 +1 並安然通過／失手　{state.ExpeditionInjuryPreview(1, ExpeditionLeader, expeditionParty)}",
                        run = () =>
                        {
                            if (UnityEngine.Random.value < agiOdds)
                            {
                                var chInsights = RollPartyInsights("古陣密室", "realm", Mathf.Clamp(tier + 2, 2, 3));
                                FinishSpecial("身法靈動連越數道機關，直接抄近路穿過本層！" +
                                    (chInsights.Count == 0 ? "" : "\n" + string.Join("\n", chInsights)), 1);
                            }
                            else
                            {
                                string wound = state.RollExpeditionFloorInjuries(ExpeditionLeader, expeditionParty, null);
                                FinishSpecial($"密室機關驟發，眾人倉皇衝出（{wound}）。", 0);
                            }
                        }
                    });
                    cards.Add(new SceneChoice
                    {
                        label = "謹慎繞行通過", desc = "不冒無謂風險，沿主道穩步前行。", icon = "act_defend", impact = "安然無恙推進下一層",
                        run = () => FinishSpecial("見密室機括森嚴，果斷改走主道通過。", 1)
                    });
                    break;
                }
                case RealmSpecialKind.Ambush:
                {
                    int bonusSilver = 6 * (tier + 1);
                    int bonusMat = 3 * (tier + 1);
                    var guardBattle = new RealmBattle
                    {
                        lead = tier >= 2 ? "秘境巡衛首領" : "洞窟伏兵",
                        rank = tier >= 2 ? "B" : "C",
                        escortRank = tier >= 2 ? "C" : "D",
                        line = run.realm.line,
                        portrait = "npc_am03",
                        count = 2,
                        difficulty = 0.85f + tier * 0.1f,
                        boss = false,
                        minions = new[] { "巡洞守衛" }
                    };
                    cards.Add(new SceneChoice
                    {
                        label = $"拔劍迎擊伏兵（{guardBattle.lead}）", desc = RealmRanks(guardBattle), tags = "回合實戰", icon = "act_attack",
                        impact = $"得勝　闖關成績 +1・銀 +{bonusSilver}・建材 +{bonusMat}",
                        run = () => SceneBattle(RealmContent.Battle(guardBattle, BattleGround.MountainGate), won =>
                        {
                            if (won)
                            {
                                state.Apply(new Yield { silver = bonusSilver, materials = bonusMat });
                                FinishSpecial($"斬退巡洞伏兵，繳獲銀兩 +{bonusSilver}、建材 +{bonusMat}！", 1);
                            }
                            else
                            {
                                string loss = state.SettleExpeditionBattleLoss(ExpeditionLeader, expeditionParty);
                                FinishSpecial($"伏兵纏戰難解，隊伍且戰且退（{loss}）。", 0);
                            }
                        })
                    });
                    cards.Add(new SceneChoice
                    {
                        label = "隱匿身形繞行", desc = "趁伏兵未覺悄然繞過，保存戰力。", icon = "attr_agi", impact = "避戰脫身，無傷推進下一層",
                        run = () => FinishSpecial("借岩壁陰影悄然繞過伏兵，未驚動對方。", 1)
                    });
                    break;
                }
                default: // RelicNote
                {
                    int rep = 2 + tier;
                    int silver = 5 * (tier + 1);
                    int mat = 4 * (tier + 1);
                    cards.Add(new SceneChoice
                    {
                        label = "收殮遺骨、帶回書信", desc = "厚葬前輩遺骨並將其遺書帶回江湖傳揚。", icon = "hud_rep",
                        impact = $"門派聲望 +{rep}",
                        run = () =>
                        {
                            state.ApplyEffects(new[] { new GameEffect { key = "reputation", value = rep } });
                            FinishSpecial($"收殮前輩遺骨並代傳遺志，江湖同道無不敬佩（聲望 +{rep}）。");
                        }
                    });
                    cards.Add(new SceneChoice
                    {
                        label = "搜檢行囊遺物", desc = "清點前人留下的銀錢與鍛造料材充作軍資。", icon = "hud_silver",
                        impact = $"銀兩 +{silver}・建材 +{mat}",
                        run = () =>
                        {
                            state.Apply(new Yield { silver = silver, materials = mat });
                            FinishSpecial($"清點前人行囊，取得銀兩 +{silver}、建材 +{mat}。");
                        }
                    });
                    break;
                }
            }

            int prevShown = run.lastStageShown;
            ui.Scene.Choose(Narration($"【{SecretRealms.FloorTitle(run)}・奇遇：{meta.title}】{meta.prompt}"),
                new[] { $"闖關成績 {run.score}／{run.stage}", ExpeditionInjury, RealmPartyVitalsSummary(run) }.Where(s => !string.IsNullOrEmpty(s)).ToArray(),
                cards, $"撤出秘境（銀兩 {RetreatSilver(run)}）", LeaveRealm,
                run.RouteNodes(), prevShown,
                $"調息修整（餘 {run.restsLeft} 次）", run.restsLeft > 0 ? () => DoRealmRest(run) : null);
            run.lastStageShown = run.stage;
        }

        private void ResolveRealm(RealmChoice choice)
        {
            var run = realmRun;
            if (run == null) return;
            bool success = SecretRealms.Resolve(state, run, choice, ExpeditionLeader, expeditionParty);
            AfterRealmFloor(run, success);
        }

        /// <summary>A battle on a realm floor: same bookkeeping as an attribute check.</summary>
        private void RecordRealm(RealmRun run, RealmChoice choice, bool success)
        {
            if (success) run.score++;
            run.log.Add($"{SecretRealms.FloorTitle(run)}　{choice.label}{(success ? "得勝" : "失利")}：" +
                Fill(success ? choice.success : choice.failure) +
                (success ? "" : "　" + state.SettleExpeditionBattleLoss(ExpeditionLeader, expeditionParty)));
            run.stage++;
            AfterRealmFloor(run, success);
        }

        private void AfterRealmFloor(RealmRun run, bool success)
        {
            AudioManager.Play(success ? "complete" : "page");
            var line = Narration(run.log.Last() + (success ? "　旗開得勝！" : "　雖然失手，仍可繼續深入。"));
            if (run.stage >= run.realm.stages.Length)
                ui.Scene.Say(new[] { line }, ClaimRealm, "開啟秘寶");
            else
                ui.Scene.Say(new[] { line }, () => ShowRealmStage(), "深入下一層");
        }

        private List<string> RollPartyInsights(string source, string sourceId, int rewardTier)
        {
            var insights = new List<string>();
            var members = state.RealmPartyMembers(expeditionParty, ExpeditionLeader);
            foreach (string id in members)
            {
                int tier = id == ExpeditionLeader ? rewardTier : Mathf.Max(1, rewardTier - 1);
                string res = state.TryRareInsight(id, source, sourceId, tier);
                if (!string.IsNullOrEmpty(res)) insights.Add(res);
            }
            return insights;
        }

        private void ClaimRealm()
        {
            var run = realmRun;
            if (run == null) return;
            var rewards = SecretRealms.Claim(state, run, ExpeditionLeader, party: expeditionParty);
            realmRun = null;
            AudioManager.Play("coin");
            var rows = rewards.Select(text => (text.StartsWith("秘寶", StringComparison.Ordinal) ? UiKit.SlotIcon(run.realm.gearSlot)
                : text.StartsWith("銀兩", StringComparison.Ordinal) ? "hud_silver" : UiKit.SkillIcon(run.realm.line), text)).ToList();
            var log = new List<string> { $"闖關成績　{run.score} 分（共 {run.realm.stages.Length} 層）" };
            log.AddRange(run.log);
            var realmInsights = RollPartyInsights(run.realm.name, "realm", Mathf.Clamp(run.realm.tier + 1, 1, 3));
            foreach (string ins in realmInsights)
            {
                log.Add(ins);
                rows.Add(("act_study", ins));
            }
            void ShowRealmResult()
            {
                ui.CloseModal(force: true);
                var newTalents = NewUnseenHeroTalents();
                if (newTalents.Length > 0)
                    ui.Scene.Result($"秘境凱旋・{run.realm.name}", rows, log, "收下秘寶", () =>
                        CloseScene($"自{run.realm.name}滿載而歸。{rewards.FirstOrDefault()}"),
                        "前往天賦修行取捨 ›", () => ui.ShowTalentGrowth(state, ShowRealmResult,
                            newTalents.LastOrDefault(), backLabel: "← 返回結算"));
                else
                    ui.Scene.Result($"秘境凱旋・{run.realm.name}", rows, log, "收下秘寶", () =>
                        CloseScene($"自{run.realm.name}滿載而歸。{rewards.FirstOrDefault()}"));
            }
            ShowRealmResult();
        }

        private static int RetreatSilver(RealmRun run) => (run.stage + Mathf.Min(run.score, run.stage)) * (run.realm.tier + 1);

        private void LeaveRealm()
        {
            var run = realmRun;
            realmRun = null;
            if (run == null) return;
            int silver = RetreatSilver(run);
            state.ApplyEffects(new[] { new GameEffect { key = "silver", value = silver } });
            CloseScene(Fill($"你撤出了{run.realm.name}，帶回銀兩 {silver}。"));
        }

        // ---- 寶物秘境 (C16) ---------------------------------------------------------------------------

        /// <summary>Entered from the world map card: closes the map, spends 1 AP and plays the site.</summary>
        private void EnterTreasure(TreasureSite site)
        {
            string opposition = site.Guarded ? state.SandboxOpposition(RealmContent.Battle(site.guardian)) : null;
            if (capturing) { StartTreasure(site, new[] { GameState.HeroId }); return; }
            if (map != null && map.IsOpen)
            {
                ui.ChooseMapAssignment(state, site.name, party => StartTreasure(site, party), opposition);
                return;
            }
            ui.ChooseAssignment(state, site.name, "secret_realm", 3, party => StartTreasure(site, party), preview: _ => opposition);
        }

        private void StartTreasure(TreasureSite site, string[] party)
        {
            string block = state.TreasureBlock(site, party);
            if (block != null)
            {
                ui.Message(block);
                return;
            }
            if (!capturing && site.node != state.StartNode)
            {
                string result = state.SendTreasureDispatch(site, party);
                if (map != null && map.IsOpen) map.Close();
                ui.Refresh(state);
                ui.Message(result);
                state.Save();
                return;
            }
            if (map != null && map.IsOpen) map.Close();
            if (party.Any(id => AssignmentSystem.Block(state, id) != null) ||
                !state.TrySpendAp(1, "treasure:" + site.id)) return;
            AssignmentSystem.Commit(state, party);
            state.RecordTalentActivity(party, "secret_realm"); // v1129 T
            BeginTreasureScene(site, party);
        }

        private void BeginTreasureScene(TreasureSite site, string[] party)
        {
            expeditionParty = party;
            foreach (string id in party) AssignmentSystem.Credit(state, id, 1);
            LeaveCourtyardForScene();
            AudioManager.Music("realm");
            treasureRun = new TreasureRun { site = site };
            var guardian = site.Guarded ? GuardianFigure(site.guardian) : null;
            ui.Scene.Begin(site.name, $"寶物秘境・{WorldMapData.Load().NodeLabel(site.node)}　{site.KindLabel}　{site.TypeLabel}：{site.treasure}",
                site.scene, ExpeditionFigure(), null);
            AudioManager.Play("page");
            ui.Scene.Say(new[] { Narration(Fill(site.Guarded ? site.intro + "\n" + state.SandboxOpposition(RealmContent.Battle(site.guardian)) : site.intro)) }, () => TreasureStage(guardian));
        }

        private SceneLine GuardianFigure(TreasureGuardian guardian) =>
            NpcFigure(guardian.name, guardian.subtitle, guardian.portrait, guardian.gender, guardian.standee);

        private void TreasureStage(SceneLine guardian)
        {
            var run = treasureRun;
            if (run == null) return;
            if (run.stage >= run.site.stages.Length)
            {
                if (run.site.Guarded) FaceGuardian(guardian);
                else ClaimTreasure();
                return;
            }
            var stage = run.site.stages[run.stage];
            string rewards = EffectText.DescribeExpedition(run.site.rewards, state, ExpeditionLeader, expeditionParty);
            ui.Scene.SetFigures(ExpeditionFigure(), null);
            var cards = stage.choices.Select(choice => new SceneChoice
            {
                label = Fill(choice.label), desc = Fill(choice.text), icon = UiKit.AttrIcon(AttributeSystem.Index(choice.attr)),
                tags = AttrTag(state, ExpeditionLeader, choice.attr, state.TreasureChance(choice, run.stage, ExpeditionLeader, expeditionParty), expeditionParty),
                impact = $"成功　闖關成績 +1／失手　{state.ExpeditionInjuryPreview(1, ExpeditionLeader, expeditionParty)}，仍可前進",
                run = () =>
                {
                    bool success = state.ResolveTreasureStage(run, choice, ExpeditionLeader, expeditionParty);
                    AudioManager.Play(success ? "complete" : "page");
                    ui.Scene.Say(new[] { Narration(run.log.Last()) }, () => TreasureStage(guardian), "繼續深入");
                }
            }).ToList();
            ui.Scene.Choose(Narration(Fill(stage.text)),
                new[] { $"第 {run.stage + 1}／{run.site.stages.Length} 關", ExpeditionInjury, $"秘寶：{run.site.treasure}" },
                cards, "撤出秘境", () => LeaveTreasure(false));
        }

        private void FaceGuardian(SceneLine guardian)
        {
            var run = treasureRun;
            var keeper = run.site.guardian;
            ui.Scene.SetFigures(ExpeditionFigure(), guardian);
            var lines = (keeper.lines ?? Array.Empty<RealmLine>()).Select(line => Speak(line, guardian)).ToList();
            string rewards = EffectText.DescribeExpedition(run.site.rewards, state, ExpeditionLeader, expeditionParty);
            ui.Scene.Say(lines, () => ui.Scene.Choose(
                new SceneLine { name = keeper.name, subtitle = keeper.subtitle, side = "right", figure = guardian?.figure,
                    text = $"{keeper.name}擋在秘寶之前。要取{run.site.treasure}，就得擊敗他。" },
                new[] { ExpeditionInjury, "鎮守者極強，可先回山休整" },
                new[]
                {
                    new SceneChoice
                    {
                        label = $"迎戰{keeper.name}", desc = state.SandboxOpposition(RealmContent.Battle(keeper)), tags = keeper.boss ? "首領戰" : "實戰", icon = "act_attack",
                        impact = $"勝：{rewards}　敗：{state.ExpeditionInjuryPreview(1, ExpeditionLeader, expeditionParty)}，可改日再來",
                        run = () => SceneBattle(RealmContent.Battle(keeper), won =>
                        {
                            AudioManager.Play(won ? "complete" : "page");
                            if (won)
                                ui.Scene.Say(new[] { Narration(Fill(keeper.win)) }, ClaimTreasure, "取寶");
                            else
                            {
                                string wounds = state.SettleExpeditionBattleLoss(ExpeditionLeader, expeditionParty);
                                run.log.Add(wounds);
                                ui.Scene.Say(new[] { Narration(Fill(keeper.lose) + "　" + wounds) }, () => ui.Scene.ConfirmWithdraw(() => LeaveTreasure(true)), "撤出");
                            }
                        })
                    },
                    new SceneChoice
                    {
                        label = "暫且退去", desc = "養好傷、練好武功再來。", icon = "act_defend", impact = "秘寶留在原處，地圖上仍標示",
                        run = () => ui.Scene.ConfirmWithdraw(() => LeaveTreasure(false))
                    }
                }, null, null));
        }

        private void ClaimTreasure()
        {
            var run = treasureRun;
            if (run == null) return;
            treasureRun = null;
            var rewards = state.ClaimTreasure(run.site, ExpeditionLeader, expeditionParty);
            AudioManager.Play("coin");
            var log = new List<string>(run.log) { $"{run.site.name}的秘寶已歸{state.SectLabel}所有，地圖上的標記將改為「已取」。" };
            var resultRows = Rows(run.site.rewards, rewards);
            var trInsights = RollPartyInsights(run.site.name, "realm", run.site.Guarded ? 3 : 2);
            foreach (string ins in trInsights)
            {
                log.Add(ins);
                resultRows.Add(("act_study", ins));
            }
            void ShowTreasureResult()
            {
                ui.CloseModal(force: true);
                var newTalents = NewUnseenHeroTalents();
                if (newTalents.Length > 0)
                    ui.Scene.Result($"取得秘寶・{run.site.treasure}", resultRows, log, "收下秘寶", () =>
                        CloseScene($"自{run.site.name}取得{run.site.treasure}。"),
                        "前往天賦修行取捨 ›", () => ui.ShowTalentGrowth(state, ShowTreasureResult,
                            newTalents.LastOrDefault(), backLabel: "← 返回結算"));
                else
                    ui.Scene.Result($"取得秘寶・{run.site.treasure}", resultRows, log, "收下秘寶", () =>
                        CloseScene($"自{run.site.name}取得{run.site.treasure}。"));
            }
            ShowTreasureResult();
        }

        private void LeaveTreasure(bool defeated)
        {
            var run = treasureRun;
            treasureRun = null;
            var log = run?.log.ToList() ?? new List<string>();
            log.Add(Fill(defeated ? "鎮守者太強，你退出了秘境。秘寶仍在原處等著你。" : "你撤出了秘境，秘寶仍在原處。"));
            ui.Scene.Result(run?.site.name ?? "寶物秘境", new[] { ("act_defend", ExpeditionInjury) }, log, "回山",
                () => CloseScene(run == null ? null : Fill($"你退出了{run.site.name}。")));
        }
    }
}
