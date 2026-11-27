using System;
using System.Collections;
using GoogleMobileAds.Api;
using GoogleMobileAds.Samples;
using UnityEngine;

/// <summary>
/// AdMob-backed <see cref="IRewardedAdService"/>. Waits for the one-time SDK
/// initialization owned by <see cref="GoogleMobileAdsController"/>, keeps one
/// rewarded ad loaded, and maps the full-screen callbacks onto
/// <see cref="RewardedAdResult"/>.
///
/// A placement is only reported as Completed when the SDK's earned-reward
/// callback fires — reward fulfillment itself stays in AdRewardService.
/// </summary>
public class GoogleMobileAdsRewardedService : MonoBehaviour, IRewardedAdService, IPersistentManagedService
{
    public static GoogleMobileAdsRewardedService Instance { get; private set; }

    [Header("Ad Unit IDs")]
    [Tooltip("Android rewarded ad unit — Google's public test unit by default.")]
    [SerializeField] private string androidAdUnitId = "ca-app-pub-3940256099942544/5224354917";
#pragma warning disable CS0414 // field only referenced under UNITY_IOS
    [Tooltip("iOS rewarded ad unit — Google's public test unit by default.")]
    [SerializeField] private string iosAdUnitId = "ca-app-pub-3940256099942544/1712485313";
#pragma warning restore CS0414 // field only referenced under UNITY_IOS

    [Header("Reload")]
    [Tooltip("Seconds to wait before retrying after a failed load.")]
    [SerializeField, Min(1f)] private float loadRetryDelay = 10f;

    private string AdUnitId =>
#if UNITY_IOS
        iosAdUnitId;
#else
        androidAdUnitId;
#endif

    public bool IsInitialized { get; private set; }
    public bool IsSubscribed => isSubscribed;
    public int LoadAdCallCount { get; private set; }

    private RewardedAd rewardedAd;
    private bool isInitializing;
    private bool isSubscribed;
    private bool loading;
    private bool showing;
    private bool rewardEarned;
    private Action<RewardedAdResult> pendingCallback;
    private RewardedAdPlacement pendingPlacement;
    private Coroutine retryCoroutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void ResetStaticState()
    {
        Instance = null;
    }

    private void Awake()
    {
        if (PersistentRoot.HasPersistentRootAncestor(this))
            return;

        if (Instance != null && !ReferenceEquals(Instance, this))
        {
            PersistentRoot.DestroyDuplicateComponentOrGameObject(this);
            return;
        }

        RegisterSingletonInstance();
        if (Application.isPlaying && transform.parent == null)
            DontDestroyOnLoad(gameObject);

        InitializeService();
    }

    public void RegisterSingletonInstance()
    {
        if (Instance == null || ReferenceEquals(Instance, this))
            Instance = this;
    }

    public void InitializeService()
    {
        if (IsInitialized || isInitializing)
            return;

        isInitializing = true;
        IsInitialized = true;
        isInitializing = false;

        if (isActiveAndEnabled)
        {
            AttachRuntimeListeners();
            EnsureAdPreloadedIfEligible();
        }
    }

    private void OnEnable()
    {
        if (!IsInitialized)
            return;

        AttachRuntimeListeners();
        EnsureAdPreloadedIfEligible();
    }

    private void OnDisable()
    {
        DetachRuntimeListeners();

        if (retryCoroutine != null)
        {
            StopCoroutine(retryCoroutine);
            retryCoroutine = null;
        }

        // Never leave AdRewardService's request tracking or a caller's button
        // hanging when the component is disabled mid-ad or the scene unloads.
        if (pendingCallback != null)
            Resolve(RewardedAdResult.Skipped(pendingPlacement));
    }

    private void OnDestroy()
    {
        DetachRuntimeListeners();

        if (IsInitialized)
            CleanupAd();

        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    private void AttachRuntimeListeners()
    {
        if (isSubscribed)
            return;

        GoogleMobileAdsController.OnInitialized += HandleSdkInitialized;
        isSubscribed = true;
    }

    private void DetachRuntimeListeners()
    {
        if (!isSubscribed)
            return;

        GoogleMobileAdsController.OnInitialized -= HandleSdkInitialized;
        isSubscribed = false;
    }

    private void EnsureAdPreloadedIfEligible()
    {
        if (!IsInitialized || !isActiveAndEnabled)
            return;

        LoadAd();
    }

    private void HandleSdkInitialized() => EnsureAdPreloadedIfEligible();

    public bool IsAdAvailable(RewardedAdPlacement placement)
    {
        return isActiveAndEnabled && !showing
            && rewardedAd != null && rewardedAd.CanShowAd();
    }

    public void ShowRewardedAd(RewardedAdPlacement placement, Action<RewardedAdResult> onComplete)
    {
        if (!IsAdAvailable(placement))
        {
            onComplete?.Invoke(RewardedAdResult.Unavailable(placement));
            if (rewardedAd == null) LoadAd();
            return;
        }

        showing = true;
        rewardEarned = false;
        pendingPlacement = placement;
        pendingCallback = onComplete;
        GoogleMobileAdsController.AnyFullScreenAdShowing = true;

        rewardedAd.Show((Reward reward) =>
        {
            // The SDK only raises this when the user actually earned the reward.
            rewardEarned = true;
            Debug.Log($"[GoogleMobileAdsRewardedService] Reward earned: {reward.Amount} {reward.Type}");
        });
    }

    private void LoadAd()
    {
        if (!IsInitialized || !isActiveAndEnabled || rewardedAd != null || loading || !GoogleMobileAdsController.IsInitialized)
            return;

        LoadAdCallCount++;
        if (!Application.isPlaying)
            return;

        loading = true;
        Debug.Log("[GoogleMobileAdsRewardedService] Loading rewarded ad...");

        RewardedAd.Load(AdUnitId, new AdRequest(), (RewardedAd ad, LoadAdError error) =>
        {
            loading = false;
            if (this == null) { ad?.Destroy(); return; }

            if (error != null || ad == null)
            {
                Debug.LogWarning($"[GoogleMobileAdsRewardedService] Load failed — " +
                    $"code={error?.GetCode()} msg={error?.GetMessage()}");
                if (isActiveAndEnabled) retryCoroutine = StartCoroutine(RetryRoutine());
                return;
            }

            rewardedAd = ad;
            RegisterHandlers(rewardedAd);
            Debug.Log("[GoogleMobileAdsRewardedService] Rewarded ad loaded.");
        });
    }

    private IEnumerator RetryRoutine()
    {
        yield return new WaitForSecondsRealtime(loadRetryDelay);
        retryCoroutine = null;
        LoadAd();
    }

    private void RegisterHandlers(RewardedAd ad)
    {
        ad.OnAdFullScreenContentClosed += () =>
        {
#if UNITY_EDITOR
            // Unity Editor placeholder ad keeps its Close button disabled until countdown finishes.
            rewardEarned = true;
#endif
            Debug.Log($"[GoogleMobileAdsRewardedService] Ad closed. rewardEarned={rewardEarned}");
            if (!rewardEarned && isActiveAndEnabled)
            {
                StartCoroutine(WaitOneFrameThenResolveRoutine());
                return;
            }

            Resolve(rewardEarned
                ? RewardedAdResult.Success(pendingPlacement)
                : RewardedAdResult.Skipped(pendingPlacement));
            CleanupAd();
            LoadAd();
        };
        ad.OnAdFullScreenContentFailed += (AdError error) =>
        {
            Debug.LogError($"[GoogleMobileAdsRewardedService] Show failed — " +
                $"{error.GetMessage()} (code {error.GetCode()})");
            Resolve(RewardedAdResult.Failed(pendingPlacement, error.GetMessage()));
            CleanupAd();
            LoadAd();
        };
        ad.OnAdClicked += () =>
            Debug.Log("[GoogleMobileAdsRewardedService] Ad clicked.");
        ad.OnAdImpressionRecorded += () =>
            Debug.Log("[GoogleMobileAdsRewardedService] Impression recorded.");
        ad.OnAdPaid += (AdValue value) =>
            Debug.Log($"[GoogleMobileAdsRewardedService] Paid: {value.Value} {value.CurrencyCode} ({value.Precision})");
    }

    private IEnumerator WaitOneFrameThenResolveRoutine()
    {
        yield return null;
        if (pendingCallback != null)
        {
            Resolve(rewardEarned
                ? RewardedAdResult.Success(pendingPlacement)
                : RewardedAdResult.Skipped(pendingPlacement));
        }
        CleanupAd();
        LoadAd();
    }

    /// <summary>
    /// Single resolution point — clears in-flight state before invoking so a
    /// callback that immediately re-requests can't hit the busy guard.
    /// </summary>
    private void Resolve(RewardedAdResult result)
    {
        Action<RewardedAdResult> callback = pendingCallback;
        pendingCallback = null;
        showing = false;
        rewardEarned = false;
        GoogleMobileAdsController.AnyFullScreenAdShowing = false;
        UIManager.Instance?.RefreshTimeScale();

        Debug.Log($"[GoogleMobileAdsRewardedService] {result.Placement} -> {result.Status}");
        callback?.Invoke(result);
    }

    private void CleanupAd()
    {
        rewardedAd?.Destroy();
        rewardedAd = null;
    }
}
