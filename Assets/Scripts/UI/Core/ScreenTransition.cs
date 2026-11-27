using System;
using DG.Tweening;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class ScreenTransition : MonoBehaviour
{
    public enum FadeResult
    {
        Completed = 0,
        Superseded = 1,
        Destroyed = 2
    }

    public static ScreenTransition Instance { get; private set; }

    /// <summary>
    /// One-shot opt-out flag telling <see cref="HandleSceneLoaded"/> to leave the curtain
    /// opaque across scene load so another coordinator (e.g. CutsceneManager) owns the reveal.
    /// </summary>
    public static bool SuppressNextAutoReveal { get; set; }

    [Header("Visuals")]
    [SerializeField] private Color fadeColor = Color.black;
    [SerializeField] private int sortingOrder = 30000;

    [Header("Timing")]
    [SerializeField, Min(0f)] private float defaultFadeDuration = 0.4f;
    [Tooltip("Automatically reveal after every scene load so a cover can " +
             "never survive the sequence that created it.")]
    [SerializeField] private bool autoRevealOnSceneLoad = true;

    private static int nextFadeToken;

    private CanvasGroup canvasGroup;
    private Tween activeFade;
    private Action onFadeComplete;
    private Action<int, FadeResult> onTokenFinished;
    private int activeFadeToken;
    private bool isFadeInProgress;
    private bool initialized;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        Instance = null;
        SuppressNextAutoReveal = false;
        nextFadeToken = 0;
    }

    public float CurrentAlpha => canvasGroup != null ? canvasGroup.alpha : 0f;
    public bool IsBlockingRaycasts => canvasGroup != null && canvasGroup.blocksRaycasts;
    public int ActiveFadeToken => activeFadeToken;

    /// <summary>True while the screen is fully covered.</summary>
    public bool IsCovering => canvasGroup != null && canvasGroup.alpha >= 0.999f;

    /// <summary>True while a fade is animating.</summary>
    public bool IsFading => isFadeInProgress && activeFade != null && activeFade.IsActive();

    /// <summary>Existing instance, or lazily creates the overlay. Never null.</summary>
    public static ScreenTransition GetOrCreate()
    {
        if (Instance != null) return Instance;
        ScreenTransition created = new GameObject(nameof(ScreenTransition)).AddComponent<ScreenTransition>();
        if (created != null && !created.initialized)
            created.InitializeSingletonAndOverlay();
        return Instance != null ? Instance : created;
    }

    private void Awake()
    {
        InitializeSingletonAndOverlay();
    }

    private void InitializeSingletonAndOverlay()
    {
        if (initialized && ReferenceEquals(Instance, this))
            return;

        if (Instance != null && Instance != this)
        {
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
            return;
        }

        Instance = this;
        initialized = true;
        if (Application.isPlaying)
            DontDestroyOnLoad(gameObject);

        BuildOverlay();
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        NotifyAndKillPendingFade(FadeResult.Destroyed);
        if (canvasGroup != null)
            canvasGroup.DOKill();
        if (Instance == this)
            Instance = null;
    }

    private void BuildOverlay()
    {
        Canvas canvas = GetComponent<Canvas>();
        if (canvas == null)
            canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        Image image = GetComponent<Image>();
        if (image == null)
            image = gameObject.AddComponent<Image>();
        image.color = fadeColor;
        image.raycastTarget = true; // blocks UI input while covered or fading

        if (transform is RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (SuppressNextAutoReveal)
        {
            SuppressNextAutoReveal = false;
            return;
        }

        if (SceneLoader.OwnsScreenTransitionReveal)
            return;

        if (autoRevealOnSceneLoad && canvasGroup != null && canvasGroup.alpha > 0.001f)
            FadeIn(defaultFadeDuration);
    }

    /// <summary>Animate to fully covered. Blocks raycasts for the duration.</summary>
    public void FadeOut(float duration = -1f, Action onComplete = null)
    {
        FadeTo(1f, duration < 0f ? defaultFadeDuration : duration, onComplete, null);
    }

    /// <summary>Animate to fully covered with a monotonic token callback fired on completion, supersession, or destruction.</summary>
    public int FadeOut(float duration, Action<int, FadeResult> onFinished)
    {
        return FadeTo(1f, duration < 0f ? defaultFadeDuration : duration, null, onFinished);
    }

    /// <summary>Animate back to transparent. Keeps raycasts blocked until alpha reaches zero.</summary>
    public void FadeIn(float duration = -1f, Action onComplete = null)
    {
        FadeTo(0f, duration < 0f ? defaultFadeDuration : duration, onComplete, null);
    }

    /// <summary>Animate back to transparent with a monotonic token callback fired on completion, supersession, or destruction.</summary>
    public int FadeIn(float duration, Action<int, FadeResult> onFinished)
    {
        return FadeTo(0f, duration < 0f ? defaultFadeDuration : duration, null, onFinished);
    }

    /// <summary>Snap to fully covered without animating.</summary>
    public void InstantCover()
    {
        ApplyFinalState(1f, out _, out Action<int, FadeResult> supersededCb, out int supersededToken);
        if (supersededToken != 0)
            supersededCb?.Invoke(supersededToken, FadeResult.Superseded);
    }

    /// <summary>Snap to fully transparent without animating.</summary>
    public void InstantReveal()
    {
        ApplyFinalState(0f, out _, out Action<int, FadeResult> supersededCb, out int supersededToken);
        if (supersededToken != 0)
            supersededCb?.Invoke(supersededToken, FadeResult.Superseded);
    }

    private int FadeTo(float target, float duration, Action onComplete, Action<int, FadeResult> onFinished)
    {
        if (canvasGroup == null)
            BuildOverlay();

        // Capture any in-flight fade before configuring the new fade, then notify its token after our state transition.
        CaptureAndKillPendingFade(out int supersededToken, out Action<int, FadeResult> supersededCb);

        int token = ++nextFadeToken;
        if (token == 0)
            token = ++nextFadeToken;

        activeFadeToken = token;
        isFadeInProgress = true;
        onFadeComplete = onComplete;
        onTokenFinished = onFinished;

        // Keep raycasts blocked continuously whenever the curtain is visible OR actively animating (including FadeIn).
        bool animating = duration > 0f && !Mathf.Approximately(canvasGroup.alpha, target);
        bool blocking = animating || canvasGroup.alpha > 0.001f || target > 0.001f;
        canvasGroup.blocksRaycasts = blocking;
        canvasGroup.interactable = blocking;

        if (duration <= 0f)
        {
            CompleteFade(target, token);
            if (supersededToken != 0)
                supersededCb?.Invoke(supersededToken, FadeResult.Superseded);
            return token;
        }

        canvasGroup.DOKill();
        activeFade = canvasGroup.DOFade(target, duration)
            .SetUpdate(true)
            .SetEase(Ease.InOutQuad)
            .SetLink(gameObject)
            .OnComplete(() => CompleteFade(target, token))
            .OnKill(() => HandleTweenKilled(token));

        if (supersededToken != 0)
            supersededCb?.Invoke(supersededToken, FadeResult.Superseded);

        return token;
    }

    private void CompleteFade(float target, int token)
    {
        if (!isFadeInProgress || activeFadeToken != token)
            return;

        ApplyFinalState(target, out Action legacyCb, out Action<int, FadeResult> tokenCb, out int completedToken);
        legacyCb?.Invoke();
        tokenCb?.Invoke(completedToken, FadeResult.Completed);
    }

    private void HandleTweenKilled(int token)
    {
        if (!isFadeInProgress || activeFadeToken != token)
            return;

        Action<int, FadeResult> tokenCb = onTokenFinished;
        onFadeComplete = null;
        onTokenFinished = null;
        isFadeInProgress = false;
        activeFadeToken = 0;
        activeFade = null;

        UpdateRaycastBlockingFromAlpha();
        tokenCb?.Invoke(token, FadeResult.Superseded);
    }

    private void CaptureAndKillPendingFade(out int token, out Action<int, FadeResult> tokenCb)
    {
        Tween tweenToKill = activeFade;
        bool wasInProgress = isFadeInProgress;
        token = wasInProgress ? activeFadeToken : 0;
        tokenCb = wasInProgress ? onTokenFinished : null;

        activeFade = null;
        onFadeComplete = null;
        onTokenFinished = null;
        isFadeInProgress = false;
        activeFadeToken = 0;

        if (tweenToKill != null && tweenToKill.IsActive())
            tweenToKill.Kill(false);

        UpdateRaycastBlockingFromAlpha();
    }

    private void NotifyAndKillPendingFade(FadeResult result)
    {
        CaptureAndKillPendingFade(out int token, out Action<int, FadeResult> tokenCb);
        if (token != 0)
            tokenCb?.Invoke(token, result);
    }

    private void ApplyFinalState(
        float target,
        out Action legacyCb,
        out Action<int, FadeResult> tokenCb,
        out int prevToken)
    {
        Tween tweenToKill = activeFade;
        legacyCb = onFadeComplete;
        tokenCb = onTokenFinished;
        prevToken = isFadeInProgress ? activeFadeToken : 0;

        activeFade = null;
        onFadeComplete = null;
        onTokenFinished = null;
        isFadeInProgress = false;
        activeFadeToken = 0;

        if (tweenToKill != null && tweenToKill.IsActive())
            tweenToKill.Kill(false);

        if (canvasGroup != null)
        {
            canvasGroup.alpha = Mathf.Clamp01(target);
            bool blocking = canvasGroup.alpha > 0.001f;
            canvasGroup.blocksRaycasts = blocking;
            canvasGroup.interactable = blocking;
        }
    }

    private void UpdateRaycastBlockingFromAlpha()
    {
        if (canvasGroup == null)
            return;

        bool blocking = canvasGroup.alpha > 0.001f;
        canvasGroup.blocksRaycasts = blocking;
        canvasGroup.interactable = blocking;
    }
}
