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
        private IEnumerator CaptureSandbox(string directory)
        {
            capturing = true;
            Directory.CreateDirectory(directory);
            const int width = 1600, height = 900;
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

                var party = new[] { GameState.HeroId }.Concat(state.Disciples.Take(9).Select(d => d.id)).ToList();
                while (party.Count < 10)
                {
                    int slot = party.Count;
                    var member = new DiscipleData
                    {
                        id = $"s5-shot-{slot}", name = $"崤山弟子・{slot}", rank = "C", cap = "B",
                        lines = RankSystem.Seed(null, "C", "B", "C", "D"), portrait = "npc_am02", gender = "男"
                    };
                    state.Disciples.Add(member);
                    party.Add(member.id);
                }

                var faction = GameState.FindFaction("huayue");
                var node = WorldMapData.Load().Nodes[faction.seat];
                ui.ChooseMapAssignment(state, $"舉派攻山・{node.Label}", _ => { }, AssaultRanks(faction));
                yield return null;
                Shot("01_assault_preview");
                ui.CloseModal(force: true);

                var small = state.AssaultBattleRequest(faction, party.Take(3).ToArray());
                var full = state.AssaultBattleRequest(faction, party.ToArray());
                ui.StartTurnBattle(state, small, this, captureRound: _ => { });
                yield return null;
                Shot("02_assault_battle");
                ui.CloseBattle();

                var realm = SecretRealms.All.First(r => r.id == "sword_tomb");
                expeditionParty = small.expeditionParty;
                StartSecretRealm("循跡探訪", realm);
                yield return null;
                Shot("03_realm_entrance");
                var fight = RealmContent.Battle(realm.boss, BattleGround.MountainGate);
                fight.expeditionParty = expeditionParty;
                ui.Scene.Hide();
                ui.StartTurnBattle(state, fight, this, captureRound: _ => { });
                yield return null;
                Shot("04_realm_battle");
                ui.CloseBattle();
                ui.Scene.Close();

                var catalog = new BattleCatalog();
                var a = BattleSetup.Create(state, small, catalog);
                var b = BattleSetup.Create(state, full, catalog);
                var first = a.enemies.First(e => e.gateRank == 1);
                var second = b.enemies.Single(e => e.memberId == first.memberId);
                ui.ShowCreation("攻山戰鬥數值檢視", new[]
                {
                    $"{faction.Label}名宿　{first.name}{first.RankLabel}",
                    Detail(a.party.Count, first),
                    Detail(b.party.Count, second)
                }, new[] { ("關閉", (Action)(() => ui.CloseModal(force: true))) }, null);
                yield return null;
                Shot("05_same_elder_3_and_10");
            }
            finally
            {
                view.targetTexture = null;
                RenderTexture.active = previous;
                Destroy(target);
                Destroy(pixels);
            }
            Debug.Log("[S5 Capture] Five screenshots saved.");
            Application.Quit(0);

            string Detail(int count, BattleCombatant unit) =>
                $"我方 {count} 人｜{unit.name}{unit.RankLabel}　氣血 {unit.maxHp}　外功 {unit.attack}　內功 {unit.internalAttack}　"
                + $"外防 {unit.outerDefense}　內防 {unit.innerDefense}　速度 {unit.speed}";

            void Shot(string name)
            {
                Canvas.ForceUpdateCanvases();
                RenderPipeline.SubmitRenderRequest(view, new UniversalRenderPipeline.SingleCameraRequest { destination = target });
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), pixels.EncodeToPNG());
                Debug.Log("[S5 Capture] " + name);
            }
        }
    }
}
