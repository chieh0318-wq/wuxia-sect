using System;
using System.Collections.Generic;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Wuxia
{
    internal static class RuntimeEntry
    {
        internal static bool MuteAudio { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void MuteAutomationAudio()
        {
            string[] args = Environment.GetCommandLineArgs();
            MuteAudio = Application.isBatchMode || args.Contains("-wuxiaCapture") ||
                args.Contains("-wuxiaCaptureRes") || args.Contains("-wuxiaQuitAfter") ||
                args.Contains("-wuxiaDiplomacyCapture") || args.Contains("-wuxiaSeasonCapture") ||
                args.Contains("-runTests");
            if (MuteAudio)
            {
                AudioListener.volume = 0;
                AudioListener.pause = true;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (UnityEngine.Object.FindAnyObjectByType<GameBootstrap>() == null)
                new GameObject("GameBootstrap").AddComponent<GameBootstrap>();
        }
    }

    public sealed partial class GameBootstrap : MonoBehaviour
    {
        private GameState state;
        private GameData data;
        private SectUI ui;
        private Courtyard world;
        private Camera view;
        private ActionData buildAction;
        private BuildingData buildChoice;
        private bool choosingBuilding;
        private TutorialGuide tutorial;
        private CameraController controls;
        private bool courtyardReady;
        private BuildingData openBuilding;

        private void Awake()
        {
            string[] args = Environment.GetCommandLineArgs();
            int capture = Array.IndexOf(args, "-wuxiaCapture");
            int diplomacyCapture = Array.IndexOf(args, "-wuxiaDiplomacyCapture");
            if (!Application.isBatchMode && capture < 0 && diplomacyCapture < 0)
            {
                int sysW = Display.main != null && Display.main.systemWidth >= 1600 ? Display.main.systemWidth : 1920;
                int sysH = Display.main != null && Display.main.systemHeight >= 900 ? Display.main.systemHeight : 1080;
                if (Screen.width < 1600 || Screen.height < 900)
                    Screen.SetResolution(sysW, sysH, FullScreenMode.FullScreenWindow);
            }
            GameState.ShareUiLive = !Application.isBatchMode && capture < 0 && diplomacyCapture < 0; // v1129 T50 share picker
            BootStep("scene", ConfigureScene);
            AudioManager.CurrentState = () => state;
            AudioManager.Initialize(); // M2-B audio
            BootStep("HUD", () => ui = new SectUI(RequestEndMonth)); // v1126e #5: confirm while AP is left
            BootStep("data", () => data = GameData.Load());
            if (ui == null || data == null)
                return;
            if (controls != null)
            {
                controls.Changed += trigger => tutorial?.Record(trigger);
                controls.enabled = false;
            }
            ui.ApInspected += () => tutorial?.Record("inspect_ap");
            ShowTitle();
            if (capture >= 0 && capture + 1 < args.Length)
                StartCoroutine(Capture(args[capture + 1]));
            else if (Array.IndexOf(args, "-wuxiaSeasonCapture") is int seasonCapture &&
                seasonCapture >= 0 && seasonCapture + 1 < args.Length)
                StartCoroutine(CaptureSeasons(args[seasonCapture + 1]));
            else if (Application.isBatchMode && Array.IndexOf(args, "-wuxiaSandboxCapture") is int sandboxCapture &&
                sandboxCapture >= 0 && sandboxCapture + 1 < args.Length)
                StartCoroutine(CaptureSandbox(args[sandboxCapture + 1]));
            else if (Application.isBatchMode && Array.IndexOf(args, "-wuxiaS7Capture") is int s7Capture &&
                s7Capture >= 0 && s7Capture + 1 < args.Length)
                StartCoroutine(CaptureS7(args[s7Capture + 1]));
            else if (Application.isBatchMode && Array.IndexOf(args, "-wuxiaS7BCapture") is int s7bCapture &&
                s7bCapture >= 0 && s7bCapture + 1 < args.Length)
                StartCoroutine(CaptureS7(args[s7bCapture + 1], registeredDisciples: true));
            else if (diplomacyCapture >= 0 && diplomacyCapture + 1 < args.Length)
                StartCoroutine(CaptureDiplomacy(args[diplomacyCapture + 1]));
            // Smoke tests: "-wuxiaQuitAfter 20" exits cleanly after N seconds so no process has to be killed.
            int quit = Array.IndexOf(args, "-wuxiaQuitAfter");
            if (quit >= 0 && quit + 1 < args.Length && float.TryParse(args[quit + 1],
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds))
                StartCoroutine(QuitAfter(seconds));
        }

        private static System.Collections.IEnumerator QuitAfter(float seconds)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(1, seconds));
            Debug.Log($"[Smoke] Quitting after {seconds:0} s.");
            Application.Quit(0);
        }

        private void ShowTitle()
        {
            ui.ShowTitle(data.Start.sectName, StartNewGame,
                GameState.HasSave ? ContinueGame : null);
        }

        private void ContinueGame() => ShowLoadSlots(ShowTitle);

        private void ShowSaveSlots(Action back)
        {
            ui.ShowSaveSlots(true, GameState.ReadSlotInfo, slot =>
            {
                if (state == null) return;
                bool ok = state.SaveToSlot(slot);
                ui.Message(ok ? $"已儲存至【{GameState.SlotLabel(slot)}】（{state.Date}）" : "儲存失敗，請稍後再試。");
                ShowSaveSlots(back);
            }, slot =>
            {
                GameState.DeleteSlot(slot);
                ShowSaveSlots(back);
            }, back);
        }

        private void ShowLoadSlots(Action back)
        {
            ui.ShowSaveSlots(false, GameState.ReadSlotInfo, slot =>
            {
                GameState saved = GameState.LoadFromSlot(data, slot);
                if (saved == null)
                {
                    ui.ShowModal("讀取存檔", new[] { "此存檔已損毀或版本不符，無法讀取。" }, closed: () => ShowLoadSlots(back));
                    return;
                }
                ui.CloseModal(force: true);
                ui.CloseDialogue();
                ui.CloseBuilding();
                bool tutDone = (saved.Story?.flags ?? Array.Empty<StoryValue>())
                    .Any(f => f != null && f.id == "tut_done" && f.value > 0);
                EnterCourtyard(saved, !tutDone, resumeTutorial: !tutDone);
            }, slot =>
            {
                GameState.DeleteSlot(slot);
                ShowLoadSlots(back);
            }, back);
        }

        private void EnterCourtyard(GameState next, bool startTutorial, bool resumeTutorial = false)
        {
            ResetSeasonPresentation(next);
            state = next;
            ui.CreationCancel = null;
            ui.GoalsFromSystem = () => ui.ShowSectGoals(next, ui.ShowSystemMenu);
            ui.ReturnToTitleFromSystem = ReturnToTitle;
            ui.SaveFromSystem = SaveFromSystem;
            ui.LoadFromSystem = () => LoadSavedGame(ui.ShowSystemMenu);
            ui.OpenSaveSlotsMenu = () => ShowSaveSlots(ui.ShowSystemMenu);
            ui.OpenLoadSlotsMenu = () => ShowLoadSlots(ui.ShowSystemMenu);
            if (!capturing)
            {
                state.ChooseEnvoy = (action, faction, selected) => ui.ChooseDiplomaticAssignment(state, action, faction, selected);
                state.ChooseMapParty = (title, selected) => ui.ChooseMapAssignment(state, title, selected);
            }
            ui.CloseTitle();
            ShowCommands();
            ui.BindRaidAlert(OpenRaidAlert);
            ui.Refresh(state);
            // v1126e CL2: a second entry (load, or a capture rebuilding the yard) clears the old courtyard first, so its
            // people do not stay behind on top of the new ones.
            if (world != null && world.Alive) world.Destroy();
            courtyardReady = BootStep("courtyard", BuildCourtyard);
            if (!courtyardReady)
            {
                ui.Message("庭院載入失敗，請查看遊戲記錄檔。");
                return;
            }
            if (controls != null)
                controls.enabled = true;
            AudioManager.Music("courtyard");
            ui.ShowMapButtons(ToggleWorldMap, () => ToggleWorldMap(true), ShowCharacterDirectory, OpenSystemMenu, ShowSectRoster, () => ShowSectInventory());
            ui.OnStrongholdSwitchClicked = OpenStrongholdsAndResources;
            if (startTutorial)
                BootStep("tutorial", () => tutorial = new TutorialGuide(ui, state, resumeTutorial));
            // v1126 #8: the 任務 panel (short-term goal on top, the four routes pinned underneath).
            ui.TutorialQuest = () => tutorial?.Current;
            ui.AdvisorTodos = CollectTurnTodos;
            ui.ShowQuestPanel(state);
        }

        private static bool BootStep(string name, Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception error)
            {
                Debug.LogError($"[Boot] {name} failed: {error}");
                return false;
            }
        }

        private void BuildCourtyard()
        {
            world = new Courtyard(transform, ui, state.CourtyardCells(),
                state.Data.Start.slots.Where(slot => slot.scale <= state.SectScale).ToArray(), state.SectScale);
            PlaceFoundedHalls();
            ApplyCourtyardSeason();
            controls?.SetCourtyardScale(state.SectScale);
            for (int index = 0; index < state.Buildings.Length; index++)
            {
                if (state.PlotUnlocked(index) && state.Buildings[index] != null)
                {
                    bool under = state.IsUnderConstruction(index);
                    world.PlaceBuilding(index, state.Buildings[index], state.FootprintCells(index, state.Buildings[index]),
                        under, BuildingWorldLabel(index, state.Buildings[index]));
                }
            }
            var hero = state.Protagonist;
            world.SpawnDisciple(ProtagonistFigure(), CharacterFactory.HeroOriginStandee(hero.gender,
                hero.lookId ?? hero.portrait, hero.backgroundId, hero.title));
            foreach (var disciple in state.Disciples)
                world.SpawnDisciple(disciple);
        }

        private const string ProtagonistFigureId = "hero";

        /// <summary>A courtyard stand-in for the protagonist, wearing the look chosen at creation.</summary>
        private DiscipleData ProtagonistFigure()
        {
            var hero = state.Protagonist;
            var look = hero.look != null && (hero.look.model?.HasOverrides == true || !string.IsNullOrEmpty(hero.look.hairStyle)) ? hero.look :
                M2Data.Load<CharacterCatalog>("characters").protagonistLooks?.FirstOrDefault(entry => entry.id == hero.lookId);
            look ??= CharacterFactory.ForRecruit(hero.gender, hero.title);
            look.role = hero.title;
            return new DiscipleData
            {
                id = ProtagonistFigureId, name = hero.name, gender = hero.gender, title = hero.title,
                portrait = PortraitService.IdOrDefault(hero.portrait, hero.lookId), look = look, age = hero.age
            };
        }

        private void ConfigureScene()
        {
            view = Camera.main;
            if (view == null)
                view = UnityEngine.Object.FindAnyObjectByType<Camera>();
            if (view == null)
            {
                var cameraObject = new GameObject("Main Camera");
                cameraObject.tag = "MainCamera";
                view = cameraObject.AddComponent<Camera>();
                cameraObject.AddComponent<AudioListener>().enabled = !RuntimeEntry.MuteAudio;
            }

            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(.66f, .73f, .77f);
            var skyShader = Resources.Load<Shader>("MountainSky");
            if (skyShader != null)
            {
                mountainSky = new Material(skyShader);
                RenderSettings.skybox = mountainSky;
                view.clearFlags = CameraClearFlags.Skybox;
            }
            view.orthographic = false;
            view.fieldOfView = 54f;
            view.allowHDR = true;
            controls = view.GetComponent<CameraController>();
            if (controls == null)
                controls = view.gameObject.AddComponent<CameraController>();
            ui?.BindCameraControls(
                () => controls?.RotateStep(-45f),
                () => controls?.RotateStep(45f),
                () => controls?.ResetView(),
                () => controls?.ToggleOverview());
            var cameraData = view.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.55f, .60f, .67f);
            RenderSettings.ambientEquatorColor = new Color(.45f, .50f, .57f);
            RenderSettings.ambientGroundColor = new Color(.31f, .32f, .34f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 55;
            RenderSettings.fogEndDistance = 190;
            RenderSettings.fogColor = view.backgroundColor;
            var volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Resources.Load<VolumeProfile>("CourtyardVolume");

            if (UnityEngine.Object.FindAnyObjectByType<Light>() == null)
            {
                var sunObject = new GameObject("Courtyard Sun");
                sunObject.transform.SetParent(transform, false);
                var sun = sunObject.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.color = new Color(1f, 0.94f, 0.81f);
                sun.intensity = 1.35f;
                RenderSettings.sun = sun;
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = .78f;
                sun.shadowBias = .025f;
                sun.shadowNormalBias = .22f;
                sun.transform.rotation = Quaternion.Euler(47f, -37f, 0f);
            }

            var events = UnityEngine.Object.FindAnyObjectByType<EventSystem>();
            if (events == null)
            {
                var eventObject = new GameObject("EventSystem");
                eventObject.transform.SetParent(transform, false);
                events = eventObject.AddComponent<EventSystem>();
            }
            if (events.GetComponent<StandaloneInputModule>() == null)
                events.gameObject.AddComponent<StandaloneInputModule>();
        }

        private void OpenSystemMenu()
        {
            if (choosingBuilding) CancelBuild();
            ui.CloseDialogue();
            ui.CloseBuilding();
            ui.ShowSystemMenu();
        }

        private void ReturnToTitle()
        {
            ResetSeasonPresentation(null);
            if (choosingBuilding) CancelBuild();
            state = null;
            newGame = null;
            courtyardReady = false;
            openBuilding = null;
            selectedCourtyardPerson = null;
            campaignOpen = false;
            candidates = null;
            expeditionParty = null;
            tutorial = null;
            if (map != null && map.IsOpen)
                map.Close();
            if (controls != null)
                controls.enabled = false;
            if (world != null && world.Alive)
                world.Destroy();
            world = null;
            ui.CreationCancel = null;
            ui.TutorialQuest = null;
            ui.CloseStoryBeat();
            ui.CloseDialogue();
            ui.CloseBuilding();
            ui.CloseTalk(false);
            ui.CloseQuestBook();
            ui.HideQuestPanel();
            ui.HideObjective();
            ui.CloseModal(force: true);
            AudioManager.Music("title");
            ShowTitle();
        }

        private void LateUpdate()
        {
            if (!courtyardReady && ui != null)
            {
                ui.UpdateStoryBeat();
                ui.UpdateAppearance();
                if (!ui.StoryOpen && UiBack.BackPressed && !UiBack.TryBack())
                    ui.ModalBack(); // v1125 #16
                return;
            }
            if (ui == null || view == null || !courtyardReady)
                return;
            if (ui.StoryOpen)
            {
                ui.UpdateStoryBeat();
                return;
            }
            if (ui.SceneOpen)
            {
                if (UiBack.BackPressed) UiBack.TryBack(); // v1125 #16: scenes may register a back step
                return; // v1124 C15–C18: scene pages own the input
            }
            if (envoyCurtain != null || DiplomacyAudience.FinishedFrame == Time.frameCount) return;
            if (HandleWorldMapInput()) return; // M2-B map input
            if (!capturing && !ui.ModalOpen && !ui.DialogueOpen && !ui.TalkOpen && !choosingBuilding)
            {
                if (Input.GetKeyDown(KeyCode.C))
                {
                    ShowCharacterDirectory();
                    return;
                }
                if (Input.GetKeyDown(KeyCode.J)) // v1126c PC3 #10: the full 任務 board
                {
                    ui.ToggleQuestBook();
                    return;
                }
                if (Input.GetKeyDown(KeyCode.B))
                {
                    ShowSectRoster();
                    return;
                }
                state.EvaluateQuestlines();
                var quest = state.PendingQuest();
                if (quest.beat != null)
                {
                    PlayQuest(quest.line, quest.beat);
                    return;
                }
            }
            Transform hovered = null;
            if (!capturing && !ui.ModalOpen && !choosingBuilding &&
                (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject()))
            {
                Physics.SyncTransforms();
                if (Physics.Raycast(view.ScreenPointToRay(Input.mousePosition), out var hoverHit) &&
                    world.TryGetDisciple(hoverHit.collider, out _))
                    hovered = hoverHit.collider.transform.parent;
            }
            if (choosingBuilding && !capturing && !ui.ModalOpen) PreviewCourtyardCells();
            ui.PositionLabels(view, hovered, selectedCourtyardPerson);
            tutorial?.Tick(); // v1126c PC3 #15: live numbers on the step card
            ui.PositionHighlight(tutorial?.Highlight, view, world);
            if (HandleBack()) // v1125 #16: right-click / Esc = back one page
                return;

            if (ui.ModalOpen)
                return;
            if (!Input.GetMouseButtonDown(0))
                return;

            Vector3 mouse = Input.mousePosition;
            if (ui.DialogueOpen && !ui.IsInDialogue(mouse))
                ui.CloseDialogue();
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;

            Physics.SyncTransforms();
            selectedCourtyardPerson = null;
            if (Physics.Raycast(view.ScreenPointToRay(mouse), out var hit))
            {
                if (buildChoice == null && world.TryGetHall(hit.collider, out string hallId))
                {
                    OpenHallScene(hallId);
                    return;
                }
                if (world.TryGetSlot(hit.collider, out int index))
                {
                    if (buildChoice != null)
                        PlaceBuilding(index);
                    else if (state.Buildings[index] != null)
                    {
                        ShowBuilding(state.Buildings[index], index);
                        tutorial?.Record("click_building", state.Buildings[index].id);
                    }
                    else
                        ui.CloseBuilding();
                    return;
                }
                if (!choosingBuilding && world.TryGetDisciple(hit.collider, out var disciple))
                {
                    selectedCourtyardPerson = hit.collider.transform.parent;
                    if (disciple.id == ProtagonistFigureId)
                        ShowProtagonist();
                    else
                        Speak(disciple);
                    return;
                }
            }

            ui.CloseBuilding();
        }

        private Transform selectedCourtyardPerson;
        private Material mountainSky;

        private void OnDestroy()
        {
            GameState.ShareUiLive = false;
            ui?.Destroy();
            world?.Destroy();
            Destroy(mountainSky);
        }

        private void ShowCommands()
        {
            bool maySpar = state.ActionPoints >= state.SparApCost && state.Food >= state.SparFoodCost;
            int halls = HallCatalog.Data.halls.Count(hall => state.HallLevel(hall.id) > 0);
            int ready = HallCatalog.Data.halls.Count(hall => state.HallLevel(hall.id) == 0 && state.HallUnlocked(hall));
            bool expansionReady = state.ExpansionBlock() == null;
            int promotableCount = state.Disciples.Count(d => AssignmentSystem.CanPromote(state, d.id))
                + (AssignmentSystem.ElevationCapacityBlock(state) == null ? AssignmentSystem.ElevationCandidates(state).Length : 0);
            var categories = new (string name, string detail, (string label, string detail, System.Action run, bool selected)[] entries)[]
            {
                ("建造", "興建宗門設施", Matching(action => action.type == "build")
                    .Append(("擴建山門 ›", expansionReady ? "條件已達標！可立即擴建山門" : "查看規模與擴建條件", (System.Action)ShowSectExpansion, expansionReady))
                    .Append(("山門堂口　›", $"已建 {halls}／{HallCatalog.Data.halls.Length}，{ready} 處可興建", (System.Action)OpenHalls, ready > 0))
                    .ToArray()),
                ("人事", "招募弟子、查閱門派與主角資料", Matching(action => action.type == "recruit").Concat(new[]
                {
                    (state.AutoDelegateEnabled ? "委任內政：已開啟 ›" : "委任內政：已關閉 ›",
                        $"{(state.AutoDelegateEnabled ? "【開啟】旬末自動代辦｜" : "【關閉】")}方針：{AutoDelegatePolicyName(state.AutoDelegatePolicy)}",
                        (System.Action)(() => OpenAutoDelegateModal(false)), false),
                    ("門派專職總覽 ›", state.UnassignedSpecialistCount() > 0
                        ? $"尚有 {state.UnassignedSpecialistCount()} 項常駐職缺未派人（統一指派每旬自動執行）"
                        : "六大職能皆已派駐專責熟手，每旬自動執行", (System.Action)ShowSpecialistOverview, state.UnassignedSpecialistCount() > 0),
                    ("門派政務　›", $"收支、弟子與建築，可直接派人辦事　{HousingInfo()}", (System.Action)ShowSect, false),
                    ("外派名單・飛鴿傳書 ›", "查閱外派進度，或緊急召回隊伍", (System.Action)ShowFieldDispatches, state.Story.fieldDispatches.Length > 0),
                    ("山門俘虜 ›", "查閱山門戰後押候發落的人", (System.Action)ShowGatePrisoners,
                        state.GatePrisoners.Any(p => p.Available)),
                    ("門中位階 ›", promotableCount > 0 ? $"有 {promotableCount} 名弟子可升階／拔擢！" : "查閱貢獻並升階",
                        (System.Action)(() => ui.ShowRankLadder(state, null)), promotableCount > 0),
                    ("更改門號 ›", $"現用門號：{state.SectName}（可自由輸入或隨機取名）", (System.Action)OpenRenameSectModal, false),
                    ("主角　›", $"{state.Protagonist.name}：換裝備、調主修、修練、用秘笈", (System.Action)ShowProtagonist, false)
                }).ToArray()),
                ("探險", "走訪山道，探尋秘境", Matching(action => action.id is "explore" or "secret_realm")),
                (state.PendingDiploEvent != null ? "外交・急報！" : "外交",
                    state.PendingDiploEvent != null ? $"【待決急報】{state.PendingDiploEvent.title}（{state.PendingDiploTarget?.Label}）" : "拜會各方勢力",
                    new[]
                {
                    (state.PendingDiploEvent != null ? "【外交急報】處理急報　›" : "開啟江湖外交　›",
                        state.PendingDiploEvent != null
                            ? $"{state.PendingDiploEvent.title}（{state.PendingDiploTarget?.Label}）— 點擊立即處理"
                            : "查看勢力關係，派使後依所選交涉扣除行動力",
                        state.PendingDiploEvent != null
                            ? (System.Action)OpenPendingDiploEvent
                            : (System.Action)(() => { ToggleWorldMap(); if (map != null && map.IsOpen) map.OpenDiplomacy(null); }),
                        state.PendingDiploEvent != null)
                }),
                ("征伐", "前往江湖地圖派人出征", new[]
                {
                    ("開啟江湖地圖　›", "點選據點查看路線與出兵條件", (System.Action)ToggleWorldMap, false),
                    ("據點分舵與資源點 ›", "檢視轄下據點、調動門人，或奇襲削弱敵派資源點", (System.Action)OpenStrongholdsAndResources, false)
                }),
                ("修練", "研習藏經閣功法，或在山門切磋", new[]
                {
                    ("藏經閣・傳承脈絡　›", state.BuildingLevel("library") > 0
                        ? $"已研習 {state.TechCount}／{GameState.TechTree.Length}，研習資費標於各節點" : "須先興建藏經閣",
                        state.BuildingLevel("library") > 0 ? (System.Action)ShowTechTree : null, false),
                    (state.SparApCost > 0 ? $"山門演武　行動力 {state.SparApCost}" : "山門演武　›", "選派同門對練，提升武學與好感", maySpar ? (System.Action)StartSparring : null, false)
                })
            };
            ui.ShowCommandCategories(categories);

            (string label, string detail, System.Action run, bool selected)[] Matching(System.Func<ActionData, bool> filter) =>
                state.Data.Actions.Where(filter).Select(action =>
                    (ActionLabel(action), ActionPreview(action), CanUseAp(action) ? (System.Action)(() => RunAction(action)) : null, false)).ToArray();
        }

        private void OpenPendingDiploEvent()
        {
            if (state?.PendingDiploEvent == null) return;
            if (map == null || !map.IsOpen) ToggleWorldMap();
            if (map != null && map.IsOpen) map.OpenDiplomacy(state.PendingDiploTarget, openEvent: true);
        }

        private void ShowBuilding(BuildingData building, int slot = -1)
        {
            openBuilding = building;
            if (slot < 0) slot = Array.IndexOf(state.Buildings, building);
            var actions = new List<(string, string, System.Action)>();
            bool buildingNow = state.IsUnderConstruction(slot);
            int capturedSlotForDemolish = slot;
            void AddDemolishOption()
            {
                if (building == null || building.id == "council" || capturedSlotForDemolish < 0) return;
                actions.Add(("拆除建築（返還 50% 銀與建材）", "拆除此建築並清空地格，返還一半銀兩與建材", () =>
                {
                    int[] cells = state.FootprintCells(capturedSlotForDemolish, building);
                    var res = state.DemolishBuilding(capturedSlotForDemolish);
                    if (res.ok)
                    {
                        world?.RemoveBuilding(capturedSlotForDemolish, cells);
                        ui.CloseBuilding();
                        ui.Refresh(state);
                        ShowCommands();
                    }
                    ui.Message(res.msg);
                }));
            }

            if (buildingNow)
            {
                var rec = state.ConstructionRecord(slot, building);
                actions.Add(($"【施工中】尚餘 {GameState.FormatDuration(rec?.monthsLeft ?? 1)}", "完工後即可啟用此建築之事務與常駐專職。", null));
                AddDemolishOption();
                ui.ShowBuilding(building, actions, state.BuildingLevel(building.id), state.BuildingQualityTooltip(building, slot));
                return;
            }
            string skillId = GameState.BuildingSkillId(building);
            if (!string.IsNullOrEmpty(skillId))
            {
                string currentSpec = state.SpecialistForSkill(skillId);
                string role = GameState.SpecialistRoleName(skillId);
                string specLabel = string.IsNullOrEmpty(currentSpec)
                    ? $"【常駐專職・免行動力】指派{role} ›"
                    : $"【常駐專職】{role}：{state.SparName(currentSpec)}（更換）";
                string specDesc = string.IsNullOrEmpty(currentSpec)
                    ? $"統一統籌全門所有同類建築，每旬自動執行並依「{EffectText.LineName(skillId)}」提升產出（免耗行動力）"
                    : $"每旬自動執行全門同類建築事務並累積「{EffectText.LineName(skillId)}」經驗；點擊可更換或前往總覽";
                int capturedSlot = slot;
                actions.Add((specLabel, specDesc, () => ChooseSpecialistForSkill(skillId, () => { ui.CloseModal(force: true); ShowBuilding(building, capturedSlot); })));
            }
            foreach (string id in building.actions)
            {
                var action = state.Data.Actions.FirstOrDefault(entry => entry.id == id);
                if (action != null)
                {
                    var terms = state.WithCouncilCost(action);
                    bool runnable = CanUseAp(terms) && state.CanPay(terms.cost);
                    actions.Add(($"【臨時加派】{ActionLabel(terms)}", ActionPreview(terms), runnable ? () => RunAction(action) : null));
                }
            }
            if (building.id == "library")
                actions.Add(("開啟門派傳承", $"已研習 {state.TechCount}／{GameState.TechTree.Length}：劍宗・外功・內功輕功與音律・百工", ShowTechTree));
            int level = state.BuildingLevel(building.id);
            if (GameState.IsUpgradeableBuilding(building.id) && level > 0 && level < 3)
            {
                var (ap, silver, materials) = state.BuildingUpgradePrice(building.id);
                Cost CostFor(string id) =>
                    state.BuildingUpgradeCost(building.id, AssignmentSystem.Predict(state, "build", id).Quality, id).Resources;
                bool mayUpgrade = state.ActionPoints >= ap && state.Materials >= materials &&
                    SectUI.AssignmentMembers(state, false).Any(id => AssignmentSystem.Block(state, id, "build", ap) == null &&
                        state.CanPay(CostFor(id)));
                string lack = state.ActionPoints < ap ? "（行動力不足）"
                    : state.Materials < materials ? "（材料不足）"
                    : !mayUpgrade ? "（無可負擔費用的可用人手）" : "";
                actions.Add(($"升級至 {level + 1} 級　標價 行動力 {ap}／銀 {silver}／材 {materials}{lack}",
                    GameState.BuildingUpgradeSummary(building.id, level + 1), mayUpgrade ? () =>
                {
                    ui.ChooseAssignment(state, $"升級{building.name}", "build", 1, party =>
                    {
                        if (state.UpgradeBuilding(building.id, party[0]))
                            ui.Message($"【{building.name}】已升至 {state.BuildingLevel(building.id)} 級！");
                        ui.Refresh(state);
                        ShowCommands();
                        ShowBuilding(building, capturedSlotForDemolish);
                    }, preview: id =>
                    {
                        var cost = CostFor(id);
                        return $"行動力 {ap}／銀 {cost.silver}／材 {cost.materials}";
                    }, apCost: ap, extraBlock: id => state.CanPay(CostFor(id)) ? null : "銀兩或材料不足");
                } : null));
            }
            AddDemolishOption();
            ui.ShowBuilding(building, actions, level, state.BuildingQualityTooltip(building, slot));
        }

        private void RunAction(ActionData action)
        {
            var terms = state.WithCouncilCost(action);
            if (!CanUseAp(terms))
                return;
            if (action.type == "build")
            {
                if (courtyardReady)
                    BeginBuild(action);
                return;
            }

            if (action.type == "recruit")
            {
                OpenRecruitment(action);
                return;
            }

            if (!state.CanPay(terms.cost))
            {
                ui.Message(action.id == "council" ? "議事所需資源不足。" : "銀兩或糧食不足。");
                return;
            }

            if (action.id == "lodge" && state.Story.lodgeMonth == state.Year * 12 + state.Month)
            {
                ui.Message($"本月已安頓過弟子。{HousingInfo()}");
                return;
            }
            bool expedition = action.id is "explore" or "secret_realm";
            ui.ChooseAssignment(state, action.name, action.id, expedition ? 3 : 1,
                party =>
                {
                    if (action.id == "forge_gear") { ChooseForgeTarget(action, party); return; }
                    ExecuteAssignedAction(action, party);
                }, preview: id => AssignedPreview(terms, id), apCost: terms.apCost);
        }

        private void ChooseForgeTarget(ActionData action, string[] party)
        {
            ui.ShowCreation("兵器坊・選擇鍛造裝備",
                new[] { "請選擇本次要鍛造的裝備部位（打造完成後先收入庫房，可再自由分配給門人）：" },
                new (string, Action)[] { ("返回", () => RunAction(action)) }, null);
            ui.CreationChoice("隨機部位", "不指定部位，依匠師手感隨機鍛造一件裝備", null,
                () => ExecuteAssignedAction(action, party, forgeSlot: null), icon: "act_forge");
            foreach (string slot in GameState.GearSlots)
            {
                string capturedSlot = slot;
                string sub = capturedSlot == "武器" ? "點選後可再指定劍／刀／槍棍／拳套／暗器／樂器" : $"指定鍛造一件「{capturedSlot}」";
                ui.CreationChoice(capturedSlot, sub, null, () =>
                {
                    if (capturedSlot == "武器") ChooseForgeWeaponKind(action, party);
                    else ExecuteAssignedAction(action, party, forgeSlot: capturedSlot);
                }, icon: UiKit.SlotIcon(capturedSlot));
            }
            ui.SizeModal(1220, 680);
            ui.FitModalButtons(1220);
        }

        private void ChooseForgeWeaponKind(ActionData action, string[] party)
        {
            ui.ShowCreation("兵器坊・選擇兵器種類",
                new[] { "基礎屬性全門通用；若由對應武學門人佩帶，該系招式額外 +15% 威力、+5% 命中：" },
                new (string, Action)[] { ("返回部位選擇", () => ChooseForgeTarget(action, party)) }, null);
            ui.CreationChoice("隨機兵器", "隨機鍛造任一門類兵器", null,
                () => ExecuteAssignedAction(action, party, forgeSlot: "武器", forgeWeaponKind: "random"), icon: "item_sword");
            foreach (string wk in GameState.WeaponKinds)
            {
                string captured = wk;
                string lbl = GearItem.WeaponKindLabel(captured);
                string icon = captured == "music" ? "item_guqin" : captured == "blade" ? "item_blade"
                    : captured == "sword" ? "item_sword" : "skill_" + captured;
                ui.CreationChoice($"{lbl}專用兵器", $"稱手契合：{lbl}（亦可供輕功／內功百搭觸發 +8% 威力）", null,
                    () => ExecuteAssignedAction(action, party, forgeSlot: "武器", forgeWeaponKind: captured), icon: icon);
            }
            ui.SizeModal(1220, 700);
            ui.FitModalButtons(1220);
        }

        private void ExecuteAssignedAction(ActionData action, string[] party, string manual = null, bool personalPractice = false,
            string forgeSlot = null, string forgeWeaponKind = null)
        {
            var before = ActionSnapshot();
            action = state.WithCouncilCost(action);
            if (!CanUseAp(action) || !state.CanPay(action.cost) || party.Any(id => AssignmentSystem.Block(state, id, action.id, action.apCost) != null) ||
                !SpendActionAp(action)) return;
            string worker = party[0];
            var prediction = AssignmentSystem.Predict(state, action.id, worker);
            var output = AssignedYield(action, prediction.Quality, commit: true);
            AssignmentSystem.Commit(state, party, action.id, action.apCost, recordWork: false);
            state.RecordTalentActivity(party, action.id); // v1129 T: 經商、耕作、修習、施藥… count as 歷練 for talent growth
            state.Pay(action.cost);
            foreach (string id in party) AssignmentSystem.Credit(state, id, 1);
            if (action.id is "explore" or "secret_realm") expeditionParty = party;
            if (action.id == "secret_realm")
            {
                state.Apply(action.effect);
                ui.Refresh(state);
                ShowCommands();
                EnterSecretRealm("循著江湖傳聞");
                return;
            }
            if (action.id == "explore")
            {
                // v1124 C15: 山道巡訪 plays as a scene (encounter, optional battle, rewards).
                ui.Refresh(state);
                ExploreRoad(action, before);
                return;
            }
            string breakthrough = action.id switch
            {
                "train" when personalPractice => state.TrainMartial(worker, manual),
                "train" => string.Join("\n", DrillSect(worker)),
                "study" => state.TrainMartial(worker),
                "feast" => state.Feast(),
                "forge_gear" => state.ForgeGear(worker, forgeSlot, forgeWeaponKind),
                "decree" => state.Decree(),
                "lodge" => state.Lodge(),
                _ => ""
            };
            bool realm = action.id == "gather_rumors" && state.GatherRumors(worker);
            state.Apply(output, action.id == "medicine" ? ReputationKind.Good : ReputationKind.Neutral);
            if (output.silver > 0)
                AudioManager.Play("coin");
            if (action.id == "medicine")
            {
                state.RecoverInjuries(worker);
                if (state.HasTech("craft1"))
                {
                    state.RecoverInjuries(worker);
                    state.GainReputation(Mathf.RoundToInt(GameState.Tech("craft1")?.value2 ?? 1), ReputationKind.Good);
                }
            }
            if (action.id == "forge_gear")
                AudioManager.Play("complete");
            if (action.id == "council" && !state.SectRecordsOrganized)
                state.ApplyEffects(new[] { new GameEffect { key = "flag", @ref = "sect_records", value = 1 } });
            state.PracticeWork(worker, AssignmentSystem.Relevance(action.id).Skill);
            ui.Refresh(state);
            ShowCommands();
            if (openBuilding != null && ui.BuildingOpen)
                ShowBuilding(openBuilding);
            string note = action.id == "lodge" ? HousingInfo() : breakthrough;
            ShowActionResult(personalPractice ? "修習武學" : action.name, before, note, speakerId: worker);
            if (realm)
                ui.AddModalAction("前往秘境", () => OfferSecretRealm("茶客壓低聲音說起一處無人敢去的秘境，連路徑都畫給了他。"), first: true);
        }

        private void BeginBuild(ActionData action)
        {
            if (state.LandUsed >= state.LandCapacity) // v1129 L: covered cells count as used, not only anchors
            {
                ui.Message("院中已無空地。");
                return;
            }

            choosingBuilding = true;
            controls?.SetBuildOverview(true);
            buildAction = action;
            bool CanPickNow(BuildingData b) => state.IsAvailable(b) && state.CanPay(AvailableBuildQuote(b));
            // M6 / v1129: pre-select only a building that is both available AND currently affordable.
            buildChoice = state.Data.Buildings.FirstOrDefault(building => building.name == tutorial?.RecommendedBuilding && CanPickNow(building))
                ?? state.Data.Buildings.FirstOrDefault(CanPickNow);
            ui.CloseBuilding();
            ui.CloseDialogue();
            world.HighlightPlots(buildChoice != null);
            ShowBuildMenu();
            ui.Message(buildChoice == null ? "目前銀兩或材料不足，尚無可直接興建的屋舍。" : $"已選【{buildChoice.name}】，點擊金框空地動工");
        }

        private Cost BuildTotal(BuildingData building, string worker = null) => new Cost
        {
            silver = state.BuildSilver(building.cost.silver + buildAction.cost.silver, worker),
            food = building.cost.food + buildAction.cost.food,
            materials = building.cost.materials + buildAction.cost.materials
        };

        private Cost AvailableBuildQuote(BuildingData building)
        {
            var quote = BuildTotal(building);
            foreach (string worker in SectUI.AssignmentMembers(state, false))
            {
                if (AssignmentSystem.Block(state, worker, "build_plot", buildAction.apCost) != null) continue;
                quote.silver = Mathf.Min(quote.silver, BuildTotal(building, worker).silver);
            }
            return quote;
        }

        /// <summary>Build menu: every available &amp; affordable building as a card; unaffordable buildings are locked upfront.</summary>
        private void ShowBuildMenu()
        {
            var options = new List<(string, string, System.Action, bool)>
            {
                ("‹ 返回指令", "取消建造，回到門派事務（右鍵亦可）", CancelBuild, false)
            };
            options.Add(("擴建山門 ›", $"{GameState.Scales[state.SectScale].name}　議事堂 {state.BuildingLevel("council")} 級\n用地 {state.LandUsed}／{state.LandCapacity}　材料 {state.Materials}",
                ShowSectExpansion, false));
            foreach (var building in state.Data.Buildings.OrderByDescending(building => building.resource))
            {
                var total = AvailableBuildQuote(building);
                string cost = $"銀 {total.silver}" +
                    (total.materials > 0 ? $"・材 {total.materials}" : "") +
                    (total.food > 0 ? $"・糧 {total.food}" : "") +
                    (buildAction.apCost > 0 ? $"・行動力 {buildAction.apCost}" : "");
                bool picked = building == buildChoice;
                string kind = building.resource ? "資源" : "特殊";
                string plot = $"{kind}・占地 {GameState.Footprint(building)}・{building.size[0]:0.#} × {building.size[2]:0.#} 丈";
                bool available = state.IsAvailable(building);
                bool canAfford = state.CanPay(total);
                bool selectable = available && canAfford;
                string reason = !available
                    ? (state.BuildBlockReason(building) ?? "　【目前無法興建】") // v1129 L: says what fits / how expansion adds land
                    : !canAfford
                        ? (state.Silver < total.silver ? $"　【銀不足（缺 {total.silver - state.Silver}）】"
                            : state.Materials < total.materials ? $"　【材不足（缺 {total.materials - state.Materials}）】"
                            : "　【糧不足】")
                        : "";
                options.Add(($"{(picked && selectable ? "【已選】" : "")}{building.name}\n{cost}", $"{plot}{reason}\n{building.summary ?? building.description}", selectable ? (System.Action)(() =>
                {
                    buildChoice = building;
                    world.HighlightPlots(true);
                    ShowBuildMenu();
                    ui.Message($"已選【{building.name}】，點擊金框空地動工");
                }) : null, picked && selectable));
            }
            ui.ShowCommands("建造", options);
            ui.MarkBlueprint(tutorial?.RecommendedBuilding); // v1126c PC3 #11
        }

        private string TutorialBuildAid() => "";

        private void PlaceBuilding(int index)
        {
            if (!state.CanPlaceInCells(index, buildChoice))
            {
                ui.Message("此處空地不足。請選擇能容下整座建築的地格。");
                return;
            }
            if (!state.IsAvailable(buildChoice))
            {
                ui.Message("目前無法興建。請檢查占地、規模或棟數上限。");
                return;
            }

            if (capturing) { CompleteConstruction(index, GameState.HeroId); return; }
            SectUI.ActiveBuildChoice = buildChoice;
            ui.ChooseAssignment(state, $"興建{buildChoice.name}", "build_plot", 1, party => CompleteConstruction(index, party[0]),
                preview: id => $"銀 {BuildTotal(buildChoice, id).silver}", apCost: buildAction.apCost,
                extraBlock: id =>
                {
                    var c = BuildTotal(buildChoice, id);
                    return state.CanPay(c) ? null : state.Silver < c.silver ? $"需銀 {c.silver}（現有 {state.Silver}）" : "材料或糧食不足";
                });
        }

        private void CompleteConstruction(int index, string worker)
        {
            if (buildChoice == null || !state.CanPlaceInCells(index, buildChoice) || !state.IsAvailable(buildChoice) ||
                AssignmentSystem.Block(state, worker, "build_plot", buildAction.apCost) != null) return;
            var before = ActionSnapshot();
            string grant = TutorialBuildAid();
            var total = BuildTotal(buildChoice, worker);
            int buildMonths = state.CalcBuildMonths(buildChoice, worker);
            if (!state.CanPay(total) || !SpendActionAp(buildAction)) return;
            state.Pay(total);
            AssignmentSystem.Commit(state, new[] { worker }, "build_plot", buildAction.apCost);
            AssignmentSystem.Credit(state, worker, 2);
            state.Apply(buildAction.effect);
            state.Buildings[index] = buildChoice;
            state.RecordConstruction(index, buildChoice, buildMonths, worker);
            world.PlaceBuilding(index, buildChoice, state.FootprintCells(index, buildChoice),
                state.IsUnderConstruction(index), BuildingWorldLabel(index, buildChoice));
            PlayBuildAudio();
            string bName = buildChoice.name;
            string durText = GameState.FormatDuration(buildMonths);
            bool self = worker == GameState.HeroId;
            string spoken = self
                ? $"{bName}已破土動工，照眼下營造進度，預計 {durText} 後即可落成。"
                : $"回稟掌門，{bName}已破土動工！依我眼下營造手藝，預計 {durText} 後完工啟用。";
            string result = $"{bName}施工中（預計 {durText} 完工；督造：{state.SparName(worker)}）。";
            CancelBuild();
            ui.Refresh(state);
            if (capturing) ui.Message(grant + result);
            else ShowActionResult("興建屋舍", before, grant + result, speakerId: worker, spokenLine: spoken);
            tutorial?.Record("build_any");
        }

        private void ShowSpecialistOverview()
        {
            ui.CloseBuilding();
            ui.ShowCreation("門派專職總覽",
                new[] { "六大職能各派 1 名專責總管即可統籌全門同類建築，每旬自動執行並累積對應技藝經驗（不耗行動力）。" },
                new (string, Action)[] { ("關閉", () => ui.CloseModal(force: true)) }, null);

            foreach (var post in GameState.SpecialistCatalog)
            {
                var def = post;
                string assigned = state.SpecialistForSkill(def.skillId);
                int bCount = state.Buildings.Count(b => b != null && GameState.BuildingSkillId(b) == def.skillId);
                string status;
                string tags;
                if (string.IsNullOrEmpty(assigned))
                {
                    status = bCount > 0 ? $"【尚缺人手】目前有 {bCount} 處建築待專責統籌 — {def.scopeDesc}" : $"目前尚無對應建築 — {def.scopeDesc}";
                    tags = $"尚未指派・點此選擇熟習「{EffectText.LineName(def.skillId)}」的門人";
                }
                else
                {
                    var line = Array.Find(state.MemberLines(assigned) ?? Array.Empty<SkillLine>(), l => l?.id == def.skillId);
                    var pred = AssignmentSystem.Predict(state, def.skillId, assigned);
                    int pct = Mathf.RoundToInt(Mathf.Clamp(pred.Quality * 1.15f, 0.9f, 1.85f) * 100f);
                    status = $"現任：{state.SparName(assigned)}（統籌 {bCount} 處建築） — {def.scopeDesc}";
                    tags = $"{EffectText.LineName(def.skillId)} {line?.rank ?? "D"}／{line?.cap ?? "C"}・每旬自動產出效率 {pct}%";
                }
                ui.CreationChoice($"{def.roleName}（{EffectText.LineName(def.skillId)}）", status, null,
                    () => ChooseSpecialistForSkill(def.skillId, ShowSpecialistOverview),
                    picked: !string.IsNullOrEmpty(assigned), tags: tags, icon: def.icon);
            }
        }

        private int specialistSortMode; // 0 = 效率高→低, 1 = 技能階位, 2 = 對應屬性

        private void ChooseSpecialistForSkill(string skillId, Action back)
        {
            string role = GameState.SpecialistRoleName(skillId);
            string current = state.SpecialistForSkill(skillId);
            var buttons = new List<(string, Action)>
            {
                ("返回", back),
                ("專職總覽", ShowSpecialistOverview)
            };
            if (!string.IsNullOrEmpty(current))
                buttons.Insert(0, ("卸任專職", () =>
                {
                    state.AssignSpecialistForSkill(skillId, null);
                    if (!capturing) state.Save();
                    ui.Refresh(state);
                    ShowCommands();
                    back?.Invoke();
                }));

            ui.ShowCreation($"{role}・選派專責人",
                new[] { $"此職位統一統籌全門所有「{EffectText.LineName(skillId)}」類建築，每旬自動執行並依技能與屬性決定產出。" },
                buttons, null);

            ui.CreationTabs(new[]
            {
                ("依產出效率排序", specialistSortMode == 0, (Action)(() => { specialistSortMode = 0; ChooseSpecialistForSkill(skillId, back); })),
                ("依技能階位排序", specialistSortMode == 1, (Action)(() => { specialistSortMode = 1; ChooseSpecialistForSkill(skillId, back); })),
                ("依對應屬性排序", specialistSortMode == 2, (Action)(() => { specialistSortMode = 2; ChooseSpecialistForSkill(skillId, back); }))
            });

            var (_, attrKey) = AssignmentSystem.Relevance(skillId);
            var candidatesList = new List<(string id, string name, string title, string portrait, string gender, int rankIdx, string rankStr, int attrVal, int pct, string curRole)>();
            void Collect(string id, string name, string title, string portrait, string gender)
            {
                var line = Array.Find(state.MemberLines(id) ?? Array.Empty<SkillLine>(), l => l?.id == skillId);
                var pred = AssignmentSystem.Predict(state, skillId, id);
                int pct = Mathf.RoundToInt(Mathf.Clamp(pred.Quality * 1.15f, 0.9f, 1.85f) * 100f);
                int attrVal = AssignmentSystem.Attribute(state, id, attrKey);
                candidatesList.Add((id, name, title, portrait, gender, RankSystem.Index(line?.rank),
                    $"{line?.rank ?? "D"}／{line?.cap ?? "C"}", attrVal, pct, state.SpecialistRoleOfMember(id)));
            }
            Collect(GameState.HeroId, state.Protagonist.name, "代掌門",
                PortraitService.IdOrDefault(state.Protagonist.portrait, state.Protagonist.lookId), state.Protagonist.gender);
            foreach (var d in state.Disciples)
                Collect(d.id, d.name, d.title, PortraitService.IdOrDefault(d.portrait, d.id), d.gender);

            var sorted = specialistSortMode switch
            {
                1 => candidatesList.OrderByDescending(c => c.rankIdx).ThenByDescending(c => c.pct),
                2 => candidatesList.OrderByDescending(c => c.attrVal).ThenByDescending(c => c.pct),
                _ => candidatesList.OrderByDescending(c => c.pct).ThenByDescending(c => c.rankIdx)
            };

            string attrName = AttributeSystem.Names[Mathf.Max(0, AttributeSystem.Index(attrKey))];
            foreach (var c in sorted)
            {
                var pickedMember = c;
                bool picked = pickedMember.id == current;
                string otherRole = !string.IsNullOrEmpty(pickedMember.curRole) && !picked ? $"（現任：{pickedMember.curRole}，改派將自動調離）" : "";
                string tags = $"{EffectText.LineName(skillId)} {pickedMember.rankStr}・{attrName} {pickedMember.attrVal}・預計產出效率 {pickedMember.pct}%";
                ui.CreationChoice($"{pickedMember.name}　{pickedMember.title}",
                    picked ? $"【現任{role}】每旬自動統籌全門此類建築。" : $"點此委任為{role}。{otherRole}",
                    null, () =>
                    {
                        state.AssignSpecialistForSkill(skillId, pickedMember.id);
                        if (!capturing) state.Save();
                        ui.Refresh(state);
                        ShowCommands();
                        back?.Invoke();
                        ui.Message($"{pickedMember.name}已出任{role}，每旬自動執行全門同類事務。");
                    }, picked: picked, tags: tags, icon: UiKit.SkillIcon(skillId));
            }
        }

        private void CancelBuild()
        {
            choosingBuilding = false;
            controls?.SetBuildOverview(false);
            buildChoice = null;
            buildAction = null;
            world.HighlightPlots(false);
            ui.Message("");
            ShowCommands();
        }

        private void Speak(DiscipleData disciple)
        {
            ledgerOpen = false;
            var action = state.Data.Actions.FirstOrDefault(entry => entry.id == "talk");
            if (action != null && !state.TrySpendAp(action.apCost, action.id))
            {
                ui.Message("行動力不足。");
                return;
            }
            if (action?.apCost > 0)
            {
                ShowCommands();
                ui.Refresh(state);
            }
            ui.CloseBuilding();
            var lines = (disciple.dialogue ?? System.Array.Empty<string>())
                .Concat(state.Data.GeneralLines).Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
            string text = lines.Length == 0 ? "請吩咐。" :
                lines[UnityEngine.Random.Range(0, lines.Length)];
            var castLines = CastDialogue.Find(disciple.id)?.daily?.Get(CastDialogue.Tier(CastDialogue.Score(state, disciple)));
            text = CastDialogue.Format(state, CastDialogue.Pick(castLines) ?? text, disciple.id);
            if (state.Story.delegateId == disciple.id)
                text = CastDialogue.CharacterSpeech(state, disciple.id, "門務暫由我料理。");
            // v1125 #4: courtyard chat uses the large-portrait talk instead of the old small box.
            ui.ShowTalk(new PortraitLine(disciple.name, $"{DiscipleTitle(disciple)}／{disciple.trait}",
                    PortraitService.IdOrDefault(disciple.portrait, disciple.id), disciple.gender, text),
                new (string, System.Action)[] { ("人物詳情　›", () => ShowDisciple(disciple)) });
            if (capturing) ui.RevealTalkForCapture();
            tutorial?.Record("talk_disciple");
        }

        private ((string label, Action run)? prev, (string label, Action run)? next, string counter) CharacterNav(string currentId)
        {
            var ids = new List<string> { GameState.HeroId };
            ids.AddRange(state.Disciples.Where(d => d != null).Select(d => d.id));
            if (ids.Count <= 1) return (null, null, null);
            int cur = ids.IndexOf(currentId);
            if (cur < 0) return (null, null, null);
            int prevIdx = (cur - 1 + ids.Count) % ids.Count;
            int nextIdx = (cur + 1) % ids.Count;
            (string, Action) Entry(string id)
            {
                if (id == GameState.HeroId) return (state.Protagonist.name, ShowProtagonist);
                var d = state.Disciples.Find(x => x?.id == id);
                return (d?.name ?? id, () => ShowDisciple(d));
            }
            return (Entry(ids[prevIdx]), Entry(ids[nextIdx]), $"{cur + 1}／{ids.Count}");
        }

        private void ShowDisciple(DiscipleData disciple)
        {
            bool delegateRole = state.Story.delegateId == disciple.id;
            bool senior = disciple.age >= 20 && disciple.startInSect;
            // v1125 #5: 「委任總管」 (the hero already is 代掌門); the button spells out the trade-off.
            string title = DiscipleTitle(disciple);
            if (AssignmentSystem.Remaining(state, disciple.id) == 0) title += "・已行動";
            title += "・" + state.LocationStatus(disciple.id);
            var (prevChar, nextChar, counterText) = CharacterNav(disciple.id);
            ui.ShowCharacter(disciple.name, title, disciple.gender,
                PortraitService.IdOrDefault(disciple.portrait, disciple.id), disciple.attrs, disciple.lines,
                disciple.weapon, state.WeaponRankDelta(disciple.weapon),
                senior ? (delegateRole ? "解除總管\n行動力−1・恢復練武生產" : "委任總管\n行動力+1・不練武・不計生產", () =>
                {
                    state.ToggleDelegate(disciple);
                    ui.Refresh(state);
                    ShowDisciple(disciple);
                }) : null, gear: state.GearLabels(disciple.weapon, disciple), progressState: state, memberId: disciple.id,
                onSlotClick: slot => ShowArmoury(disciple.id, slot), flashSlot: ConsumeFlashSlot(),
                prevChar: prevChar, nextChar: nextChar, counterText: counterText);
            DiscipleActions(disciple);
        }

        private void ShowProtagonist()
        {
            var hero = state.Protagonist;
            string storyWeapon = RankSystem.Catalog.breakthroughs?.FirstOrDefault(
                entry => entry.id == hero.weapon && entry.type == "weapon")?.name ?? hero.weapon;
            var (prevChar, nextChar, counterText) = CharacterNav(GameState.HeroId);
            ui.ShowCharacter(hero.name, UiKit.HeroTitle(hero) == hero.name ? "" : UiKit.HeroTitle(hero), hero.gender, PortraitService.IdOrDefault(hero.portrait, hero.lookId), hero.attrs, hero.lines,
                hero.weapon, state.WeaponRankDelta(hero.weapon), gear: state.GearLabels(storyWeapon), stats: state.HeroStats, attributeBonuses: Enumerable.Range(0, AttributeSystem.Count).Select(state.HeroAttributeBonus).ToArray(), progressState: state, memberId: GameState.HeroId,
                onSlotClick: slot => ShowArmoury(GameState.HeroId, slot), flashSlot: ConsumeFlashSlot(),
                prevChar: prevChar, nextChar: nextChar, counterText: counterText);
            HeroActions(); // v1125 #10: equip, 主修, training and manuals right on the hero page
        }

        private void ShowSect() => ShowSectLedgerPage(); // v1125 #9: GameBootstrap.V1125Ui.cs

        private string HousingInfo()
        {
            return $"外門以上床位 {AssignmentSystem.RankedCount(state)}／{state.Beds}";
        }

        private string BuildingWorldLabel(int index, BuildingData building)
        {
            if (building == null) return "";
            if (!state.IsUnderConstruction(index)) return building.name;
            var rec = state.ConstructionRecord(index, building);
            int left = rec != null ? Mathf.Max(1, rec.monthsLeft) : 1;
            return $"{building.name}（施工中・餘 {left} 旬）";
        }

        private void EndMonth()
        {
            if (state == null)
                return;
            if (choosingBuilding)
                CancelBuild();
            candidates = null;
            var delegateLogs = ExecuteAutoDelegateForEndTurn();
            var branchLogs = state.ProcessBranchDelegations();
            var before = (state.Silver, state.Food, state.Reputation);
            var constructingBefore = new List<int>();
            for (int i = 0; i < state.Buildings.Length; i++)
                if (state.Buildings[i] != null && state.IsUnderConstruction(i))
                    constructingBefore.Add(i);
            var previousMembers = state.Disciples.ToArray();
            var report = state.EndMonth();
            if (branchLogs.Length > 0)
                report.Lines.InsertRange(0, branchLogs);
            if (delegateLogs.Length > 0)
                report.Lines.InsertRange(0, delegateLogs);
            foreach (var member in previousMembers.Where(member => !state.Disciples.Contains(member)))
                world?.RemoveDisciple(member);
            if (world != null && world.Alive)
            {
                foreach (int slot in constructingBefore)
                {
                    var b = state.Buildings[slot];
                    if (b != null)
                        world.PlaceBuilding(slot, b, state.FootprintCells(slot, b),
                            state.IsUnderConstruction(slot), BuildingWorldLabel(slot, b));
                }
            }
            ShowCommands();
            if (openBuilding != null && ui.BuildingOpen)
                ShowBuilding(openBuilding);
            AudioManager.Play("month");
            ui.Refresh(state);
            tutorial?.Record("end_month");
            if (!state.Save())
                report.Lines.Add("自動存檔失敗。");
            void ReadReport()
            {
                tutorial?.Record("read_report");
                if (!state.Save())
                    ui.Message("自動存檔失敗。");
            }
            ShowMonthReport("門派月報", report.Lines, before, () =>
            {
                ReadReport();
                if (state.RecentInsights.Count > 0 && !capturing && !ui.ModalOpen)
                {
                    var ins = state.RecentInsights[0];
                    state.RecentInsights.RemoveAt(0);
                    string heading = ins.kind switch
                    {
                        "upgrade" => "天賦進階",
                        "cleanse" => "洗除舊疾",
                        "pending_replace" => "靈光乍現",
                        _ => "歷練頓悟"
                    };
                    ui.ShowActionReport(heading, ins.memberName, ins.memberId == GameState.HeroId ? "掌門" : "本門弟子",
                        ins.portraitId, ins.gender, ins.quote, ins.summary, new[] { ins.summary }, () =>
                        {
                            if (state.FactionWorld.envoy != null) ShowFactionEnvoy();
                        });
                    return;
                }
                if (state.FactionWorld.envoy != null) ShowFactionEnvoy();
            }); // v1125 #20: scroll + 軍師 + new-month opener
        }

        private bool TutorialApGrant(ActionData action)
        {
            string trigger = action.type == "build" ? "build_any" : action.type;
            return tutorial?.CanFund(trigger) == true && (trigger == "build_any" || trigger == "recruit");
        }

        private bool CouncilLocked(ActionData action) =>
            action.id == "council" && state.BuildingLevel("council") < 2;

        // Recruitment opens a menu. Each paid method checks its own cost, and elevation costs no AP.
        private bool CanUseAp(ActionData action) => !CouncilLocked(action) && (action.type == "recruit" ||
            state.ActionPoints >= action.apCost || TutorialApGrant(action));

        private bool SpendActionAp(ActionData action)
        {
            if (state.TrySpendAp(action.apCost, action.id))
                return true;
            return TutorialApGrant(action) && state.TrySpendAp(state.ActionPoints, action.id);
        }

        private string ActionLabel(ActionData action)
        {
            // v1125 #8: only actions that really spend action points show them; menus that open a page get 「›」.
            bool opensPage = action.type is "build" or "recruit";
            if (action.type == "recruit")
                return $"{action.name}　›";
            int silver = action.cost.silver;
            string resources = silver == 0 && action.cost.food == 0 && action.cost.materials == 0 ? "" : $"\n{CostText(silver, action.cost.food, action.cost.materials)}";
            string reason = CouncilLocked(action) ? "（議事堂二級後才能整理）"
                : !CanUseAp(action) ? "（行動力不足）" : !state.CanPay(action.cost) ? "（資源不足）" : "";
            string ap = action.apCost > 0 ? $"　行動力 {action.apCost}" : "";
            return $"{action.name}{(opensPage ? "　›" : ap)}{reason}{resources}";
        }

        private static string CostText(int silver, int food, int materials = 0)
        {
            var parts = new List<string>();
            if (silver > 0) parts.Add($"銀\u00A0{silver}");
            if (food > 0) parts.Add($"糧\u00A0{food}");
            if (materials > 0) parts.Add($"材\u00A0{materials}");
            return string.Join("／", parts);
        }

        internal static string Changes(Yield effect)
        {
            var changes = new List<string>();
            if (effect.silver != 0) changes.Add($"銀兩 {effect.silver:+0;-0}");
            if (effect.food != 0) changes.Add($"糧食 {effect.food:+0;-0}");
            if (effect.materials != 0) changes.Add($"材料 {effect.materials:+0;-0}");
            if (effect.reputation != 0) changes.Add($"聲望 {effect.reputation:+0;-0}");
            return string.Join("、", changes);
        }

        // ── v1129 #9 & #14: Multi-Stronghold Courtyards, Hero Relocation, and Regional Resource Raids ──

        private void OpenRenameSectModal()
        {
            string draft = state.SectName;
            ui.ShowCreation("更改門派名號",
                new[] { $"現用門號：{state.SectName}（流亡立幟可自訂門號，日後光復崤山亦可選擇重舉【崤山劍門】大旗）" },
                new (string, Action)[]
                {
                    ("取消", () => ui.CloseModal(force: true)),
                    ("確定更名", () =>
                    {
                        if (!string.IsNullOrWhiteSpace(draft))
                        {
                            state.Story.customSectName = draft.Trim();
                            ui.Refresh(state);
                            ShowCommands();
                            ui.Message($"門派名號已更定為【{state.SectName}】！");
                        }
                        ui.CloseModal(force: true);
                    })
                }, null);
            ui.CreationSectNameInput(draft, v => { if (!string.IsNullOrWhiteSpace(v)) draft = v.Trim(); },
                GameState.RandomSectName);
        }

        internal void SwitchToStronghold(string nodeId)
        {
            if (state == null || !state.SwitchActiveStronghold(nodeId)) return;
            var mapData = WorldMapData.Load();
            if (world != null && world.Alive) world.Destroy();
            courtyardReady = BootStep("courtyard", BuildCourtyard);
            ui.CloseModal(force: true);
            ui.Refresh(state);
            ShowCommands();
            ui.Message($"已切入「{mapData.NodeLabel(nodeId)}」據點庭院，可獨立興建或拆除屋舍。");
        }

        private void OpenStrongholdsAndResources()
        {
            ui.ShowStrongholdsAndResources(state,
                SwitchToStronghold,
                () => { if (!capturing) state.Save(); },
                res => RaidResourceNode(res),
                nodeId =>
                {
                    ui.CloseModal(force: true);
                    if (map == null || !map.IsOpen) ToggleWorldMap();
                    map?.FocusNode(nodeId);
                },
                () => ui.CloseModal(force: true));
        }

        private void RaidResourceNode(RegionalResourceNode res)
        {
            if (res == null) return;
            if (!state.CanRaidResource(res, out int hops))
            {
                ui.Message($"距離過遠（距 {hops} 站），須先率隊或佔領鄰近 1 站內據點方可奇襲「{res.name}」。");
                return;
            }
            if (state.ActionPoints < 1)
            {
                ui.Message("行動力不足，須至少 1 點行動力方能奇襲資源點。");
                return;
            }
            ui.CloseModal(force: true);
            ui.ChooseAssignment(state, $"奇襲「{res.name}」（削弱敵派實力）", "combat", 4, party =>
            {
                if (party == null || party.Length == 0) return;
                if (state.ActionPoints < 1 || !AssignmentSystem.Commit(state, party, "combat") ||
                    !state.TrySpendAp(1, "raid_resource")) return;
                var parentFac = state.ResourceHolderFaction(res); // v1129 S2ECON: whoever holds the point now
                var request = state.ResourceRaidRequest(res, parentFac);
                request.expeditionParty = party;
                request.onComplete = won =>
                {
                    if (won)
                    {
                        state.WinResourceRaid(res, parentFac);
                        ui.Message($"奇襲大勝！奪下「{res.name}」，每旬自動進貢，無須派人留在當地，並削弱 {parentFac?.Label ?? "敵派"} 勢力實力！");
                    }
                    else
                    {
                        ui.Message($"奇襲「{res.name}」受挫撤返，守軍尚未動搖。");
                    }
                    ui.Refresh(state);
                    ShowCommands();
                };
                ui.StartTurnBattle(state, request, this);
            });
        }
    }
}
