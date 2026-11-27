using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using GoogleMobileAds.Samples;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// Phase 1 EditMode contract tests covering TASK-01 through TASK-04:
///   - TASK-02: GameplaySessionContext validation, consume-once, & aborted-arrival suppression
///   - TASK-01: ScreenTransition fade tokens, raycast blocking, SuppressNextAutoReveal
///   - TASK-01: SceneLoader 9-state FSM (TEST-15A/15B/15C/15D-phase1/15E)
///   - TASK-03: Shared PowerUpData catalog resolution without PowerUpController.Instance
///   - TASK-04: SubsystemRegistration static resets & MusicManager.AdoptMissingReferencesFrom
/// </summary>
public class SceneSplitPhase1ContractTests : EconomyTestHarnessBase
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

        public bool ReturnNullOperation { get; set; }

        public bool CanStreamedLevelBeLoaded(string sceneName)
        {
            return !string.IsNullOrEmpty(sceneName) && ValidScenes.Contains(sceneName);
        }

        public ISceneLoadOperation LoadSceneAsync(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
        {
            if (ReturnNullOperation)
                return null;

            var op = new FakeSceneLoadOperation();
            StartedLoads.Add((sceneName, op));
            return op;
        }
    }

    [SetUp]
    public override void BaseSetUp()
    {
        base.BaseSetUp();
        ResetAllPhase1Statics();
    }

    [TearDown]
    public override void BaseTearDown()
    {
        ResetAllPhase1Statics();
        base.BaseTearDown();
    }

    private static void ResetAllPhase1Statics()
    {
        Time.timeScale = 1f;
        SceneLoader.ResetStaticState();
        GameplaySessionContext.ResetStaticState();
        ScreenTransition.ResetStaticState();
        PowerUpController.ResetStaticControllerStateAccessorForTests();
        ObjectPoolManager.ResetStaticState();
        RewardService.ResetStaticState();
        MissionService.ResetStaticState();
        AchievementService.ResetStaticState();
        EventService.ResetStaticState();
        CampaignEconomyService.ResetStaticState();
        AdPolicyCoordinator.ResetStaticState();
        GoogleMobileAdsController.ResetStaticState();
        MusicManager.ResetStaticState();
    }

    private LevelData CreateValidLevelData(string id = "test_level_01")
    {
        var level = TrackAsset(ScriptableObject.CreateInstance<LevelData>());
        level.levelId = id;
        level.displayName = id;
        level.layoutPrefab = CreateTestGameObject(id + "_LayoutPrefab");
        return level;
    }

    private GameEventDefinition CreateLevelClimbEvent(string eventId, LevelData stageLevel, bool active)
    {
        var evt = TrackAsset(ScriptableObject.CreateInstance<GameEventDefinition>());
        DateTime startLocal = active ? LocalClock.Now.Date : LocalClock.Now.Date.AddDays(-10);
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
        return evt;
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-02: GameplaySessionContext
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void GameplaySessionContext_ValidatesPayloads_CrossClears_AndConsumesOnce()
    {
        LevelData validLevel = CreateValidLevelData("lvl_001");
        LevelData invalidLevel = TrackAsset(ScriptableObject.CreateInstance<LevelData>());
        invalidLevel.levelId = "missing_layout";

        // Invalid Campaign request clears any previous launch and returns false.
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(validLevel));
        Assert.IsTrue(GameplaySessionContext.HasPendingLaunch);

        LogAssert.Expect(LogType.Error, new Regex("Invalid Campaign launch request"));
        Assert.IsFalse(GameplaySessionContext.TrySetCampaignLevel(invalidLevel));
        Assert.IsFalse(GameplaySessionContext.HasPendingLaunch);

        // EventStage rejects expired events and out-of-range stage index.
        GameEventDefinition expiredEvt = CreateLevelClimbEvent("evt_expired", validLevel, active: false);
        LogAssert.Expect(LogType.Error, new Regex("no longer active"));
        Assert.IsFalse(GameplaySessionContext.TrySetEventStage(expiredEvt, 0));

        GameEventDefinition activeEvt = CreateLevelClimbEvent("evt_active", validLevel, active: true);
        LogAssert.Expect(LogType.Error, new Regex("Invalid EventStage launch request"));
        Assert.IsFalse(GameplaySessionContext.TrySetEventStage(activeEvt, 5));

        Assert.IsTrue(GameplaySessionContext.TrySetEventStage(activeEvt, 0));
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out GameplayLaunchRequest evtReq));
        Assert.AreEqual(GameplaySessionMode.EventStage, evtReq.Mode);
        Assert.AreSame(activeEvt, evtReq.EventDefinition);
        Assert.AreSame(validLevel, evtReq.StageLevelData);
        Assert.AreEqual(MenuReturnDestination.EventDetail, evtReq.OriginatingDestination);
        Assert.IsFalse(GameplaySessionContext.TryConsumeLaunchRequest(out _), "Consume must be one-shot.");

        // MazeRunner tracks optional originating Event and standalone Runner destination.
        Assert.IsTrue(GameplaySessionContext.TrySetMazeRunner(RunnerModeKind.Rooms10));
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out GameplayLaunchRequest runnerReq));
        Assert.AreEqual(GameplaySessionMode.MazeRunner, runnerReq.Mode);
        Assert.AreEqual(RunnerModeKind.Rooms10, runnerReq.RunnerMode);
        Assert.AreEqual(MenuReturnDestination.Runner, runnerReq.OriginatingDestination);
        Assert.IsNull(runnerReq.OriginatingEvent);

        Assert.IsTrue(GameplaySessionContext.TrySetMazeRunner(RunnerModeKind.Endless, originatingEvent: activeEvt));
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out GameplayLaunchRequest evtRunnerReq));
        Assert.AreSame(activeEvt, evtRunnerReq.OriginatingEvent);
        Assert.AreEqual(MenuReturnDestination.EventDetail, evtRunnerReq.OriginatingDestination);

        // MenuReturnRequest clones RewardBundle defensively and consumes once.
        var bonus = new RewardBundle();
        bonus.Add(RewardType.Coins, 150);
        GameplaySessionContext.SetMenuReturn(MenuReturnDestination.EventDetail, activeEvt, bonus);
        bonus.Add(RewardType.Coins, 999);
        Assert.IsTrue(GameplaySessionContext.TryConsumeMenuReturn(out MenuReturnRequest retReq));
        Assert.AreEqual(MenuReturnDestination.EventDetail, retReq.Destination);
        Assert.AreSame(activeEvt, retReq.ReturningEvent);
        Assert.AreEqual(150, retReq.PendingEventCompletionBonus.CoinCount);
        Assert.IsFalse(GameplaySessionContext.TryConsumeMenuReturn(out _));
    }

    [Test]
    public void GameplaySessionContext_StartupSuppression_BlocksConsumption_UntilClearedOrNewLaunch()
    {
        LevelData validLevel = CreateValidLevelData("lvl_suppression");
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(validLevel));

        GameplaySessionContext.SuppressGameplayStartupForAbortedTransition();
        Assert.IsTrue(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);
        Assert.IsFalse(GameplaySessionContext.HasPendingLaunch);
        Assert.IsFalse(GameplaySessionContext.TryConsumeLaunchRequest(out _));

        GameplaySessionContext.ClearStartupSuppression();
        Assert.IsFalse(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);

        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(validLevel));
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out GameplayLaunchRequest req));
        Assert.AreSame(validLevel, req.CampaignLevel);
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-01: ScreenTransition
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void ScreenTransition_FadeTokensNotifyOnSupersessionAndDestroy_AndBlockRaycastsUntilAlphaZero()
    {
        ScreenTransition transition = ScreenTransition.GetOrCreate();
        TrackAsset(transition.gameObject);

        int firstToken = -1;
        ScreenTransition.FadeResult? firstResult = null;
        int firstInvokeCount = 0;

        firstToken = transition.FadeOut(0.5f, (tok, res) =>
        {
            firstInvokeCount++;
            firstResult = res;
            Assert.AreEqual(firstToken, tok);
        });

        Assert.IsTrue(transition.IsFading);
        Assert.IsTrue(transition.IsBlockingRaycasts);

        // Competing fade supersedes the first fade exactly once.
        transition.InstantCover();
        Assert.AreEqual(1, firstInvokeCount);
        Assert.AreEqual(ScreenTransition.FadeResult.Superseded, firstResult);
        Assert.IsTrue(transition.IsBlockingRaycasts);

        // FadeIn from covered (alpha = 1 -> 0) must keep raycasts blocked while fading until alpha <= 0.001f.
        int secondToken = transition.FadeIn(0.4f, (_, _) => { });
        Assert.AreNotEqual(firstToken, secondToken);
        Assert.IsTrue(transition.IsFading);
        Assert.IsTrue(transition.IsBlockingRaycasts, "FadeIn must still block raycasts until alpha <= 0.001f.");

        transition.InstantCover();
        Assert.IsTrue(transition.IsCovering);
        Assert.IsTrue(transition.IsBlockingRaycasts);

        // SuppressNextAutoReveal leaves the curtain opaque on scene load and resets once consumed.
        ScreenTransition.SuppressNextAutoReveal = true;
        MethodInfo handleSceneLoaded = typeof(ScreenTransition).GetMethod(
            "HandleSceneLoaded",
            BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(handleSceneLoaded);
        handleSceneLoaded.Invoke(transition, new object[] { default(Scene), LoadSceneMode.Single });
        Assert.IsFalse(ScreenTransition.SuppressNextAutoReveal);
        Assert.IsTrue(transition.IsCovering);

        transition.InstantReveal();
        Assert.AreEqual(0f, transition.CurrentAlpha, 0.0001f);
        Assert.IsFalse(transition.IsBlockingRaycasts, "Raycasts unblock only after reveal completes at alpha == 0.");

        // Destruction while an active fade is in flight fires FadeResult.Destroyed.
        ScreenTransition.FadeResult? destroyResult = null;
        transition.FadeOut(0.5f, (_, res) => destroyResult = res);
        InvokeLifecycleIfPresent(transition, "OnDestroy");
        Assert.AreEqual(ScreenTransition.FadeResult.Destroyed, destroyResult);
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-01 / TEST-15A..15E: SceneLoader 9-State FSM
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void SceneLoader_15A_InvalidSceneRejectsBeforeCreatingOperations_AndClearsLaunch()
    {
        var backend = new FakeSceneLoadBackend();
        SceneLoader.SetBackendForTesting(backend);

        LevelData validLevel = CreateValidLevelData("lvl_15a");
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(validLevel));

        SceneTransitionFailureReason failure = SceneTransitionFailureReason.None;
        LogAssert.Expect(LogType.Error, new Regex("Invalid or unbuilt destination scene"));

        bool started = SceneLoader.TransitionTo(
            "NonExistentScene",
            useLoadingScene: false,
            fadeDuration: 0.3f,
            onFailed: r => failure = r);

        Assert.IsFalse(started);
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);
        Assert.AreEqual(SceneTransitionFailureReason.InvalidScene, failure);
        Assert.AreEqual(0, backend.StartedLoads.Count);
        Assert.IsFalse(GameplaySessionContext.HasPendingLaunch);
    }

    [Test]
    public void SceneLoader_15B_SupersededFadeOutCoversImmediatelyAndContinuesToLoad()
    {
        var backend = new FakeSceneLoadBackend();
        SceneLoader.SetBackendForTesting(backend);

        bool arrived = false;
        Assert.IsTrue(SceneLoader.TransitionTo(
            SceneNames.Gameplay,
            useLoadingScene: false,
            fadeDuration: 0.3f,
            suppressAutoRevealOnArrival: true,
            onArrived: () => arrived = true));

        Assert.AreEqual(SceneTransitionState.FadingOut, SceneLoader.State);
        Assert.IsTrue(ScreenTransition.Instance != null && ScreenTransition.Instance.IsBlockingRaycasts);
        TrackAsset(ScreenTransition.Instance.gameObject);

        // Supersede the active FadeOut mid-tween with a competing InstantReveal().
        ScreenTransition.Instance.InstantReveal();

        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);
        Assert.IsTrue(ScreenTransition.Instance.IsCovering, "Superseded FadeOut must snap InstantCover before load starts.");
        Assert.AreEqual(1, backend.StartedLoads.Count);
        Assert.AreEqual(SceneNames.Gameplay, backend.StartedLoads[0].SceneName);

        backend.StartedLoads[0].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Gameplay);

        Assert.IsTrue(arrived);
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);
        Assert.IsTrue(ScreenTransition.Instance.IsCovering, "suppressAutoRevealOnArrival=true preserves opaque curtain.");
    }

    [Test]
    public void SceneLoader_15C_DestinationTimeout_PreservesTrackedOp_AndBlocksSecondTransition()
    {
        var backend = new FakeSceneLoadBackend { RealtimeSinceStartup = 10f };
        SceneLoader.SetBackendForTesting(backend);

        SceneTransitionFailureReason failure = SceneTransitionFailureReason.None;
        Assert.IsTrue(SceneLoader.TransitionTo(
            SceneNames.Gameplay,
            useLoadingScene: false,
            fadeDuration: 0f,
            onFailed: r => failure = r));

        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);
        FakeSceneLoadOperation destOp = backend.StartedLoads[0].Op;
        destOp.Progress = 0.89f;
        destOp.AllowSceneActivation = false;

        // Before 15.0s elapsed: remains LoadingDestination.
        backend.RealtimeSinceStartup = 24.5f;
        SceneLoader.TickForTesting();
        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);

        // At >= 15.0s elapsed: enters TimedOutDestinationPendingCompletion without cancelling operation.
        backend.RealtimeSinceStartup = 25.1f;
        LogAssert.Expect(LogType.Error, new Regex("cannot be cancelled and remains tracked"));
        SceneLoader.TickForTesting();

        Assert.AreEqual(SceneTransitionState.TimedOutDestinationPendingCompletion, SceneLoader.State);
        Assert.AreEqual(SceneTransitionFailureReason.WatchdogTimeoutDestinationStillPending, failure);
        Assert.IsTrue(SceneLoader.HasUnresolvedOperation);
        Assert.AreSame(destOp, SceneLoader.TrackedOperation);
        Assert.IsTrue(SceneLoader.IsDestinationActivationForced);
        Assert.IsTrue(destOp.AllowSceneActivation);

        // Competing TransitionTo must be rejected with BlockedByUnresolvedOperation while old op is unresolved.
        SceneTransitionFailureReason competingFailure = SceneTransitionFailureReason.None;
        LogAssert.Expect(LogType.Warning, new Regex("Rejected TransitionTo"));
        Assert.IsFalse(SceneLoader.TransitionTo(
            SceneNames.MainMenu,
            useLoadingScene: false,
            fadeDuration: 0f,
            onFailed: r => competingFailure = r));

        Assert.AreEqual(SceneTransitionFailureReason.BlockedByUnresolvedOperation, competingFailure);
        Assert.AreEqual(1, backend.StartedLoads.Count, "Blocked transition must never start a second LoadSceneAsync.");
    }

    [Test]
    public void SceneLoader_15D_UnabortedAndAbortedDestinationLateArrival_RedirectAndClearSuppression()
    {
        var backend = new FakeSceneLoadBackend { RealtimeSinceStartup = 0f };
        SceneLoader.SetBackendForTesting(backend);

        // 1. Unaborted branch: late arrival completes normally and normalizes timeScale.
        LevelData lvl = CreateValidLevelData("lvl_15d");
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(lvl));
        Time.timeScale = 0f;

        bool unabortedArrived = false;
        Assert.IsTrue(SceneLoader.TransitionTo(
            SceneNames.Gameplay,
            useLoadingScene: false,
            fadeDuration: 0f,
            onArrived: () => unabortedArrived = true));

        backend.RealtimeSinceStartup = 15.5f;
        LogAssert.Expect(LogType.Error, new Regex("cannot be cancelled and remains tracked"));
        SceneLoader.TickForTesting();
        Assert.AreEqual(SceneTransitionState.TimedOutDestinationPendingCompletion, SceneLoader.State);
        Assert.IsTrue(GameplaySessionContext.HasPendingLaunch);

        backend.StartedLoads[0].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Gameplay);

        Assert.IsTrue(unabortedArrived);
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);
        Assert.AreEqual(1f, Time.timeScale, 0.0001f);
        Assert.IsFalse(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out _));

        // 2. Aborted branch: RequestAbortTimedOutTransition suppresses startup and redirects Arriving -> MainMenu.
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(lvl));
        Assert.IsTrue(SceneLoader.TransitionTo(SceneNames.Gameplay, useLoadingScene: false, fadeDuration: 0f));

        backend.RealtimeSinceStartup = 31.0f;
        LogAssert.Expect(LogType.Error, new Regex("cannot be cancelled and remains tracked"));
        SceneLoader.TickForTesting();
        Assert.AreEqual(SceneTransitionState.TimedOutDestinationPendingCompletion, SceneLoader.State);

        Assert.IsTrue(SceneLoader.RequestAbortTimedOutTransition(SceneNames.MainMenu));
        Assert.IsTrue(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);
        Assert.IsFalse(GameplaySessionContext.HasPendingLaunch);

        backend.StartedLoads[1].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Gameplay);

        if (ScreenTransition.Instance != null)
            TrackAsset(ScreenTransition.Instance.gameObject);

        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);
        Assert.AreEqual(SceneNames.MainMenu, SceneLoader.ActiveDestinationScene);
        Assert.IsTrue(GameplaySessionContext.IsStartupSuppressedByAbortedTransition, "Must stay suppressed throughout aborted Gameplay frame.");
        Assert.IsTrue(ScreenTransition.Instance != null && ScreenTransition.Instance.IsCovering);
        Assert.AreEqual(3, backend.StartedLoads.Count);
        Assert.AreEqual(SceneNames.MainMenu, backend.StartedLoads[2].SceneName);

        // Redirect completes into MainMenu -> clears suppression and enters Revealing/Idle.
        backend.StartedLoads[2].Op.IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.MainMenu);

        Assert.IsFalse(GameplaySessionContext.IsStartupSuppressedByAbortedTransition, "Arriving at MainMenu resets startup suppression.");
        Assert.IsTrue(SceneLoader.State == SceneTransitionState.Revealing || SceneLoader.State == SceneTransitionState.Idle);

        if (ScreenTransition.Instance != null && ScreenTransition.Instance.IsFading)
            ScreenTransition.Instance.InstantReveal();

        // Subsequent normal Gameplay launch works cleanly.
        Assert.IsTrue(GameplaySessionContext.TrySetCampaignLevel(lvl));
        Assert.IsTrue(GameplaySessionContext.TryConsumeLaunchRequest(out _));
    }

    [Test]
    public void SceneLoader_15E_IntermediateTimeout_ContinuesToLoadingDestination_WithIndependentWatchdog2()
    {
        var backend = new FakeSceneLoadBackend { RealtimeSinceStartup = 0f };
        SceneLoader.SetBackendForTesting(backend);

        SceneTransitionFailureReason failure = SceneTransitionFailureReason.None;
        Assert.IsTrue(SceneLoader.TransitionTo(
            SceneNames.Gameplay,
            useLoadingScene: true,
            fadeDuration: 0f,
            onFailed: r => failure = r));

        int genId = SceneLoader.TransitionGenerationId;
        Assert.AreEqual(SceneTransitionState.LoadingIntermediate, SceneLoader.State);
        Assert.AreEqual(1, SceneLoader.OperationStepIndex);
        Assert.AreEqual(SceneNames.Loading, SceneLoader.CurrentOperationTarget);

        // Stall Step 1 (Loading) past 15.0s -> TimedOutIntermediatePendingCompletion.
        backend.RealtimeSinceStartup = 15.2f;
        LogAssert.Expect(LogType.Error, new Regex("Intermediate load watchdog timed out"));
        SceneLoader.TickForTesting();

        Assert.AreEqual(SceneTransitionState.TimedOutIntermediatePendingCompletion, SceneLoader.State);
        Assert.AreEqual(SceneTransitionFailureReason.WatchdogTimeoutIntermediateStillPending, failure);

        // Concurrent transition rejected while Loading Op #1 is still unresolved.
        LogAssert.Expect(LogType.Warning, new Regex("Rejected TransitionTo"));
        Assert.IsFalse(SceneLoader.TransitionTo(SceneNames.MainMenu, useLoadingScene: false, fadeDuration: 0f));

        // Step 1 finishes late at t = 18.0s -> must continue into LoadingDestination (NEVER Arriving).
        backend.RealtimeSinceStartup = 18.0f;
        backend.StartedLoads[0].Op.IsDone = true;
        LogAssert.Expect(LogType.Warning, new Regex("Reconciled late Loading completion"));
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Loading);

        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);
        Assert.AreEqual(genId, SceneLoader.TransitionGenerationId);
        Assert.AreEqual(2, SceneLoader.OperationStepIndex);
        Assert.AreEqual(SceneNames.Gameplay, SceneLoader.ActiveDestinationScene);

        Assert.IsTrue(SceneLoader.BeginIntermediateDestinationLoad(out ISceneLoadOperation op2));
        Assert.IsNotNull(op2);
        Assert.AreSame(op2, SceneLoader.TrackedOperation);

        // Fresh 15.0s Watchdog #2 measured from t = 18.0s: at t = 26.0s (8s elapsed, total 26s) NO false timeout!
        backend.RealtimeSinceStartup = 26.0f;
        SceneLoader.TickForTesting();
        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);

        // At t = 33.1s (15.1s on Step 2), independent Watchdog #2 fires cleanly.
        backend.RealtimeSinceStartup = 33.1f;
        LogAssert.Expect(LogType.Error, new Regex("Destination load watchdog timed out"));
        SceneLoader.TickForTesting();
        Assert.AreEqual(SceneTransitionState.TimedOutDestinationPendingCompletion, SceneLoader.State);

        // Complete Step 2 and verify return to Idle.
        ((FakeSceneLoadOperation)op2).IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Gameplay);
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);

        // Second sub-check: abort latched during TimedOutIntermediatePendingCompletion redirects Step 2 to MainMenu.
        backend.RealtimeSinceStartup = 50.0f;
        Assert.IsTrue(SceneLoader.TransitionTo(SceneNames.Gameplay, useLoadingScene: true, fadeDuration: 0f));
        backend.RealtimeSinceStartup = 65.5f;
        LogAssert.Expect(LogType.Error, new Regex("Intermediate load watchdog timed out"));
        SceneLoader.TickForTesting();
        Assert.IsTrue(SceneLoader.RequestAbortTimedOutTransition(SceneNames.MainMenu));

        backend.RealtimeSinceStartup = 67.0f;
        backend.StartedLoads[backend.StartedLoads.Count - 1].Op.IsDone = true;
        LogAssert.Expect(LogType.Warning, new Regex("Reconciled late Loading completion"));
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.Loading);

        Assert.AreEqual(SceneTransitionState.LoadingDestination, SceneLoader.State);
        Assert.AreEqual(SceneNames.MainMenu, SceneLoader.ActiveDestinationScene);
        Assert.IsTrue(SceneLoader.BeginIntermediateDestinationLoad(out ISceneLoadOperation redirectedOp));
        Assert.AreEqual(SceneNames.MainMenu, backend.StartedLoads[backend.StartedLoads.Count - 1].SceneName);
        ((FakeSceneLoadOperation)redirectedOp).IsDone = true;
        SceneLoader.SimulateSceneLoadedForTesting(SceneNames.MainMenu);
        Assert.AreEqual(SceneTransitionState.Idle, SceneLoader.State);
        Assert.IsFalse(GameplaySessionContext.IsStartupSuppressedByAbortedTransition);
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-03: Shared PowerUpData Catalog Without PowerUpController.Instance
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Task03_PowerupPanelUI_And_CoinUI_ResolveAllSixSkills_WithoutPowerUpControllerInstance()
    {
        Assert.IsNull(PowerUpController.Instance);

        string[] allSixIds =
        {
            PowerUpIds.Breaker,
            PowerUpIds.Freeze,
            PowerUpIds.Teleport,
            PowerUpIds.Shield,
            PowerUpIds.Magnet,
            PowerUpIds.Echo
        };

        var expectedById = new Dictionary<string, PowerUpData>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in allSixIds)
        {
            PowerUpData resolved = PowerUpController.ResolveCatalogPowerUpData(id);
            Assert.IsNotNull(resolved, $"Expected shared catalog to resolve '{id}' without PowerUpController.Instance.");
            Assert.IsFalse(string.IsNullOrEmpty(resolved.DisplayName), $"Expected DisplayName for '{id}'.");
            expectedById[id] = resolved;
        }

        // Verify PowerupPanelUI resolves metadata cleanly when powerUpAssets == null.
        GameObject panelGo = CreateTestGameObject("PowerupPanel_MainMenuTest");
        panelGo.AddComponent<RectTransform>();
        PowerupPanelUI panel = panelGo.AddComponent<PowerupPanelUI>();
        MethodInfo findMethod = typeof(PowerupPanelUI).GetMethod("FindPowerUpData", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(findMethod);

        foreach (string id in allSixIds)
        {
            var data = findMethod.Invoke(panel, new object[] { id }) as PowerUpData;
            Assert.AreSame(expectedById[id], data, $"PowerupPanelUI failed to resolve '{id}' from shared catalog.");
        }

        // Verify CoinUI resolves visuals cleanly when powerUpAssets == null.
        GameObject coinGo = CreateTestGameObject("CoinUI_MainMenuTest");
        coinGo.AddComponent<RectTransform>();
        CoinUI coinUi = coinGo.AddComponent<CoinUI>();
        MethodInfo visualsMethod = typeof(CoinUI).GetMethod("ResolvePowerUpVisuals", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(visualsMethod);

        foreach (string id in allSixIds)
        {
            object[] args = { id, null, null };
            visualsMethod.Invoke(coinUi, args);
            Assert.AreEqual(expectedById[id].DisplayName, args[1] as string);
            Assert.AreSame(expectedById[id].Icon, args[2] as Sprite);
        }
    }

    // ─────────────────────────────────────────────────────────────
    //  TASK-04: SubsystemRegistration Resets & MusicManager Adoption
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Task04_SubsystemRegistrationResets_ClearStatics_AndMusicManagerAdoptsMissingRefs()
    {
        // Pollute static state/flags across the Task-04 services and confirm ResetStaticState clears them cleanly.
        AdPolicyCoordinator.SuppressNextResultTransitionInterstitial = true;
        GoogleMobileAdsController.AnyFullScreenAdShowing = true;

        int rewardEvents = 0;
        RewardService.OnTransactionExecuted += (_, _) => rewardEvents++;
        int economyEvents = 0;
        CampaignEconomyService.OnLevelEconomySettled += _ => economyEvents++;
        int missionEvents = 0;
        MissionService.OnMissionProgressChanged += () => missionEvents++;
        int achEvents = 0;
        AchievementService.OnAchievementProgressChanged += () => achEvents++;
        int evtEvents = 0;
        EventService.OnEventStateChanged += () => evtEvents++;

        AdPolicyCoordinator.ResetStaticState();
        GoogleMobileAdsController.ResetStaticState();
        RewardService.ResetStaticState();
        CampaignEconomyService.ResetStaticState();
        MissionService.ResetStaticState();
        AchievementService.ResetStaticState();
        EventService.ResetStaticState();
        ObjectPoolManager.ResetStaticState();
        MusicManager.ResetStaticState();

        Assert.IsFalse(AdPolicyCoordinator.SuppressNextResultTransitionInterstitial);
        Assert.IsFalse(GoogleMobileAdsController.AnyFullScreenAdShowing);
        Assert.IsFalse(GoogleMobileAdsController.IsInitialized);
        Assert.IsNull(ObjectPoolManager.Instance);
        Assert.AreEqual(0, ObjectPoolManager.ObjectPools.Count);

        // Test MusicManager.AdoptMissingReferencesFrom when duplicate carries missing entries.
        GameObject liveGo = CreateTestGameObject("MusicLive");
        MusicManager live = liveGo.AddComponent<MusicManager>();
        AudioSource liveMusicSource = liveGo.AddComponent<AudioSource>();
        SetPrivateField(live, "musicSource", liveMusicSource);
        SetPrivateField(live, "sceneMusicEntries", new[]
        {
            new SceneMusicEntry { sceneName = SceneNames.MainMenu, musicClip = null, fadeDuration = 0.5f }
        });

        GameObject donorGo = CreateTestGameObject("MusicDonor");
        MusicManager donor = donorGo.AddComponent<MusicManager>();
        AudioClip bootstrapClip = TrackAsset(AudioClip.Create("BootstrapTest", 64, 1, 8000, false));
        AudioClip menuClip = TrackAsset(AudioClip.Create("MenuTest", 64, 1, 8000, false));
        SetPrivateField(donor, "sceneMusicEntries", new[]
        {
            new SceneMusicEntry { sceneName = SceneNames.Bootstrap, musicClip = bootstrapClip, fadeDuration = 0.4f },
            new SceneMusicEntry { sceneName = SceneNames.MainMenu, musicClip = menuClip, fadeDuration = 0.5f }
        });

        live.AdoptMissingReferencesFrom(donor);

        var adoptedEntries = typeof(MusicManager)
            .GetField("sceneMusicEntries", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(live) as SceneMusicEntry[];

        Assert.IsNotNull(adoptedEntries);
        Assert.AreEqual(2, adoptedEntries.Length);
        Assert.AreSame(menuClip, adoptedEntries[0].musicClip, "Existing entry with missing clip should adopt donor clip.");
        Assert.AreEqual(SceneNames.Bootstrap, adoptedEntries[1].sceneName);
        Assert.AreSame(bootstrapClip, adoptedEntries[1].musicClip);

        // Verify unused callback counters remain 0 after reset.
        Assert.AreEqual(0, rewardEvents + economyEvents + missionEvents + achEvents + evtEvents);
    }

    private static void SetPrivateField(object target, string fieldName, object value)
    {
        FieldInfo field = target.GetType().GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        Assert.IsNotNull(field, $"Expected field '{fieldName}' on {target.GetType().Name}");
        field.SetValue(target, value);
    }
}
