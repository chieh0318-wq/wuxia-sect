using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wuxia
{
    public sealed partial class GameBootstrap
    {
        private IEnumerator CaptureS7(string directory, bool registeredDisciples = false)
        {
            capturing = true;
            AudioListener.pause = true;
            AudioListener.volume = 0;
            Directory.CreateDirectory(directory);
            const int width = 1920, height = 1080;
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var sample = new GameState(data);
                sample.Protagonist.name = "崤山掌門";
                var site = M2Data.Load<PrologueData>("prologue").locations.First();
                sample.Story.locationId = site.id;
                sample.Story.mapNode = site.node;
                if (registeredDisciples)
                {
                    // Keep the complete test party visible without scrolling in each picker.
                    sample.Disciples.RemoveRange(2, sample.Disciples.Count - 2);
                    AddS7BDisciple(sample, "s7b_elite", "許映川", "B", "A");
                    AddS7BDisciple(sample, "s7b_ordinary", "林小滿", "D", "C");
                }
                EnterCourtyard(sample, false);
                controls.enabled = false;
                view.targetTexture = target;
                view.aspect = width / (float)height;
                ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                ui.Canvas.worldCamera = view;
                ui.Canvas.planeDistance = view.nearClipPlane + .11f;

                if (registeredDisciples)
                {
                    yield return CaptureS7BPanels(Shot);
                    Application.Quit(0);
                    yield break;
                }

                ui.ShowRankLadder(state, () => ui.CloseModal(force: true));
                yield return null;
                Shot("01_rank_ladder");

                if (!AssignmentSystem.Commit(state, new[] { GameState.HeroId }))
                    throw new InvalidOperationException("S7 capture could not consume an action.");
                ui.ChooseAssignment(state, "耗行動力的活動・已用完", "farming", 1, _ => { });
                yield return null;
                Shot("02a_activity_used");
                ui.ChooseAssignment(state, "興建菜圃", "build_plot", 1, _ => { });
                yield return null;
                Shot("02b_construction_available");
                state.Protagonist.talents = new[] { "double_duty" };
                ui.ChooseAssignment(state, "兼程・選派施工門人", "build_plot", 1, _ => { });
                yield return null;
                Shot("03_talent");

                state.Apply(new Yield { silver = 10000, food = 10000 });
                recruitmentAction = data.Actions.First(action => action.type == "recruit");
                activeMethod = Recruitment.methods.First();
                recruiter = GameState.HeroId;
                accepted = 0;
                for (int i = 0; i < AssignmentSystem.SeatLimit(state, 1); i++)
                {
                    var member = new DiscipleData { id = "s7_ou_" + i, name = "外門弟子・" + (i + 1) };
                    state.Disciples.Add(member);
                    AssignmentSystem.StartAsNovice(state, member.id);
                    state.Story.assignments.Single(a => a.id == member.id).rank = 1;
                }
                if (AssignmentSystem.RankedCount(state) < state.Beds)
                    throw new InvalidOperationException("S7 capture did not fill the bed capacity.");
                UnityEngine.Random.InitState(1136);
                FillCandidates();
                yield return null;
                Shot("04a_recruit_available");
                var candidate = candidates.First(c => RecruitRestriction(c) == "");
                int before = state.Disciples.Count;
                AcceptCandidate(candidate);
                if (state.Disciples.Count != before + 1 || AssignmentSystem.Grade(state, candidate.id) != 0)
                    throw new InvalidOperationException("S7 capture could not recruit a novice above the bed limit.");
                yield return null;
                Shot("04b_recruit_novice");
                AssignmentSystem.Credit(state, candidate.id, 12);
                if (AssignmentSystem.PromotionBlock(state, candidate.id) != "外門名額已滿")
                    throw new InvalidOperationException("S7 capture could not exercise a full promotion quota.");
                ui.ShowRankLadder(state, () => ui.CloseModal(force: true));
                yield return null;
                Shot("04c_promotion_full");

                foreach (string id in new[] { "huayue", "yeyu", "heisong", "taishan_xiangma" })
                {
                    var faction = GameState.FindFaction(id);
                    ui.ShowCreation($"攻山・{faction.Label}", AssaultRanks(faction).Split('\n'),
                        new[] { ("返回", (Action)(() => ui.CloseModal(force: true))) }, null, keepLinesWhole: true);
                    yield return null;
                    Shot("05_roster_" + id);
                }

                var foe = GameState.FindFaction("funiu");
                var raid = new SectRaid { faction = foe.id, target = state.StartNode, detected = true, due = state.MonthStamp };
                state.Story.sectRaid = raid;
                ShowRaidDesk();
                yield return null;
                Shot("06_raid");
                StartDefensiveCampaign();
                yield return null;
                if (!campaignOpen) throw new InvalidOperationException("S7 campaign view did not open.");
                Shot("07_campaign");
            }
            finally
            {
                view.targetTexture = null;
                RenderTexture.active = previous;
                Destroy(target);
                Destroy(pixels);
            }
            Application.Quit(0);

            void Shot(string name)
            {
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(view, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), pixels.EncodeToPNG());
                Debug.Log("[S7 Capture] " + name);
            }
        }

        private static DiscipleData AddS7BDisciple(GameState sample, string id, string name, string rank, string cap)
        {
            var member = new DiscipleData
            {
                id = id, name = name, title = AssignmentSystem.Ladder[0].Name, gender = "男", age = 18,
                rank = rank, cap = cap, lines = RankSystem.Seed(null, rank, cap, RankSystem.BaseCap, RankSystem.BaseRank),
                look = CharacterFactory.ForRecruit("男", AssignmentSystem.Ladder[0].Name)
            };
            sample.Disciples.Add(member);
            AssignmentSystem.StartAsNovice(sample, id);
            return member;
        }

        private IEnumerator CaptureS7BPanels(Action<string> shot)
        {
            const string elite = "s7b_elite";
            const string travel = "行軍前往・洛陽";
            int canvasOrder = ui.Canvas.sortingOrder;
            var method = Recruitment.methods.Single(entry => entry.id == ElevationMethodId);
            ui.ChooseAssignment(state, "興建菜圃", "build_plot", 1, _ => { });
            yield return null;
            shot("01a_construction");
            ui.ChooseAssignment(state, "採集建材", "gather_materials", 1, _ => { }, apCost: 1);
            yield return null;
            shot("01b_chores");

            ui.ChooseMapAssignment(state, travel, _ => { });
            yield return null;
            shot("02_travel_before");
            ui.CloseModal(force: true);
            ui.Canvas.sortingOrder = canvasOrder;

            var recruitmentAction = data.Actions.First(action => action.type == "recruit");
            RunAction(recruitmentAction);
            yield return null;
            shot("03a_recruitment");
            ui.CloseModal(force: true);
            if (!state.TrySpendAp(state.ActionPoints, "s7b_capture") || state.ActionPoints != 0)
                throw new InvalidOperationException("S7B capture could not exhaust action points.");
            RunAction(recruitmentAction);
            if (!ui.ModalOpen)
                throw new InvalidOperationException("S7B recruitment menu did not open with zero action points.");
            yield return null;
            shot("03b_recruitment_zero_ap");
            state.RefillAp();
            ShowElevation(method);
            yield return null;
            shot("03c_candidates");

            ResolveElevation(method, elite);
            if (AssignmentSystem.Grade(state, elite) != 1)
                throw new InvalidOperationException("S7B capture could not elevate the standout disciple.");
            yield return null;
            shot("04a_elevated");
            ui.ChooseMapAssignment(state, travel, _ => { });
            yield return null;
            shot("04b_travel_after");
            ui.CloseModal(force: true);
            ui.Canvas.sortingOrder = canvasOrder;

            ui.ShowRankLadder(state, () => ui.CloseModal(force: true));
            yield return null;
            shot("05a_rank_ladder");
            ui.CloseModal(force: true);
            sectRosterMode = true;
            ShowCharacterDirectory(2, "s7b_ordinary");
            yield return null;
            shot("05b_roster");
            ui.CloseModal(force: true);

            var other = state.Disciples.Single(d => d.id == "s7b_ordinary");
            other.lines = RankSystem.Seed(null, "B", "A", RankSystem.BaseCap, RankSystem.BaseRank);
            int missing = AssignmentSystem.SeatLimit(state, 1) - state.Disciples.Count(d => AssignmentSystem.Grade(state, d.id) == 1);
            for (int i = 0; i < missing; i++)
            {
                var filler = AddS7BDisciple(state, "s7b_outer_" + i, "外門弟子・" + (i + 1), "D", "C");
                state.Story.assignments.Single(a => a.id == filler.id).rank = 1;
            }
            ShowElevation(method);
            yield return null;
            shot("06_outer_full");

            state.Disciples.RemoveAll(d => d.id == "s7b_outer_0");
            int bedsNeeded = state.Beds - AssignmentSystem.RankedCount(state);
            for (int i = 0; i < bedsNeeded; i++)
            {
                var filler = AddS7BDisciple(state, "s7b_inner_" + i, "內門弟子・" + (i + 1), "D", "C");
                state.Story.assignments.Single(a => a.id == filler.id).rank = 2;
            }
            ShowElevation(method);
            yield return null;
            shot("07_beds_full");
        }
    }
}
