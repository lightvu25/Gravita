using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

/// <summary>
/// Phase 3 EditMode contract tests covering TASK-10 through TASK-12 and TEST-15D:
///   - TASK-10: BootstrapUI Tap-to-Start -> MainMenu, MainMenuUI MenuReturnRequest (Map, Runner, Active/Expired EventDetail + Bonus), Menu-only BlindBoxUI
///   - TASK-11: CampaignMapUI, RunnerUI, EventDetailPopupUI, EventPanelUI validation & direct async ScreenTransition fade
///   - TASK-12: LevelFlowController Start() context consume, TEST-10 Runner Pause -> Quit without settlement, CRIT-06 ResetLevel settlement clear, CRIT-10 Runner pause title
///   - TEST-15D: V2.2-CRITICAL-02 aborted late Gameplay arrival synchronous startup suppression with autoStartLevel == true & recovery
/// </summary>
public class SceneSplitPhase3ContractTests : EconomyTestHarnessBase
{
    private sealed class FakeSceneLoadOperation : ISceneLoadOperation
    {
        public bool IsDone { get; set; }
        public float Progress { get; set; }
        public bool AllowSceneActivation { get; set; } = true;
        public AsyncOperation NativeOperation => null;
    }

    private sealed class FakeSceneLoadBackend : ISceneLoadBackend
    {
        public float RealtimeSinceStartup { get; set; }
        public readonly HashSet<string> ValidScenes = new HashSet<string>(StringComparer.Ordinal)
        {
            SceneNames.Loading,
            SceneNames.Bootstrap,
            SceneNames.MainMenu,
            SceneNames.Gameplay
        };

        public readonly List<(string SceneName, FakeSceneLoadOperation Op)> StartedLoads =
            new List<(string SceneName, FakeSceneLoadOperation Op)>();

        public bool CanStreamedLevelBeLoaded(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName) && ValidScenes.Contains(sceneName);
        }

        public ISceneLoadOperation LoadSceneAsync(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
        {
            var op = new FakeSceneLoadOperation();
            StartedLoads.Add((sceneName, op));
            return op;
        }
    }

    [SetUp]
    public override void BaseSetUp()
    {
        base.BaseSetUp();
        ResetAllPhase3Statics();
    }

    [TearDown]
    public override void BaseTearDown()
    {
        ResetAllPhase3Statics();
        base.BaseTearDown();
    }

    private static void ResetAllPhase3Statics()
    {
        Time.timeScale = 1f;
        SceneLoader.ResetStaticState();
        GameplaySessionContext.ResetStaticState();
        ScreenTransition.ResetStaticState();
        GameInput.ResetStaticState();
        RewardService.ResetStaticState();
        EconomyManager.ResetStaticState();
        ProgressionManager.ResetStaticState();
        CosmeticService.ResetStaticState();
        IAPManager.ResetStaticState();
        ShopManager.ResetStaticState();
        AnalyticsService.ResetStaticState();
        CoinBonusService.ResetStaticState();
        BlindBoxService.ResetStaticState();
        MissionService.ResetStaticState();
        AchievementService.ResetStaticState();
        EventService.ResetStaticState();
        CampaignEconomyService.ResetStaticState();
        ObjectPoolManager.ResetStaticState();
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(field, $"Field '{fieldName}' not found on {target.GetType().Name}.");
        field.SetValue(target, value);
    }

    private static T GetPrivateField<T>(object target, string fieldName)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(field, $"Field '{fieldName}' not found on {target.GetType().Name}.");
        return (T)field.GetValue(target);
    }

    private static void InvokePrivateMethod(object target, string methodName, params object[] args)
    {
        MethodInfo method = target.GetType().GetMethod(
            methodName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(method, $"Method '{methodName}' not found on {target.GetType().Name}.");
        method.Invoke(target, args);
    }

    private Button CreateTestButton(string name, Transform parent = null)
    {
        GameObject go = CreateTestGameObject(name);
        var rt = go.AddComponent<RectTransform>();
        if (parent != null) rt.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        return btn;
    }

    private TMP_Text CreateTestText(string name, Transform parent = null)
    {
        GameObject go = CreateTestGameObject(name);
        var rt = go.AddComponent<RectTransform>();
        if (parent != null) rt.SetParent(parent, false);
        return go.AddComponent<TextMeshProUGUI>();
    }

    private LevelData CreateValidLevelData(string id = "campaign_test_01")
    {
        GameObject layoutGo = CreateTestGameObject(id + "_LayoutPrefab");
        layoutGo.SetActive(false);
        layoutGo.AddComponent<LevelRoot>();

        LevelData level = TrackAsset(ScriptableObject.CreateInstance<LevelData>());
        level.levelId = id;
        level.displayName = id;
        level.layoutPrefab = layoutGo;
        level.primaryObjective = new ObjectiveDefinition
        {
            objectiveType = ObjectiveType.ReachExit,
            requiredCount = 0,
            description = "Reach Exit"
        };
        return level;
    }

    private GameEventDefinition CreateTestEvent(
        string eventId,
        bool active,
        EventGameplayMode gameplayMode = EventGameplayMode.LevelClimb,
        EventBannerActionType bannerAction = EventBannerActionType.OpenEventDetailPopup,
        EventBannerActionType ctaAction = EventBannerActionType.StartRunnerMode,
        LevelData stageLevel = null)
    {
        GameEventDefinition evt = TrackAsset(ScriptableObject.CreateInstance<GameEventDefinition>());
        DateTime startLocal = active ? LocalClock.Now.Date : LocalClock.Now.Date.AddDays(-10);

        if (gameplayMode == EventGameplayMode.LevelClimb)
        {
            evt.ConfigureLevelClimb(
                id: eventId,
                displayTitle: eventId,
                rulesText: "Rules",
                fixedDateSchedule: true,
                isoStartDate: startLocal.ToString("yyyy-MM-dd"),
                daysDuration: 3,
                hideExpired: false,
                eventProgressMode: EventProgressMode.ProgressBarWithMilestones,
                stageLevels: stageLevel != null ? new[] { stageLevel } : Array.Empty<LevelData>());
        }
        else
        {
            evt.Configure(
                id: eventId,
                displayTitle: eventId,
                rulesText: "Rules",
                fixedDateSchedule: true,
                isoStartDate: startLocal.ToString("yyyy-MM-dd"),
                daysDuration: 3,
                hideExpired: false,
                bannerClickAction: bannerAction,
                detailCtaLabel: "PLAY RUNNER",
                detailCtaAction: ctaAction,
                detailCtaPanel: UIPanelType.Runner,
                detailCtaRunnerMode: RunnerModeKind.Endless,
                eventTasks: null);
        }

        return evt;
    }

    private void SetupMenuUIShell(
        out UIManager uiMgr,
        out MainMenuUI mainMenuUI,
        out EventPanelUI eventPanelUI,
        out EventDetailPopupUI eventDetailPopupUI,
        out GameObject coinBonusGo)
    {
        GameObject uiMgrGo = CreateTestGameObject("UIManager");
        uiMgr = uiMgrGo.AddComponent<UIManager>();

        GameObject mainMenuGo = CreateTestGameObject("MainMenuScreen");
        mainMenuGo.AddComponent<RectTransform>();
        mainMenuUI = mainMenuGo.AddComponent<MainMenuUI>();

        GameObject mapGo = CreateTestGameObject("CampaignMapOverlay");
        mapGo.AddComponent<RectTransform>();
        mapGo.AddComponent<CampaignMapUI>();

        GameObject runnerGo = CreateTestGameObject("RunnerOverlay");
        runnerGo.AddComponent<RectTransform>();
        runnerGo.AddComponent<RunnerUI>();

        GameObject eventGo = CreateTestGameObject("EventOverlay");
        eventGo.AddComponent<RectTransform>();
        eventPanelUI = eventGo.AddComponent<EventPanelUI>();

        GameObject detailGo = CreateTestGameObject("EventDetailPopup");
        detailGo.AddComponent<RectTransform>();
        eventDetailPopupUI = detailGo.AddComponent<EventDetailPopupUI>();

        coinBonusGo = CreateTestGameObject("RewardPopup");
        coinBonusGo.AddComponent<RectTransform>();
        var coinUi = coinBonusGo.AddComponent<CoinUI>();
        SetPrivateField(coinUi, "coinsText", CreateTestText("CoinsText", coinBonusGo.transform));
        SetPrivateField(coinUi, "collectButton", CreateTestButton("CollectBtn", coinBonusGo.transform));
        InvokeLifecycleIfPresent(coinUi, "Awake");
        coinBonusGo.SetActive(false);

        SetPrivateField(uiMgr, "panelMappings", new List<UIManager.UIPanelMapping>
        {
            new UIManager.UIPanelMapping { panelType = UIPanelType.MainMenu, panelObject = mainMenuGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Map, panelObject = mapGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Runner, panelObject = runnerGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.Event, panelObject = eventGo, layer = UILayer.Screen },
            new UIManager.UIPanelMapping { panelType = UIPanelType.EventDetail, panelObject = detailGo, layer = UILayer.Popup },
            new UIManager.UIPanelMapping { panelType = UIPanelType.CoinBonus, panelObject = coinBonusGo, layer = UILayer.Popup }
        });

        InvokeLifecycleIfPresent(uiMgr, "Awake");
        InvokeLifecycleIfPresent(mainMenuUI, "Awake");
        InvokeLifecycleIfPresent(eventPanelUI, "Awake");
        InvokeLifecycleIfPresent(eventDetailPopupUI, "Awake");
    }

    private void SetupRunnerGameplayEnvironment(
        out LevelFlowController flow,
        out MazeRunnerService runner,
        out InGameHUD hud,
        out CutsceneManager cutscene)
    {
        RunnerAssetBootstrap.EnsureRunnerAssetsExist(forceRebuild: false);
        RunnerModeConfig sourceConfig = AssetDatabase.LoadAssetAtPath<RunnerModeConfig>(RunnerAssetBootstrap.ModeConfigAssetPath);
        RunnerModeConfig testConfig = TrackAsset(UnityEngine.Object.Instantiate(sourceConfig));
        testConfig.lookaheadRooms = 1;
        testConfig.retainedPreviousRooms = 1;
        testConfig.throatLengthCells = 2;

        GameObject globalGridGo = CreateTestGameObject("GlobalTilemapGrid");
        globalGridGo.AddComponent<Grid>();
        GameObject wallGo = CreateTestGameObject("GlobalWallTilemap");
        wallGo.transform.SetParent(globalGridGo.transform, false);
        Tilemap globalWallTm = wallGo.AddComponent<Tilemap>();
        wallGo.AddComponent<TilemapRenderer>();

        GameObject mergerGo = CreateTestGameObject("RuntimeTileMerger");
        RuntimeTilemapMerger merger = mergerGo.AddComponent<RuntimeTilemapMerger>();
        SetPrivateField(merger, "globalWallTilemap", globalWallTm);
        SetPrivateField(merger, "fillPadding", 1);

        GameObject sysGo = CreateTestGameObject("GameSystems");
        LevelLoader loader = sysGo.AddComponent<LevelLoader>();
        ObjectiveSystem objSys = sysGo.AddComponent<ObjectiveSystem>();
        flow = sysGo.AddComponent<LevelFlowController>();
        cutscene = sysGo.AddComponent<CutsceneManager>();
        SetPrivateField(flow, "levelLoader", loader);
        SetPrivateField(flow, "objectiveSystem", objSys);
        SetPrivateField(flow, "cutsceneManager", cutscene);
        SetPrivateField(flow, "maxRevivesPerLevel", 0);

        RuntimeLevelPopulator populator = sysGo.AddComponent<RuntimeLevelPopulator>();
        populator.SetDefaultProfile(testConfig.defaultPopulationProfile);

        runner = sysGo.AddComponent<MazeRunnerService>();
        Transform roomsParent = CreateTestGameObject("RunnerRooms").transform;
        runner.ConfigureForTesting(testConfig, flow, merger, populator, roomsParent, fixedSeed: 13579);

        GameObject playerGo = CreateTestGameObject("Player");
        var rb = playerGo.AddComponent<Rigidbody2D>();
        rb.gravityScale = 0f;
        playerGo.AddComponent<BoxCollider2D>();
        PlayerMovement pm = playerGo.AddComponent<PlayerMovement>();

        GameObject hudGo = CreateTestGameObject("GameplayScreen");
        hudGo.AddComponent<RectTransform>();
        hud = hudGo.AddComponent<InGameHUD>();
        SetPrivateField(hud, "flowController", flow);
        SetPrivateField(hud, "movesText", CreateTestText("MovesText", hudGo.transform));
        SetPrivateField(hud, "coinsText", CreateTestText("CoinsText", hudGo.transform));

        InvokeLifecycleIfPresent(pm, "Awake");
        InvokeLifecycleIfPresent(flow, "Awake");
        InvokeLifecycleIfPresent(runner, "Awake");
        InvokeLifecycleIfPresent(hud, "Awake");
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-10 Tests
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Task10_BootstrapTapToStart_MenuOnlyBlindBox_AndMenuReturnRouting()
    {
        var fakeBackend = new FakeSceneLoadBackend();
        SceneLoader.SetBackendForTesting(fakeBackend);

        // 1. BootstrapUI routes Tap-to-Start through SceneLoader direct fade (MainMenu, useLoadingScene=false)
        GameObject bootGo = CreateTestGameObject("BootstrapCanvas");
        BootstrapUI bootstrapUI = bootGo.AddComponent<BootstrapUI>();
        SetPrivateField(bootstrapUI, "useFadeTransition", false);
        InvokeLifecycleIfPresent(bootstrapUI, "Awake");

        bootstrapUI.Continue();
        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);
        Assert.AreEqual(SceneNames.MainMenu, SceneLoader.ActiveDestinationScene);
        Assert.AreEqual(1, fakeBackend.StartedLoads.Count);
        Assert.AreEqual(SceneNames.MainMenu, fakeBackend.StartedLoads[0].SceneName);

        fakeBackend.StartedLoads[0].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.MainMenu);
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);

        // 2. Menu-only BlindBoxUI operates cleanly with null LevelFlowController & null InGameHUD
        SpawnSingleton<EconomyManager>("Economy");
        SpawnSingleton<RewardService>("RewardService");
        SpawnSingleton<BlindBoxService>("BlindBoxService");

        GameObject blindBoxGo = CreateTestGameObject("BlindBoxPopup");
        blindBoxGo.AddComponent<RectTransform>();
        BlindBoxUI blindBoxUI = blindBoxGo.AddComponent<BlindBoxUI>();
        SetPrivateField(blindBoxUI, "doubleButton", CreateTestButton("DoubleBtn", blindBoxGo.transform));
        SetPrivateField(blindBoxUI, "exitButton", CreateTestButton("ExitBtn", blindBoxGo.transform));
        InvokeLifecycleIfPresent(blindBoxUI, "Awake");
        Assert.DoesNotThrow(() => blindBoxUI.Show());
        Assert.DoesNotThrow(() => blindBoxUI.Hide());

        // 3. MainMenuUI.Start() consumes MenuReturnRequest for Map, Runner, Active EventDetail+Bonus, Expired EventDetail+Bonus
        SetupMenuUIShell(
            out UIManager uiMgr,
            out MainMenuUI mainMenuUI,
            out EventPanelUI eventPanelUI,
            out EventDetailPopupUI detailPopupUI,
            out GameObject coinBonusGo);

        // 3a: Runner return
        GameplaySessionContext.SetMenuReturn(MenuReturnDestination.Runner);
        InvokeLifecycleIfPresent(mainMenuUI, "Start");
        Assert.IsFalse(GameplaySessionContext.HasPendingMenuReturn);
        Assert.AreEqual(UIPanelType.Runner, uiMgr.CurrentScreen);

        // 3b: Map return
        GameplaySessionContext.SetMenuReturn(MenuReturnDestination.Map);
        Assert.IsTrue(mainMenuUI.ConsumePendingMenuReturnIfAny());
        Assert.AreEqual(UIPanelType.Map, uiMgr.CurrentScreen);

        // 3c: Active EventDetail return + PendingEventCompletionBonus
        LevelData stageLvl = CreateValidLevelData("ev_return_stage");
        GameEventDefinition activeEvt = CreateTestEvent("ev_active_ret", active: true, stageLevel: stageLvl);
        var bonus = new RewardBundle();
        bonus.Add(RewardType.Gems, 10);

        GameplaySessionContext.SetMenuReturn(MenuReturnDestination.EventDetail, activeEvt, bonus);
        Assert.IsTrue(mainMenuUI.ConsumePendingMenuReturnIfAny());
        Assert.AreEqual(UIPanelType.Event, uiMgr.CurrentScreen);
        Assert.IsTrue(uiMgr.IsPanelOpen(UIPanelType.EventDetail));
        Assert.AreSame(activeEvt, detailPopupUI.BoundEvent);
        Assert.IsTrue(coinBonusGo.activeSelf, "Non-empty PendingEventCompletionBonus should trigger RewardPopup.");
        uiMgr.ClosePanelIfOpen(UIPanelType.CoinBonus);
        uiMgr.ClosePanelIfOpen(UIPanelType.EventDetail);

        // 3d: Expired EventDetail degrades gracefully to Event screen WITHOUT opening EventDetailPopupUI, still shows bonus
        GameEventDefinition expiredEvt = CreateTestEvent("ev_expired_ret", active: false, stageLevel: stageLvl);
        GameplaySessionContext.SetMenuReturn(MenuReturnDestination.EventDetail, expiredEvt, bonus);
        Assert.IsTrue(mainMenuUI.ConsumePendingMenuReturnIfAny());
        Assert.AreEqual(UIPanelType.Event, uiMgr.CurrentScreen);
        Assert.IsFalse(uiMgr.IsPanelOpen(UIPanelType.EventDetail), "Expired returning event must NOT open EventDetailPopup.");
        Assert.IsTrue(coinBonusGo.activeSelf, "Completion bonus popup should still display when event just expired.");
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-11 Tests
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Task11_MenuModeLaunchers_ValidateBeforeTransition_AndUseDirectFadeToGameplay()
    {
        var fakeBackend = new FakeSceneLoadBackend();
        SceneLoader.SetBackendForTesting(fakeBackend);

        // 1. CampaignMapUI: valid level transitions directly to Gameplay (useLoadingScene: false, suppressAutoRevealOnArrival: true)
        GameObject mapGo = CreateTestGameObject("CampaignMapOverlay");
        mapGo.AddComponent<RectTransform>();
        CampaignMapUI mapUI = mapGo.AddComponent<CampaignMapUI>();
        InvokeLifecycleIfPresent(mapUI, "Awake");

        LevelData invalidLevel = TrackAsset(ScriptableObject.CreateInstance<LevelData>());
        invalidLevel.levelId = "bad_lvl";
        UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Invalid Campaign launch request"));
        Assert.IsFalse(mapUI.TryLaunchLevel(invalidLevel));
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);
        Assert.AreEqual(0, fakeBackend.StartedLoads.Count);

        LevelData validLevel = CreateValidLevelData("lvl_01");
        Assert.IsTrue(mapUI.TryLaunchLevel(validLevel));
        Assert.IsTrue(GameplaySessionContext.HasPendingLaunch);
        Assert.AreEqual(GameplaySessionMode.Campaign, GameplaySessionContext.PeekLaunchRequest().Mode);
        Assert.AreEqual(SceneTransitionState.FadingOut, SceneLoader.State);
        Assert.AreEqual(SceneNames.Gameplay, SceneLoader.ActiveDestinationScene);

        // Complete transition & return to Idle
        ScreenTransition.Instance.InstantCover();
        Assert.AreEqual(1, fakeBackend.StartedLoads.Count);
        Assert.AreEqual(SceneNames.Gameplay, fakeBackend.StartedLoads[0].SceneName);
        fakeBackend.StartedLoads[0].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Gameplay);
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State, "suppressAutoRevealOnArrival=true should arrive directly in Idle covered.");
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out _));

        // 2. RunnerUI: direct fade transition to Gameplay with MazeRunner request
        GameObject runnerGo = CreateTestGameObject("RunnerOverlay");
        runnerGo.AddComponent<RectTransform>();
        RunnerUI runnerUI = runnerGo.AddComponent<RunnerUI>();
        InvokeLifecycleIfPresent(runnerUI, "Awake");

        Assert.IsTrue(runnerUI.TryStartSelectedRun());
        Assert.AreEqual(GameplaySessionMode.MazeRunner, GameplaySessionContext.PeekLaunchRequest().Mode);
        Assert.IsNull(GameplaySessionContext.PeekLaunchRequest().OriginatingEvent);
        Assert.AreEqual(SceneNames.Gameplay, SceneLoader.ActiveDestinationScene);

        ScreenTransition.Instance.InstantCover();
        fakeBackend.StartedLoads[1].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Gameplay);
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out _));

        // 3. EventDetailPopupUI (LevelClimb & TaskChecklist/StartRunnerMode) + EventPanelUI
        GameObject detailGo = CreateTestGameObject("EventDetailPopup");
        detailGo.AddComponent<RectTransform>();
        EventDetailPopupUI detailPopup = detailGo.AddComponent<EventDetailPopupUI>();
        Button ctaBtn = CreateTestButton("CtaBtn", detailGo.transform);
        SetPrivateField(detailPopup, "ctaActionButton", ctaBtn);
        InvokeLifecycleIfPresent(detailPopup, "Awake");

        GameEventDefinition climbEvt = CreateTestEvent("ev_climb_t11", active: true, EventGameplayMode.LevelClimb, stageLevel: validLevel);
        detailPopup.BindEvent(climbEvt);
        ctaBtn.onClick.Invoke();
        Assert.AreEqual(GameplaySessionMode.EventStage, GameplaySessionContext.PeekLaunchRequest().Mode);
        Assert.AreSame(climbEvt, GameplaySessionContext.PeekLaunchRequest().OriginatingEvent);
        ScreenTransition.Instance.InstantCover();
        fakeBackend.StartedLoads[2].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Gameplay);
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out _));

        // Expired Event CTA rejected without leaving Idle
        GameEventDefinition expiredRunnerEvt = CreateTestEvent(
            "ev_expired_runner",
            active: false,
            gameplayMode: EventGameplayMode.TaskChecklist,
            bannerAction: EventBannerActionType.StartRunnerMode,
            ctaAction: EventBannerActionType.StartRunnerMode);
        detailPopup.BindEvent(expiredRunnerEvt);
        UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("expired event"));
        ctaBtn.onClick.Invoke();
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);
        Assert.IsFalse(GameplaySessionContext.HasPendingLaunch);

        // Active Event Banner launching Runner sets OriginatingEvent
        GameEventDefinition activeBannerRunnerEvt = CreateTestEvent(
            "ev_banner_runner",
            active: true,
            gameplayMode: EventGameplayMode.TaskChecklist,
            bannerAction: EventBannerActionType.StartRunnerMode,
            ctaAction: EventBannerActionType.StartRunnerMode);

        Assert.IsTrue(EventDetailPopupUI.ExecuteEventAction(
            EventBannerActionType.StartRunnerMode,
            UIPanelType.Runner,
            RunnerModeKind.Endless,
            originatingEvent: activeBannerRunnerEvt));
        Assert.AreEqual(GameplaySessionMode.MazeRunner, GameplaySessionContext.PeekLaunchRequest().Mode);
        Assert.AreSame(activeBannerRunnerEvt, GameplaySessionContext.PeekLaunchRequest().OriginatingEvent);
        Assert.AreEqual(MenuReturnDestination.EventDetail, GameplaySessionContext.PeekLaunchRequest().OriginatingDestination);
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-12 Tests (TEST-10, CRIT-04, CRIT-06, CRIT-10)
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Task12_GameplayLaunchConsume_RunnerPauseAbortWithoutSettlement_SettlementResetOnRestart_AndReturnRouting()
    {
        var fakeBackend = new FakeSceneLoadBackend();
        SceneLoader.SetBackendForTesting(fakeBackend);

        EconomyManager economy = SpawnSingleton<EconomyManager>("Economy");
        SpawnSingleton<RewardService>("RewardService");
        ProgressionManager progression = SpawnSingleton<ProgressionManager>("Progression");
        SetupRunnerGameplayEnvironment(out LevelFlowController flow, out MazeRunnerService runner, out InGameHUD hud, out _);

        // 1. Campaign launch consumed in Start(), settlements cleared in ResetLevel() (CRIT-06)
        LevelData campaignLvl = CreateValidLevelData("lvl_reset_settlement");
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(campaignLvl));
        InvokeLifecycleIfPresent(flow, "Start");
        Assert.AreEqual(LevelState.Playing, flow.CurrentState);
        Assert.AreEqual(GameplaySessionMode.Campaign, flow.ActiveSessionMode);
        Assert.IsTrue(progression.IsLoadoutLocked);

        var staleBundle = new RewardBundle();
        staleBundle.Add(RewardType.Coins, 42);
        typeof(LevelFlowController).GetProperty("LastClearReward")?.SetValue(flow, staleBundle);
        typeof(LevelFlowController).GetProperty("LastEventStageSettlement")?.SetValue(
            flow,
            new EventStageSettlementResult { EventId = "ev_old", StageCoinsGranted = 15 });
        typeof(LevelFlowController).GetProperty("LastEconomySettlement")?.SetValue(
            flow,
            new LevelEconomySettlement("lvl_reset_settlement", 1, true, 0, 3, 3, 0, 5, 5, true, false, 42, 0, false, 0, 0, false, staleBundle));

        flow.ResetLevel();
        Assert.IsNull(flow.LastClearReward, "CRIT-06: ResetLevel must clear LastClearReward.");
        Assert.IsTrue(string.IsNullOrEmpty(flow.LastEconomySettlement.LevelId), "CRIT-06: ResetLevel must clear LastEconomySettlement.");
        Assert.IsTrue(string.IsNullOrEmpty(flow.LastEventStageSettlement.EventId), "CRIT-06: ResetLevel must clear LastEventStageSettlement.");

        // Quit Campaign -> MenuReturnDestination.Map + loadout unlocked
        flow.ReturnToMap();
        Assert.AreEqual(LevelState.Idle, flow.CurrentState);
        Assert.IsFalse(progression.IsLoadoutLocked);
        Assert.IsTrue(GameplaySessionContext.TryConsumeMenuReturn(out MenuReturnRequest mapReturn));
        Assert.AreEqual(MenuReturnDestination.Map, mapReturn.Destination);

        // Complete MainMenu transition back to Idle
        ScreenTransition.Instance.InstantCover();
        fakeBackend.StartedLoads[0].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.MainMenu);
        if (ScreenTransition.Instance != null && SceneLoader.State == SceneTransitionState.Revealing)
            ScreenTransition.Instance.InstantReveal();
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);

        // 2. Event-launched MazeRunner launch -> Room 2 cleared -> PauseMenuUI title -> Restart -> Pause Quit (TEST-10)
        GameEventDefinition originEvent = CreateTestEvent(
            "ev_runner_origin",
            active: true,
            gameplayMode: EventGameplayMode.TaskChecklist,
            bannerAction: EventBannerActionType.StartRunnerMode);

        Assert.IsTrue(GameplaySessionContext.TrySetMazeRunner(RunnerModeKind.Endless, originatingEvent: originEvent));
        InvokeLifecycleIfPresent(flow, "Start");

        Assert.IsTrue(runner.IsRunActive);
        Assert.AreEqual(GameplaySessionMode.MazeRunner, flow.ActiveSessionMode);
        Assert.AreSame(originEvent, flow.ActiveOriginatingEvent);
        Assert.AreEqual(1, runner.ActiveSession.CurrentRoomNumber);

        // Simulate clearing Room 1 -> advancing to Room 2 & picking up in-run coins
        runner.ActiveSession.RecordRoomCleared();
        runner.ActiveSession.AddInRunCoins(25);
        int coinsBeforeAbort = economy.Coins;
        int bestBeforeAbort = SaveManager.loadProfile().bestRunnerEndlessRooms;

        // PauseMenuUI title check (CRIT-10)
        GameObject pauseGo = CreateTestGameObject("PauseOverlay");
        pauseGo.AddComponent<RectTransform>();
        PauseMenuUI pauseUI = pauseGo.AddComponent<PauseMenuUI>();
        TMP_Text pauseTitle = CreateTestText("PauseTitle", pauseGo.transform);
        SetPrivateField(pauseUI, "flowController", flow);
        SetPrivateField(pauseUI, "levelTitleText", pauseTitle);
        InvokeLifecycleIfPresent(pauseUI, "Awake");
        pauseUI.Show();
        StringAssert.Contains("MAZE RUNNER", pauseTitle.text);
        StringAssert.Contains("ROOM", pauseTitle.text);

        // Restart preserves Event originating context for Runner
        runner.RestartRun();
        Assert.IsTrue(runner.IsRunActive);
        Assert.AreEqual(GameplaySessionMode.MazeRunner, flow.ActiveSessionMode);
        Assert.AreSame(originEvent, flow.ActiveOriginatingEvent);
        runner.ActiveSession.RecordRoomCleared();
        runner.ActiveSession.AddInRunCoins(12);

        // Pause -> Quit mid-run calls AbortActiveRunWithoutSettlement (TEST-10)
        Time.timeScale = 0f;
        Button quitBtn = CreateTestButton("QuitBtn", pauseGo.transform);
        SetPrivateField(pauseUI, "quitToMenuButton", quitBtn);
        InvokePrivateMethod(pauseUI, "UnbindButtons");
        InvokePrivateMethod(pauseUI, "BindButtons");
        quitBtn.onClick.Invoke();

        Assert.IsFalse(runner.IsRunActive);
        Assert.IsNull(runner.ActiveSession);
        Assert.IsFalse(runner.IsShowingRunnerResult);
        Assert.AreEqual(LevelState.Idle, flow.CurrentState);
        Assert.AreEqual(coinsBeforeAbort, economy.Coins, "TEST-10: Mid-run Quit must grant 0 settlement coins.");
        Assert.AreEqual(bestBeforeAbort, SaveManager.loadProfile().bestRunnerEndlessRooms, "TEST-10: Mid-run Quit must not update best rooms record.");
        Assert.AreEqual(1f, Time.timeScale, 0.001f);
        Assert.IsFalse(progression.IsLoadoutLocked);

        Assert.IsTrue(GameplaySessionContext.TryConsumeMenuReturn(out MenuReturnRequest eventRunnerReturn));
        Assert.AreEqual(MenuReturnDestination.EventDetail, eventRunnerReturn.Destination);
        Assert.AreSame(originEvent, eventRunnerReturn.ReturningEvent);
    }

    // ─────────────────────────────────────────────────────────────
    //  TEST-15D (V2.2-CRITICAL-02 Full MonoBehaviour Proof)
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Test15D_AbortedLateGameplayArrival_SuppressesAllGameplayHudCutsceneAndInputSideEffects_EvenWithAutoStartTrue()
    {
        var fakeBackend = new FakeSceneLoadBackend();
        SceneLoader.SetBackendForTesting(fakeBackend);

        SpawnSingleton<EconomyManager>("Economy");
        SpawnSingleton<RewardService>("RewardService");
        ProgressionManager progression = SpawnSingleton<ProgressionManager>("Progression");

        GameObject inputGo = CreateTestGameObject("GameInput");
        GameInput gameInput = inputGo.AddComponent<GameInput>();
        InvokeLifecycleIfPresent(gameInput, "Awake");
        gameInput.InitializeService();

        // Start valid Campaign transition -> stall destination past 15s -> latch abort
        LevelData queuedCampaign = CreateValidLevelData("queued_lvl");
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(queuedCampaign));
        Assert.IsTrue(SceneLoader.TransitionTo(SceneNames.Gameplay, useLoadingScene: false, fadeDuration: 0f, suppressAutoRevealOnArrival: true));
        Assert.AreEqual(1, fakeBackend.StartedLoads.Count);

        fakeBackend.RealtimeSinceStartup = 16.0f;
        UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("Destination load watchdog timed out"));
        SceneLoader.TickForTesting();
        Assert.AreEqual(SceneTransitionState.TimedOutDestinationPendingCompletion, SceneLoader.State);

        Assert.IsTrue(SceneLoader.RequestAbortTimedOutTransition(SceneNames.MainMenu));
        Assert.IsTrue(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);

        // Late Gameplay arrival at t=20s runs synchronously before MonoBehaviour Start()
        fakeBackend.RealtimeSinceStartup = 20.0f;
        fakeBackend.StartedLoads[0].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Gameplay);

        Assert.IsTrue(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);
        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);
        Assert.AreEqual(SceneNames.MainMenu, SceneLoader.ActiveDestinationScene);
        Assert.IsTrue(GetPrivateField<bool>(gameInput, "inputsExplicitlyDisabled"), "GameInput must stay disabled on aborted arrival frame.");
        Assert.AreEqual(1f, ScreenTransition.Instance.CurrentAlpha, 0.001f);

        // Construct Gameplay scene MonoBehaviours on that exact frame (autoStartLevel == true AND levelData != null!)
        SetupRunnerGameplayEnvironment(out LevelFlowController flow, out MazeRunnerService runner, out InGameHUD hud, out CutsceneManager cutscene);
        LevelData fallbackLevel = CreateValidLevelData("autoStart_fallback_lvl");
        SetPrivateField(flow, "autoStartLevel", true);
        SetPrivateField(flow, "levelData", fallbackLevel);

        int levelStartedEvents = 0;
        Action<LevelFlowController> onStarted = _ => levelStartedEvents++;
        LevelEvents.OnLevelStarted += onStarted;
        try
        {
            // Unity invokes Start() on the arrival frame
            InvokeLifecycleIfPresent(cutscene, "Start");
            InvokeLifecycleIfPresent(flow, "Start");
            InvokeLifecycleIfPresent(hud, "Start");
            cutscene.PlayOpening();
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("suppressed"));
            Assert.IsFalse(runner.StartRun(RunnerModeKind.Endless));

            Assert.AreEqual(LevelState.Idle, flow.CurrentState, "Aborted Gameplay arrival must keep LevelFlowController in Idle even with autoStartLevel=true.");
            Assert.IsNull(flow.CurrentRoot, "0 LevelRoots should be instantiated.");
            Assert.IsFalse(hud.gameObject.activeSelf, "InGameHUD must deactivate immediately on suppressed arrival.");
            Assert.AreEqual(0, hud.SpawnedPowerButtonCount);
            Assert.IsFalse(hud.HasGameplaySubscriptions);
            Assert.IsFalse(cutscene.IsSequenceRunning);
            Assert.IsFalse(runner.IsRunActive);
            Assert.AreEqual(0, levelStartedEvents);
            Assert.IsFalse(progression.IsLoadoutLocked);
        }
        finally
        {
            LevelEvents.OnLevelStarted -= onStarted;
        }

        // Complete deterministic redirect to MainMenu -> suppression clears cleanly
        fakeBackend.StartedLoads[1].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.MainMenu);
        Assert.IsFalse(GameplaySessionContext.IsStartupSuppressedByAbortedTransition, "Returning to MainMenu must clear suppression.");
        Assert.IsFalse(GetPrivateField<bool>(gameInput, "inputsExplicitlyDisabled"), "GameInput must re-enable cleanly on MainMenu.");

        if (ScreenTransition.Instance != null && SceneLoader.State == SceneTransitionState.Revealing)
            ScreenTransition.Instance.InstantReveal();

        // Subsequent normal Campaign launch works 100% unaffected
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(queuedCampaign));
        Assert.IsFalse(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);
        InvokeLifecycleIfPresent(flow, "Start");
        Assert.AreEqual(LevelState.Playing, flow.CurrentState);
        Assert.IsNotNull(flow.CurrentRoot);
    }
}
