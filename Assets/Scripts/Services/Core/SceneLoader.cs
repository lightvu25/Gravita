using System;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneNames
{
    public const string Loading = "Loading";
    public const string Bootstrap = "Bootstrap";
    public const string MainMenu = "MainMenu";
    public const string Gameplay = "Gameplay";
}

public enum SceneTransitionState
{
    Idle = 0,
    Validating = 1,
    FadingOut = 2,
    LoadingIntermediate = 3,
    TimedOutIntermediatePendingCompletion = 4,
    LoadingDestination = 5,
    TimedOutDestinationPendingCompletion = 6,
    Arriving = 7,
    Revealing = 8
}

public enum SceneTransitionFailureReason
{
    None = 0,
    InvalidScene = 1,
    AlreadyTransitioning = 2,
    BlockedByUnresolvedOperation = 3,
    LoadOperationCreationFailed = 4,
    WatchdogTimeoutIntermediateStillPending = 5,
    WatchdogTimeoutDestinationStillPending = 6
}

public interface ISceneLoadOperation
{
    bool IsDone { get; }
    float Progress { get; }
    bool AllowSceneActivation { get; set; }
    AsyncOperation NativeOperation { get; }
}

public interface ISceneLoadBackend
{
    float RealtimeSinceStartup { get; }
    bool CanStreamedLevelBeLoaded(string sceneName);
    ISceneLoadOperation LoadSceneAsync(string sceneName, LoadSceneMode mode = LoadSceneMode.Single);
}

/// <summary>
/// Centralized 9-state scene transition FSM with pre-flight validation,
/// independent per-hop non-cancellable AsyncOperation watchdogs, and
/// aborted late-arrival startup suppression.
/// </summary>
public static class SceneLoader
{
    public const string LoadingSceneName = SceneNames.Loading;
    public const string BootstrapSceneName = SceneNames.Bootstrap;
    public const float DefaultWatchdogTimeoutSeconds = 15f;

    private sealed class UnitySceneLoadOperation : ISceneLoadOperation
    {
        private readonly AsyncOperation operation;

        public UnitySceneLoadOperation(AsyncOperation op)
        {
            operation = op;
        }

        public bool IsDone => operation == null || operation.isDone;
        public float Progress => operation != null ? operation.progress : 1f;

        public bool AllowSceneActivation
        {
            get => operation == null || operation.allowSceneActivation;
            set
            {
                if (operation != null)
                    operation.allowSceneActivation = value;
            }
        }

        public AsyncOperation NativeOperation => operation;
    }

    private sealed class UnitySceneLoadBackend : ISceneLoadBackend
    {
        public float RealtimeSinceStartup => Time.realtimeSinceStartup;

        public bool CanStreamedLevelBeLoaded(string sceneName)
        {
            return Application.CanStreamedLevelBeLoaded(sceneName);
        }

        public ISceneLoadOperation LoadSceneAsync(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
        {
            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, mode);
            return op != null ? new UnitySceneLoadOperation(op) : null;
        }
    }

    private sealed class SceneLoaderRunner : MonoBehaviour
    {
        private void Update()
        {
            Tick();
        }

        private void OnDestroy()
        {
            if (runnerInstance == this)
                runnerInstance = null;
        }
    }

    private static readonly ISceneLoadBackend DefaultBackend = new UnitySceneLoadBackend();
    private static ISceneLoadBackend backend = DefaultBackend;

    private static SceneLoaderRunner runnerInstance;
    private static bool sceneLoadedHookRegistered;

    private static float operationStartedRealtime;
    private static bool isLateAbortLatched;
    private static string latchedRedirectScene = SceneNames.MainMenu;

    private static bool activeUseLoadingScene;
    private static float activeRevealDuration = 0.3f;
    private static bool activeSuppressAutoReveal;
    private static int activeFadeOutToken;
    private static int activeRevealToken;
    private static Action activeOnArrived;
    private static Action<SceneTransitionFailureReason> activeOnFailed;

    public static float WatchdogTimeoutSeconds { get; set; } = DefaultWatchdogTimeoutSeconds;
    public static SceneTransitionState State { get; private set; } = SceneTransitionState.Idle;
    public static bool IsTransitioning => State != SceneTransitionState.Idle;
    public static bool HasUnresolvedOperation => TrackedOperation != null && !TrackedOperation.IsDone;
    public static ISceneLoadOperation TrackedOperation { get; private set; }
    public static AsyncOperation TrackedAsyncOperation => TrackedOperation?.NativeOperation;
    public static int TransitionGenerationId { get; private set; }
    public static int OperationStepIndex { get; private set; }
    public static string CurrentOperationTarget { get; private set; } = string.Empty;
    public static string ActiveDestinationScene { get; private set; } = string.Empty;
    public static string TargetScene { get; private set; } = BootstrapSceneName;
    public static bool IsDestinationActivationForced { get; private set; }
    public static bool IsLateAbortLatched => isLateAbortLatched;
    public static bool OwnsScreenTransitionReveal => State != SceneTransitionState.Idle;
    public static bool HasCustomBackendForTesting => !ReferenceEquals(backend, DefaultBackend);
    public static bool CanPerformRuntimeSceneTransition => Application.isPlaying || HasCustomBackendForTesting;

    public static bool CanStreamScene(string sceneName) => IsSceneValidForTransition(sceneName);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        if (sceneLoadedHookRegistered)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            sceneLoadedHookRegistered = false;
        }

        backend = DefaultBackend;
        WatchdogTimeoutSeconds = DefaultWatchdogTimeoutSeconds;
        State = SceneTransitionState.Idle;
        TrackedOperation = null;
        TransitionGenerationId = 0;
        OperationStepIndex = 0;
        CurrentOperationTarget = string.Empty;
        ActiveDestinationScene = string.Empty;
        TargetScene = BootstrapSceneName;
        IsDestinationActivationForced = false;
        operationStartedRealtime = 0f;
        isLateAbortLatched = false;
        latchedRedirectScene = SceneNames.MainMenu;
        activeUseLoadingScene = false;
        activeRevealDuration = 0.3f;
        activeSuppressAutoReveal = false;
        activeFadeOutToken = 0;
        activeRevealToken = 0;
        activeOnArrived = null;
        activeOnFailed = null;
        runnerInstance = null;
    }

    public static void SetBackendForTesting(ISceneLoadBackend customBackend)
    {
        backend = customBackend ?? DefaultBackend;
    }

    public static void TickForTesting()
    {
        Tick();
    }

    public static void SimulateSceneLoadedForTesting(string sceneName, LoadSceneMode mode = LoadSceneMode.Single)
    {
        HandleSceneLoadedByName(sceneName, mode);
    }

    /// <summary>Legacy route helper kept compatible during multi-phase migration.</summary>
    public static void Load(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
        {
            Debug.LogError("[SceneLoader] Load called with an empty scene name.");
            return;
        }

        TransitionTo(sceneName, useLoadingScene: true, fadeDuration: 0f);
    }

    public static bool LoadAsync(
        string sceneName,
        bool useLoadingScene = false,
        float fadeDuration = 0.3f,
        bool suppressAutoRevealOnArrival = false,
        Action onArrived = null,
        Action<SceneTransitionFailureReason> onFailed = null)
    {
        return TransitionTo(
            sceneName,
            useLoadingScene,
            fadeDuration,
            suppressAutoRevealOnArrival,
            onArrived,
            onFailed);
    }

    public static bool TransitionTo(
        string sceneName,
        bool useLoadingScene = false,
        float fadeDuration = 0.3f,
        bool suppressAutoRevealOnArrival = false,
        Action onArrived = null,
        Action<SceneTransitionFailureReason> onFailed = null)
    {
        if (State != SceneTransitionState.Idle)
        {
            bool unresolved = HasUnresolvedOperation
                              || State == SceneTransitionState.LoadingIntermediate
                              || State == SceneTransitionState.TimedOutIntermediatePendingCompletion
                              || State == SceneTransitionState.LoadingDestination
                              || State == SceneTransitionState.TimedOutDestinationPendingCompletion;

            SceneTransitionFailureReason rejectReason = unresolved
                ? SceneTransitionFailureReason.BlockedByUnresolvedOperation
                : SceneTransitionFailureReason.AlreadyTransitioning;

            Debug.LogWarning($"[SceneLoader] Rejected TransitionTo('{sceneName}') while in state {State} (reason={rejectReason}, gen={TransitionGenerationId}, step={OperationStepIndex}).");
            onFailed?.Invoke(rejectReason);
            return false;
        }

        State = SceneTransitionState.Validating;

        if (!IsSceneValidForTransition(sceneName) || (useLoadingScene && !IsSceneValidForTransition(SceneNames.Loading)))
        {
            Debug.LogError($"[SceneLoader] Invalid or unbuilt destination scene '{sceneName}' (useLoadingScene={useLoadingScene}). Returning to Idle with 0 AsyncOperations.");
            State = SceneTransitionState.Idle;
            GameplaySessionContext.ClearLaunchRequest();
            onFailed?.Invoke(SceneTransitionFailureReason.InvalidScene);
            return false;
        }

        EnsureInfrastructure();

        TransitionGenerationId++;
        OperationStepIndex = 0;
        CurrentOperationTarget = string.Empty;
        ActiveDestinationScene = sceneName;
        TargetScene = sceneName;
        TrackedOperation = null;
        IsDestinationActivationForced = false;
        isLateAbortLatched = false;
        latchedRedirectScene = SceneNames.MainMenu;

        activeUseLoadingScene = useLoadingScene;
        activeRevealDuration = fadeDuration > 0f ? fadeDuration : 0.3f;
        activeSuppressAutoReveal = suppressAutoRevealOnArrival;
        activeFadeOutToken = 0;
        activeRevealToken = 0;
        activeOnArrived = onArrived;
        activeOnFailed = onFailed;

        GameInput.Instance?.SetInputsEnabled(false);

        if (fadeDuration > 0f)
        {
            State = SceneTransitionState.FadingOut;
            activeFadeOutToken = ScreenTransition.GetOrCreate().FadeOut(fadeDuration, OnFadeOutFinished);
            return true;
        }

        if (activeUseLoadingScene)
            StartIntermediateLoad();
        else
            StartDestinationLoad();

        return true;
    }

    public static bool BeginIntermediateDestinationLoad(out ISceneLoadOperation operation)
    {
        operation = null;
        EnsureInfrastructure();

        if (State == SceneTransitionState.Idle)
        {
            // Direct cold boot starting in Loading.unity (Build Index 0).
            TransitionGenerationId++;
            OperationStepIndex = 1;
            ActiveDestinationScene = string.IsNullOrWhiteSpace(TargetScene) ? BootstrapSceneName : TargetScene;
            isLateAbortLatched = false;
            latchedRedirectScene = SceneNames.MainMenu;
            activeRevealDuration = 0.3f;
            activeSuppressAutoReveal = false;
            State = SceneTransitionState.LoadingDestination;
        }
        else if (State != SceneTransitionState.LoadingDestination)
        {
            Debug.LogWarning($"[SceneLoader] BeginIntermediateDestinationLoad called in unexpected state {State}.");
            return false;
        }

        if (!IsSceneValidForTransition(ActiveDestinationScene))
        {
            if (!string.Equals(ActiveDestinationScene, SceneNames.MainMenu, StringComparison.Ordinal)
                && IsSceneValidForTransition(SceneNames.MainMenu))
            {
                Debug.LogError($"[SceneLoader] Target scene '{ActiveDestinationScene}' is invalid in LoadingScreen; falling back to '{SceneNames.MainMenu}'.");
                ActiveDestinationScene = SceneNames.MainMenu;
                TargetScene = SceneNames.MainMenu;
                GameplaySessionContext.ClearLaunchRequest();
            }
            else
            {
                Debug.LogError($"[SceneLoader] Target scene '{ActiveDestinationScene}' cannot be loaded from LoadingScreen.");
                FailOperationCreationAndReset();
                return false;
            }
        }

        CurrentOperationTarget = ActiveDestinationScene;
        IsDestinationActivationForced = false;
        operationStartedRealtime = backend.RealtimeSinceStartup;

        operation = backend.LoadSceneAsync(ActiveDestinationScene, LoadSceneMode.Single);
        if (operation == null)
        {
            Debug.LogError($"[SceneLoader] LoadSceneAsync('{ActiveDestinationScene}') returned null in LoadingScreen.");
            FailOperationCreationAndReset();
            return false;
        }

        TrackedOperation = operation;
        return true;
    }

    public static bool RequestAbortTimedOutTransition(string redirectSceneName = SceneNames.MainMenu)
    {
        if (State != SceneTransitionState.TimedOutIntermediatePendingCompletion
            && State != SceneTransitionState.TimedOutDestinationPendingCompletion)
        {
            return false;
        }

        isLateAbortLatched = true;
        latchedRedirectScene = string.IsNullOrWhiteSpace(redirectSceneName)
            ? SceneNames.MainMenu
            : redirectSceneName;

        if (string.Equals(ActiveDestinationScene, SceneNames.Gameplay, StringComparison.Ordinal))
        {
            GameplaySessionContext.SuppressGameplayStartupForAbortedTransition();
        }
        else
        {
            GameplaySessionContext.ClearLaunchRequest();
        }

        return true;
    }

    private static bool IsSceneValidForTransition(string sceneName)
    {
        return !string.IsNullOrWhiteSpace(sceneName) && backend.CanStreamedLevelBeLoaded(sceneName);
    }

    private static void EnsureInfrastructure()
    {
        if (!sceneLoadedHookRegistered)
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
            sceneLoadedHookRegistered = true;
        }

        if (Application.isPlaying && runnerInstance == null)
        {
            var host = new GameObject("[SceneLoaderRunner]");
            host.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(host);
            runnerInstance = host.AddComponent<SceneLoaderRunner>();
        }
    }

    private static void OnFadeOutFinished(int token, ScreenTransition.FadeResult result)
    {
        if (State != SceneTransitionState.FadingOut || token != activeFadeOutToken)
            return;

        activeFadeOutToken = 0;

        if (result != ScreenTransition.FadeResult.Completed)
            ScreenTransition.GetOrCreate().InstantCover();

        if (activeUseLoadingScene)
            StartIntermediateLoad();
        else
            StartDestinationLoad();
    }

    private static void StartIntermediateLoad()
    {
        State = SceneTransitionState.LoadingIntermediate;
        OperationStepIndex = 1;
        CurrentOperationTarget = SceneNames.Loading;
        IsDestinationActivationForced = false;
        operationStartedRealtime = backend.RealtimeSinceStartup;

        ISceneLoadOperation op = backend.LoadSceneAsync(SceneNames.Loading, LoadSceneMode.Single);
        if (op == null)
        {
            Debug.LogError($"[SceneLoader] LoadSceneAsync('{SceneNames.Loading}') returned null.");
            FailOperationCreationAndReset();
            return;
        }

        TrackedOperation = op;
    }

    private static void StartDestinationLoad()
    {
        State = SceneTransitionState.LoadingDestination;
        OperationStepIndex++;
        CurrentOperationTarget = ActiveDestinationScene;
        IsDestinationActivationForced = false;
        operationStartedRealtime = backend.RealtimeSinceStartup;

        if (!IsSceneValidForTransition(ActiveDestinationScene))
        {
            Debug.LogError($"[SceneLoader] Destination scene '{ActiveDestinationScene}' became invalid before LoadSceneAsync.");
            FailOperationCreationAndReset();
            return;
        }

        ISceneLoadOperation op = backend.LoadSceneAsync(ActiveDestinationScene, LoadSceneMode.Single);
        if (op == null)
        {
            Debug.LogError($"[SceneLoader] LoadSceneAsync('{ActiveDestinationScene}') returned null.");
            FailOperationCreationAndReset();
            return;
        }

        TrackedOperation = op;
    }

    private static void FailOperationCreationAndReset()
    {
        Action<SceneTransitionFailureReason> failedCb = activeOnFailed;
        activeOnFailed = null;
        activeOnArrived = null;

        TrackedOperation = null;
        IsDestinationActivationForced = false;
        CurrentOperationTarget = string.Empty;
        isLateAbortLatched = false;
        State = SceneTransitionState.Idle;

        Time.timeScale = 1f;
        ScreenTransition.Instance?.InstantReveal();
        GameInput.Instance?.SetInputsEnabled(true);
        GameplaySessionContext.ClearLaunchRequest();

        failedCb?.Invoke(SceneTransitionFailureReason.LoadOperationCreationFailed);
    }

    private static void Tick()
    {
        if (State != SceneTransitionState.LoadingIntermediate && State != SceneTransitionState.LoadingDestination)
            return;

        if (TrackedOperation == null || TrackedOperation.IsDone)
            return;

        float elapsed = backend.RealtimeSinceStartup - operationStartedRealtime;
        if (elapsed < WatchdogTimeoutSeconds)
            return;

        if (State == SceneTransitionState.LoadingIntermediate)
        {
            State = SceneTransitionState.TimedOutIntermediatePendingCompletion;
            TrackedOperation.AllowSceneActivation = true;

            Debug.LogError(
                $"[SceneLoader] Intermediate load watchdog timed out after {elapsed:F2}s " +
                $"(gen={TransitionGenerationId}, step={OperationStepIndex}, opTarget='{CurrentOperationTarget}', " +
                $"intendedDest='{ActiveDestinationScene}', progress={TrackedOperation.Progress:F2}). " +
                "Unity AsyncOperation cannot be cancelled and remains tracked until completion.");

            Time.timeScale = 1f;
            ScreenTransition.Instance?.InstantReveal();
            GameInput.Instance?.SetInputsEnabled(true);

            Action<SceneTransitionFailureReason> failedCb = activeOnFailed;
            activeOnFailed = null;
            failedCb?.Invoke(SceneTransitionFailureReason.WatchdogTimeoutIntermediateStillPending);
        }
        else if (State == SceneTransitionState.LoadingDestination)
        {
            State = SceneTransitionState.TimedOutDestinationPendingCompletion;
            IsDestinationActivationForced = true;
            TrackedOperation.AllowSceneActivation = true;

            Debug.LogError(
                $"[SceneLoader] Destination load watchdog timed out after {elapsed:F2}s " +
                $"(gen={TransitionGenerationId}, step={OperationStepIndex}, dest='{ActiveDestinationScene}', " +
                $"progress={TrackedOperation.Progress:F2}). " +
                "Unity AsyncOperation cannot be cancelled and remains tracked until completion.");

            Time.timeScale = 1f;
            ScreenTransition.Instance?.InstantReveal();
            GameInput.Instance?.SetInputsEnabled(true);

            Action<SceneTransitionFailureReason> failedCb = activeOnFailed;
            activeOnFailed = null;
            failedCb?.Invoke(SceneTransitionFailureReason.WatchdogTimeoutDestinationStillPending);
        }
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        HandleSceneLoadedByName(scene.name, mode);
    }

    private static void HandleSceneLoadedByName(string loadedSceneName, LoadSceneMode mode)
    {
        if (State == SceneTransitionState.LoadingIntermediate
            || State == SceneTransitionState.TimedOutIntermediatePendingCompletion)
        {
            if (!string.Equals(loadedSceneName, SceneNames.Loading, StringComparison.Ordinal))
                return;

            bool wasTimedOut = State == SceneTransitionState.TimedOutIntermediatePendingCompletion;
            TrackedOperation = null;
            IsDestinationActivationForced = false;
            GameInput.Instance?.SetInputsEnabled(false);

            if (isLateAbortLatched)
            {
                ActiveDestinationScene = latchedRedirectScene;
                TargetScene = ActiveDestinationScene;
                GameplaySessionContext.ClearLaunchRequest();
                isLateAbortLatched = false;
                activeSuppressAutoReveal = false;
            }

            if (wasTimedOut)
            {
                Debug.LogWarning(
                    $"[SceneLoader] Reconciled late Loading completion (gen={TransitionGenerationId}, step={OperationStepIndex}); " +
                    $"continuing into LoadingDestination('{ActiveDestinationScene}') with independent watchdog.");
            }

            // Transition explicitly into Step 2 LoadingDestination (never Arriving).
            State = SceneTransitionState.LoadingDestination;
            OperationStepIndex++;
            CurrentOperationTarget = ActiveDestinationScene;
            operationStartedRealtime = backend.RealtimeSinceStartup;
            return;
        }

        if (State != SceneTransitionState.LoadingDestination
            && State != SceneTransitionState.TimedOutDestinationPendingCompletion)
        {
            return;
        }

        if (!string.Equals(loadedSceneName, ActiveDestinationScene, StringComparison.Ordinal))
            return;

        State = SceneTransitionState.Arriving;
        TrackedOperation = null;
        IsDestinationActivationForced = false;
        activeOnFailed = null;

        if (isLateAbortLatched)
        {
            // Synchronous aborted late-arrival handling strictly before destination Start() runs.
            if (string.Equals(loadedSceneName, SceneNames.Gameplay, StringComparison.Ordinal))
            {
                GameplaySessionContext.SuppressGameplayStartupForAbortedTransition();
            }

            Time.timeScale = 1f;
            GameInput.Instance?.SetInputsEnabled(false);
            ScreenTransition.GetOrCreate().InstantCover();

            string redirectTarget = latchedRedirectScene;
            isLateAbortLatched = false;
            activeSuppressAutoReveal = false;
            activeOnArrived = null;

            ActiveDestinationScene = redirectTarget;
            TargetScene = redirectTarget;
            CurrentOperationTarget = redirectTarget;

            StartDestinationLoad();
            return;
        }

        if (string.Equals(loadedSceneName, SceneNames.MainMenu, StringComparison.Ordinal))
        {
            GameplaySessionContext.ClearStartupSuppression();
        }

        Time.timeScale = 1f;
        GameInput.Instance?.SetInputsEnabled(true);

        Action arrivedCb = activeOnArrived;
        activeOnArrived = null;

        bool suppressReveal = activeSuppressAutoReveal || ScreenTransition.SuppressNextAutoReveal;
        activeSuppressAutoReveal = false;
        ScreenTransition.SuppressNextAutoReveal = false;

        ScreenTransition curtain = ScreenTransition.Instance;
        if (suppressReveal || curtain == null || curtain.CurrentAlpha <= 0.001f)
        {
            State = SceneTransitionState.Idle;
            arrivedCb?.Invoke();
            return;
        }

        State = SceneTransitionState.Revealing;
        arrivedCb?.Invoke();
        activeRevealToken = curtain.FadeIn(activeRevealDuration, OnRevealFinished);
    }

    private static void OnRevealFinished(int token, ScreenTransition.FadeResult result)
    {
        if (State != SceneTransitionState.Revealing || token != activeRevealToken)
            return;

        activeRevealToken = 0;
        State = SceneTransitionState.Idle;
    }
}
