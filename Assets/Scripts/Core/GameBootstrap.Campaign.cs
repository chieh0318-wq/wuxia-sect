using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private bool campaignOpen;

        private void ChooseTraining(ActionData action, string[] party)
        {
            if (AssignmentSystem.Block(state, party[0]) is string blocked)
            {
                ui.Message(blocked);
                return;
            }
            string member = party[0];
            var art = state.CurrentStudy(member, out _);
            var line = state.CurrentStudyLine(member);
            float gain = GameState.PracticeProgressFor(line, state.TrainingGain(member, line, art));
            ui.ShowCreation("修習武學", new[] { state.StudyLabel(member), $"本次預估進度 +{gain:0.#}" },
                new[] {
                    ("開始修習", (Action)(() => {
                        ui.CloseModal(force: true);
                        ExecuteAssignedAction(action, party, personalPractice: true);
                    })),
                    ("指派修習", (Action)(() => OpenStudyOrders(member, () => ChooseTraining(action, party)))),
                    ("返回", (Action)(() => ui.CloseModal(force: true)))
                }, null);
        }

        private void ShowRaidDesk()
        {
            var raid = state.Story.sectRaid;
            var lines = new List<string>();
            var buttons = new List<(string, Action)> { ("關閉", () => ui.CloseModal(force: true)) };
            if (state.FactionWorld.envoy != null) buttons.Add(("來使 ›", ShowFactionEnvoy));
            // v1129 S2C: 包圍網 status, and joining a league against another realm.
            if (state.VigilanceStatus() is string vigilLine) lines.Add(vigilLine); // v1129 T43: 警戒中／警戒解除
            if (state.LeagueStatus() is string leagueLine) lines.Add(leagueLine);
            bool canJoin = state.League.Active && state.LeagueJoinBlock() == null;
            if (canJoin) buttons.Add(("加入包圍網 ›", () => { ui.Message(state.JoinLeague()); ui.Refresh(state); if (!capturing) state.Save(); ShowRaidDesk(); }));
            int header = 2 + (state.FactionWorld.envoy != null ? 1 : 0) + (canJoin ? 1 : 0);
            buttons.Add(($"難度：{state.FactionDifficultyLabel}", () =>
            {
                state.FactionWorld.difficulty = (state.FactionWorld.difficulty + 1) % 3;
                if (!capturing) state.Save();
                ShowRaidDesk();
            }));
            if (raid == null)
                lines.Add("目前山道平靜。加蓋城牆、哨塔和候訊房，可加強守備並及早掌握敵軍。");
            else
            {
                if (raid.detected)
                {
                    var foe = GameState.FindFaction(raid.faction);
                    int month = (raid.due - 1) % 12 + 1;
                    lines.Add($"{foe.Label}從{state.WarNode(foe.seat)}派人來犯，預計{month}月抵達{state.WarNode(raid.target)}。");
                    lines.Add($"守備加成 {raid.preparation}（城牆哨塔 +{state.GateWorks(raid)}）　{(raid.counter == "disrupted" ? "敵方斥候失聯" : "")}");
                    lines.Add("來犯名冊");
                    lines.AddRange(state.RaidRosterText(raid).Split('\n'));
                    var lent = state.RaidAidUnits(raid);
                    lines.Add(lent.Length == 0 ? "助陣　無" : $"助陣　{string.Join("、", lent.Select(u => u.Name))}");
                    if (raid.foeHelpers is { Length: > 0 })
                        lines.Add($"各派來犯　{string.Join("、", raid.foeHelpers.Select(h => h.name))}（掌門皆未親至）");
                    lines.Add("守山時全員上場：場上四人，其餘在後備輪替。");
                }
                else lines.Add(state.RaidReady ? "敵軍突然現身，守軍來不及選陣。" : "山道出現陌生人馬，來犯者身分未明。");
                lines.AddRange(state.DefenseReachLines(raid)); // v1129 T44 守城支援距離
                if (state.RaidReady)
                {
                    buttons.Add(("門派戰役 ›", StartDefensiveCampaign));
                    buttons.Add(("親守山門 ›", StartGateDefense));
                }
                else
                {
                    Add("遣細作", RaidOrder.Scout, 1);
                    Add("指派守將", RaidOrder.Garrison, 10);
                    Add("預先佈防", RaidOrder.Prepare, 1);
                    if (state.RaidAidOffer(raid) is string offer) lines.Add(offer);
                    Add("號召援軍", RaidOrder.Reinforce, 1);
                    Add("散布假消息", RaidOrder.Rumor, 1);
                    Add("刺殺敵探", RaidOrder.Intercept, 1);
                    Add("收買內線・銀兩 20", RaidOrder.Bribe, 1);
                }
            }
            if (raid != null && state.RaidReady) header += 2;
            ui.ShowCreation("山門軍情", lines.ToArray(), buttons.Take(header).ToArray(), null, keepLinesWhole: true);
            foreach (var option in buttons.Skip(header))
                ui.CreationChoice(option.Item1, "派人後使用本旬行動次數。", null, option.Item2);

            void Add(string label, RaidOrder order, int limit)
            {
                string blocked = state.RaidBlock(order);
                if (blocked != null)
                {
                    lines.Add($"{label}｜{blocked}");
                    return;
                }
                // v1129 T44: a 守將 must be at the target or reach it in time; the picker shows the real days.
                bool garrison = order == RaidOrder.Garrison;
                buttons.Add((label + " ›", () => ui.ChooseAssignment(state, label, "campaign", limit, party =>
                {
                    string result = state.RunRaidOrder(order, party);
                    ui.Refresh(state);
                    ShowRaidDesk();
                    ui.Message(result);
                }, ShowRaidDesk, id => state.RaidChance(order, id),
                    preview: garrison ? (Func<string, string>)(id => $"{state.SparName(id)}：{state.DefenseReachOf(raid, id).Reason}") : null,
                    extraBlock: garrison ? (Func<string, string>)(id => state.DefenseReachBlock(raid, id)) : null)));
            }
        }

        private void StartDefensiveCampaign()
        {
            if (!state.RaidReady || campaignOpen) return;
            var raid = state.Story.sectRaid;
            var foe = GameState.FindFaction(raid.faction);
            // v1129 S2C 守方全員上場: assigned 守將 first, then everyone able at home (four on the field, the rest in reserve).
            var guards = state.DefenseRoster(raid);
            if (guards.Length == 0) { ui.Message(state.FinishRaid(false, NoDefenderPrefix(raid))); ShowRaidDesk(); return; }
            ui.CloseModal(force: true);
            OpenCampaign(new SectCampaign(state, guards, foe, raid),
                $"門派戰役　{state.WarNode(raid.target)}守備", foe, 0, () => state.RaidReady, won =>
                {
                    if (won) foreach (string id in guards) AssignmentSystem.Credit(state, id, 2);
                    // v1129 S2ECON: the attacking house's commander fell at our gate — its 客卿 scatter.
                    string scattered = won && foe != null ? state.KeqingEmployerFell(foe.id, "主將敗於山門") : null;
                    ui.Message(state.FinishRaid(won) + (scattered != null ? "\n" + scattered : ""));
                    if (!capturing) state.Save();
                }, ShowRaidDesk);
        }

        /// <summary>v1129 T44: same empty-roster outcome as before; the prefix says when distance (not injury) left the node bare.</summary>
        private string NoDefenderPrefix(SectRaid raid) =>
            state.DefenseRoster(raid, ignoreDistance: true).Length > 0 ? "無人趕得及馳援，" : "山中無將可出戰。";

        private void StartGateDefense()
        {
            if (!state.RaidReady || campaignOpen || ui.BattleOpen) return;
            var raid = state.Story.sectRaid;
            var foe = GameState.FindFaction(raid.faction);
            if (foe == null) return;
            var guards = state.DefenseRoster(raid);
            if (guards.Length == 0) { ui.Message(state.FinishRaid(false, NoDefenderPrefix(raid))); ShowRaidDesk(); return; }
            ui.CloseModal(force: true);
            if (controls != null) controls.enabled = false;
            foreach (string id in guards) state.StrainRecruit(id);
            var refusals = new List<string>();
            string captives = null;
            var enemyPeople = state.RaidRoster(raid);
            if (enemyPeople.Length == 0)
            {
                ui.Message(state.FinishRaid(true, "來犯者已撤離。"));
                ShowRaidDesk();
                return;
            }
            var lead = enemyPeople[0];
            ui.StartTurnBattle(state, new BattleRequest
            {
                ground = BattleGround.MountainGate, encounter = BattleEncounter.Boss,
                defendingGate = true, gateFaction = foe, expeditionParty = guards,
                defenseBonus = state.GateWorks(raid) + raid.preparation,
                enemyLeadName = lead.name,
                enemyLeadPortrait = lead.portrait,
                leadAsStandee = true, commanderDuel = lead.name == foe.leader,
                enemyCount = enemyPeople.Length, enemyPeople = enemyPeople,
                difficulty = state.AssaultDifficulty(foe),
                foeGuests = raid.foeHelpers,
                allyGuests = raid.helpers ?? (string.IsNullOrEmpty(raid.aidFaction) ? Array.Empty<WarHelper>()
                    : new[] { new WarHelper { faction = raid.aidFaction, name = raid.aidName, rank = raid.aidRank, role = "elder" } }),
                onBattleRefusal = refusals.Add,
                onGateAftermath = outcomes => captives = state.TakeGatePrisoners(outcomes),
                onComplete = won =>
                {
                    if (controls != null) controls.enabled = true;
                    if (won) foreach (string id in guards) AssignmentSystem.Credit(state, id, 2);
                    var scattered = won ? state.KeqingEmployerFell(foe.id, "主將敗於山門") : null;
                    var lines = new[] { state.FinishRaid(won), scattered, captives }.Concat(refusals)
                        .Where(line => !string.IsNullOrEmpty(line)).ToArray();
                    if (!capturing) state.Save();
                    ui.Refresh(state);
                    ShowCommands();
                    ui.ShowCreation("山門戰報", lines, new (string, Action)[]
                    {
                        ("查看俘虜名冊 ›", ShowGatePrisoners),
                        ("收起軍報", () => ui.CloseModal(force: true))
                    }, null);
                }
            }, this);
        }

        private void ShowGatePrisoners()
        {
            var buttons = state.GatePrisoners.Where(p => p.Available).Select(p =>
                ($"{p.name}・{GameState.FindFaction(p.faction)?.Label ?? p.faction}{(p.held ? "（收押）" : "")}", (Action)(() => ShowGatePrisoner(p)))).ToList();
            buttons.Add(("關閉", () => ui.CloseModal(force: true)));
            ui.ShowCreation("山門俘虜", new[] { buttons.Count == 1 ? "守門弟子來報：「石室中無人待審。」"
                : "守門弟子移來一盞油燈，將戰後留在山中的名冊呈上。" }, buttons.ToArray(), null);
        }

        private void ShowGatePrisoner(GatePrisoner p)
        {
            var buttons = new List<(string, Action)>();
            void Add(string label, PrisonerOrder order, bool gift = false) => buttons.Add((label, () =>
            {
                var (line, recruit) = state.ResolvePrisoner(p, order, gift, UnityEngine.Random.value);
                if (recruit != null) world.SpawnDisciple(recruit);
                if (!capturing) state.Save();
                ui.Refresh(state);
                ShowCommands();
                ui.ShowCreation(p.name, new[] { line }, new (string, Action)[] { ("回名冊", ShowGatePrisoners) }, null);
            }));
            Add($"勸誘（{state.PersuadePrisonerChance(p, false):P0}）", PrisonerOrder.Persuade);
            Add($"贈銀 {GameState.PrisonerGift} 再勸（{state.PersuadePrisonerChance(p, true):P0}）", PrisonerOrder.Persuade, true);
            if (!p.held) Add("暫押石室", PrisonerOrder.Hold);
            Add("解縛釋放", PrisonerOrder.Release);
            if (p.held) Add("下令處斬", PrisonerOrder.Execute);
            buttons.Add(("回名冊", ShowGatePrisoners));
            ui.ShowCreation(p.name, new[] { p.held ? "石室中燈火微明。囚者抬頭默候。"
                : "階前山風未止。來人衣上血跡已乾，仍站得筆直。" }, buttons.ToArray(), null);
        }

        private string AssaultRanks(MapFaction foe) => state.SandboxOpposition(state.AssaultBattleRequest(foe));

        private string PartyRanks(string[] party) => "我方　" + string.Join("、", party.Select(id =>
        {
            var member = state.Disciples.Find(d => d.id == id);
            string rank = id == GameState.HeroId ? state.FighterRank(state.Protagonist.lines, state.Protagonist.weapon)
                : member == null ? "尚待探明" : state.FighterRank(member);
            return $"{state.SparName(id)}【{rank}】";
        }));

        private void StartOffensiveCampaign(MapNode node, MapFaction foe, Action<string> finished)
        {
            if (campaignOpen || ui.BattleOpen) return;
            if (state.CampaignBlock(node, foe) is string initialBlock) { finished(initialBlock); return; }

            // Strictly use arrived world-map expedition party at this node if present (no teleporting home disciples).
            var arrived = state.PartyNode == node.id && state.ArrivedMapParty is { Length: > 0 }
                ? state.ArrivedMapParty.Distinct().ToArray()
                : Array.Empty<string>();

            void LaunchMartialAssault(string[] party)
            {
                if (state.AssaultPartyBlock(node, foe, party) is string blocked) { finished(blocked); return; }
                ChooseAssaultAid(party);
            }

            // v1129 S2C: before the gate — league fighters arrive by themselves; otherwise one neighbour may be asked.
            void ChooseAssaultAid(string[] party)
            {
                var invited = new List<WarHelper>();
                var lines = AssaultRanks(foe).Split('\n').Append(PartyRanks(party)).ToList();
                var allied = state.LeagueAssaultHelpers(foe);
                var guarding = state.DefenderLeagueHelpers(foe);
                var options = state.AssaultAidOptions(node.id, foe);
                string far = state.AidTooFar(node.id, foe.id);

                if (allied.Length > 0)
                    lines.Add($"盟中各派依約遣人助陣：{string.Join("、", allied.Select(h => h.name))}。諸派掌門坐鎮本山，未曾親至。");
                if (guarding.Length > 0)
                    lines.Add($"{foe.Label}的盟友亦遣人守山：{string.Join("、", guarding.Select(h => h.name))}。");
                if (options.Length > 0)
                    lines.Add(state.AssaultAidMode(foe) == AidMode.League
                        ? "包圍網之際，可再請一家鄰近門派：至多三人，掌門不出。"
                        : $"可請一家鄰近（{GameState.AidNeighborDays} 日路程內）門派助陣：至多三人，掌門長老合計至多一人，攻山不帶掌門。");
                if (far != null) lines.Add(far);
                var buttons = options.Select(o => ($"請{o.faction.Label}助陣（約 {Mathf.RoundToInt(o.chance * 100)}%）", (Action)(() =>
                {
                    string reply = state.InviteAssaultAid(o.faction, foe, node.id, o.chance, invited);
                    ui.Refresh(state);
                    ui.ShowCreation("攻山・請援", new[] { reply }, new (string, Action)[]
                    {
                        ("攻山 ›", () => { ui.CloseModal(force: true); Fight(party, invited); })
                    }, null);
                }))).ToList();
                buttons.Add(("逕自攻山 ›", () => { ui.CloseModal(force: true); Fight(party, invited); }));
                ui.ShowCreation($"攻山・{node.Label}", lines.ToArray(), buttons.ToArray(), null, keepLinesWhole: true);
            }

            void Fight(string[] party, List<WarHelper> invited)
            {
                if (campaignOpen || ui.BattleOpen) return;
                if (state.AssaultPartyBlock(node, foe, party) is string blocked) { finished(blocked); return; }
                string prisonerReport = null;
                var refusals = new List<string>();
                var req = state.AssaultBattleRequest(foe, party, invited);
                req.onBattleRefusal = refusals.Add;
                req.onGateAftermath = outcomes => prisonerReport = state.TakeGatePrisoners(outcomes);
                req.onComplete = won =>
                    {
                        int fameBefore = state.Reputation;
                        string leagueNews = null, ultimateNews = "";
                        if (won)
                        {
                            state.KeqingEmployerFell(foe.id, "總舵失守"); // v1129 S2ECON
                            state.Story.heldNodes = (state.Story.heldNodes ?? Array.Empty<string>()).Append(node.id).Distinct().ToArray();
                            state.ClaimStrongholdFromAI(node.id, foe.id);
                            state.StartConsolidation(); // v1129 S: 安撫 the new stronghold before the next 攻山
                            state.ApplyEffects(new[] { new GameEffect { key = "relation", @ref = foe.id, value = -25 } });
                            state.Apply(new Yield { reputation = GameState.CampaignWinReputation, silver = 35, food = 25 });
                            foreach (string id in party) AssignmentSystem.Credit(state, id, 3);
                            leagueNews = state.PopLeagueNotice(); // v1129 S2C: e.g. a member's seat fell → league dwindles
                            ultimateNews = state.FactionUltimateNews(); // v1129 T42B: taking a seat issues its full 武學 set
                        }
                        else
                        {
                            state.Apply(new Yield { reputation = -2 });
                        }
                        ui.Refresh(state);
                        ShowCommands();
                        finished((won
                            ? $"傾巢攻山大捷！我方 {party.Length} 人擊敗{foe.Label}守山眾高手，奪下{node.Label}（已可切入該據點建設或拆除原有建築）！銀兩＋35、糧食＋25、聲望＋{state.Reputation - fameBefore}。" +
                              (state.Story.siegeReadyXun > state.XunStamp ? $"新地須安撫 {state.Story.siegeReadyXun - state.XunStamp} 旬，方可再攻山。" : "")
                            : $"攻山失利，{foe.Label}守山高手頑強，眾人負傷撤回（聲望 −2）。")
                            + (leagueNews != null ? "\n" + leagueNews : "")
                            + ultimateNews
                            + (!string.IsNullOrEmpty(prisonerReport) ? "\n" + prisonerReport : "")
                            + (refusals.Count > 0 ? "\n" + string.Join("\n", refusals) : "")
                            + (!string.IsNullOrEmpty(prisonerReport) && state.GatePrisoners.Any(p => p.Available)
                                ? "\n守門弟子請示：「掌門可往人事名冊，親自發落俘虜。」" : ""));
                        if (won && node.id == "xiaoshan" && state.RouteFlag("reclaimed_xiaoshan") == 0)
                            TriggerReclaimXiaoshanStory();
                };
                ui.StartTurnBattle(state, req, this, approveStart: () =>
                {
                    string blocked = state.BeginAssault(node, foe, party, refusals.FirstOrDefault());
                    if (blocked == null)
                    {
                        if (!capturing) state.Save();
                        return true;
                    }
                    finished(blocked);
                    return false;
                });
            }

            if (arrived.Length > 0)
            {
                LaunchMartialAssault(arrived);
                return;
            }
            // No pre-staged party: allow dispatching unlimited sect members (all-out sect assault!).
            ui.ChooseMapAssignment(state, $"舉派攻山・{node.Label}（不限人數）", LaunchMartialAssault, AssaultRanks(foe));
        }

        /// <summary>v1129 #5: Special restoration story when the player reclaims the ancestral Xiaoshan mountain gate.</summary>
        private void TriggerReclaimXiaoshanStory()
        {
            state.ApplyEffects(new[] { new GameEffect { key = "flag", @ref = "reclaimed_xiaoshan", value = 1 } });
            int fameBefore = state.Reputation;
            state.Apply(new Yield { reputation = 25, silver = 80, materials = 30 });
            ui.Refresh(state);
            string curName = state.SectName;
            string[] lines =
            {
                "晨鐘再響，劍光劃破崤山重霧。當你一步步踏上當年被迫辭別的石階，三進院落雖已蒙塵，香案上祖師牌位與師父昔年手植的老松猶在。",
                $"眾弟子於山門前齊聲高呼，並於後山密室起出師門舊藏（銀兩 +80、材料 +30、中立名氣 +{state.Reputation - fameBefore}）。",
                $"如今故土重光，江湖各方皆矚目於此——你要重舉昔年【崤山劍門】大旗，抑或沿用如今闖出名號的【{curName}】開創新局？"
            };
            ui.ShowCreation("光復崤山・重返故土", lines, new (string, Action)[]
            {
                ($"重舉【崤山劍門】大旗（聲望再 +{state.ReputationEffect(10)}）", () =>
                {
                    state.Story.customSectName = "崤山劍門";
                    state.Apply(new Yield { reputation = 10 });
                    ui.CloseModal(force: true);
                    ui.Refresh(state);
                    ShowCommands();
                    ui.Message($"【崤山劍門】旗號重懸兩京古道，天下武林震動！（聲望再 +{state.ReputationEffect(10)}）");
                }),
                ($"沿用【{curName}】開創新局（銀 +40・聲望 +{state.ReputationEffect(5)}）", () =>
                {
                    state.Apply(new Yield { silver = 40, reputation = 5 });
                    ui.CloseModal(force: true);
                    ui.Refresh(state);
                    ShowCommands();
                    ui.Message($"以【{curName}】之名坐鎮崤山故地，舊脈新生！（銀兩 +40、聲望 +{state.ReputationEffect(5)}）");
                })
            }, null);
        }

        private void OpenCampaign(SectCampaign battle, string title, MapFaction faction, int apCost, Func<bool> begin,
            Action<bool> finish, Action back)
        {
            if (capturing) captureCampaign = battle;
            campaignOpen = true;
            controls.enabled = false;
            void Close()
            {
                campaignOpen = false;
                controls.enabled = map == null || !map.IsOpen;
            }
            var layer = ui.Canvas;
            int previousOrder = layer.sortingOrder;
            layer.sortingOrder = 60;
            ui.ShowCampaign(battle, title, this, state, faction, apCost, begin, won =>
            {
                layer.sortingOrder = previousOrder;
                Close();
                finish(won);
                ui.Refresh(state);
                ShowCommands();
            }, () => { layer.sortingOrder = previousOrder; Close(); back?.Invoke(); }, capturing);
        }
    }
}
