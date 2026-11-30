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
        private IEnumerator CaptureS7(string directory)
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
                EnterCourtyard(sample, false);
                controls.enabled = false;
                view.targetTexture = target;
                view.aspect = width / (float)height;
                ui.Canvas.renderMode = RenderMode.ScreenSpaceCamera;
                ui.Canvas.worldCamera = view;
                ui.Canvas.planeDistance = view.nearClipPlane + .11f;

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
    }
}
