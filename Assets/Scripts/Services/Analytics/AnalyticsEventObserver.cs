using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Central observer bridging gameplay, progression, currency ledger, Power Skills,
/// Ads, IAP, and Mission events into <see cref="AnalyticsService"/> (Gravita Economy GDD §13).
/// </summary>
public class AnalyticsEventObserver : MonoBehaviour, IPersistentManagedService
{
    public static AnalyticsEventObserver Instance { get; private set; }

    public bool IsInitialized { get; private set; }
    public bool IsSubscribed => isSubscribed;

    private ProgressionManager subscribedProgression;
    private ShopManager subscribedShopManager;
    private AdRewardService subscribedAdRewardService;
    private CoinBonusService subscribedCoinBonusService;

    private LevelState lastLevelState = LevelState.Idle;
    private bool isInitializing;
    private bool isSubscribed;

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
            AttachRuntimeListeners();
    }

    private void OnEnable()
    {
        if (!IsInitialized)
            return;

        AttachRuntimeListeners();
    }

    private void OnDisable()
    {
        DetachRuntimeListeners();
    }

    private void OnDestroy()
    {
        DetachRuntimeListeners();
        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    private void AttachRuntimeListeners()
    {
        if (isSubscribed)
            return;

        isSubscribed = true;

        // Static scene-agnostic level event bus (ISS-03 fix)
        LevelEvents.OnLevelStarted         += HandleLevelStarted;
        LevelEvents.OnLevelCompleted       += HandleLevelCompleted;
        LevelEvents.OnLevelFailed          += HandleLevelFailed;
        LevelEvents.OnLevelRestarted       += HandleLevelRestarted;
        LevelEvents.OnStateChanged         += HandleLevelStateChanged;
        LevelEvents.OnReturnToMapRequested += HandleReturnToMap;

        LevelFlowController currentFlow = LevelFlowController.Instance;
        if (currentFlow != null)
            lastLevelState = currentFlow.CurrentState;

        subscribedProgression = ProgressionManager.Instance != null ? ProgressionManager.Instance : FindAnyObjectByType<ProgressionManager>();
        if (subscribedProgression != null)
            subscribedProgression.OnLevelUnlocked += HandleLevelUnlocked;

        subscribedShopManager = ShopManager.Instance != null ? ShopManager.Instance : FindAnyObjectByType<ShopManager>();
        if (subscribedShopManager != null)
            subscribedShopManager.OnItemPurchased += HandleItemPurchased;

        subscribedAdRewardService = AdRewardService.Instance != null ? AdRewardService.Instance : FindAnyObjectByType<AdRewardService>();
        if (subscribedAdRewardService != null)
            subscribedAdRewardService.OnAdRewardGranted += HandleAdRewardGranted;

        subscribedCoinBonusService = CoinBonusService.Instance != null ? CoinBonusService.Instance : FindAnyObjectByType<CoinBonusService>();
        if (subscribedCoinBonusService != null)
            subscribedCoinBonusService.OnCoinBonusClaimed += HandleCoinBonusCollected;

        // Economy GDD §13 static domain hooks
        EconomyManager.OnCurrencyLedgerEvent              += HandleCurrencyLedgerEvent;
        CampaignEconomyService.OnLevelEconomySettled      += HandleLevelEconomySettled;
        ProgressionManager.OnSkillInventoryChanged        += HandleSkillInventoryChanged;
        PowerUpController.OnSkillActivationAttempted      += HandleSkillActivationAttempted;
        AdPolicyCoordinator.OnRewardedAdOffered           += HandleRewardedAdOffered;
        AdPolicyCoordinator.OnRewardedAdStarted           += HandleRewardedAdStarted;
        AdPolicyCoordinator.OnRewardedAdCompleted         += HandleRewardedAdCompleted;
        AdPolicyCoordinator.OnRewardedAdSkippedOrFailed   += HandleRewardedAdSkippedOrFailed;
        AdPolicyCoordinator.OnInterstitialShownEvent      += HandleInterstitialShown;
        AdPolicyCoordinator.OnInterstitialSuppressedEvent += HandleInterstitialSuppressed;
        IAPManager.OnIapPurchaseInitiated                 += HandleIapInitiated;
        IAPManager.OnIapPurchaseCompleted                 += HandleIapCompleted;
        IAPManager.OnIapPurchaseFailedEvent               += HandleIapFailed;
        IAPManager.OnIapRestoreCompleted                  += HandleIapRestored;
        MissionService.OnMissionRewardClaimed             += HandleMissionRewardClaimed;
    }

    private void DetachRuntimeListeners()
    {
        if (!isSubscribed)
            return;

        isSubscribed = false;

        LevelEvents.OnLevelStarted         -= HandleLevelStarted;
        LevelEvents.OnLevelCompleted       -= HandleLevelCompleted;
        LevelEvents.OnLevelFailed          -= HandleLevelFailed;
        LevelEvents.OnLevelRestarted       -= HandleLevelRestarted;
        LevelEvents.OnStateChanged         -= HandleLevelStateChanged;
        LevelEvents.OnReturnToMapRequested -= HandleReturnToMap;

        if (subscribedProgression != null)
            subscribedProgression.OnLevelUnlocked -= HandleLevelUnlocked;
        subscribedProgression = null;

        if (subscribedShopManager != null)
            subscribedShopManager.OnItemPurchased -= HandleItemPurchased;
        subscribedShopManager = null;

        if (subscribedAdRewardService != null)
            subscribedAdRewardService.OnAdRewardGranted -= HandleAdRewardGranted;
        subscribedAdRewardService = null;

        if (subscribedCoinBonusService != null)
            subscribedCoinBonusService.OnCoinBonusClaimed -= HandleCoinBonusCollected;
        subscribedCoinBonusService = null;

        EconomyManager.OnCurrencyLedgerEvent              -= HandleCurrencyLedgerEvent;
        CampaignEconomyService.OnLevelEconomySettled      -= HandleLevelEconomySettled;
        ProgressionManager.OnSkillInventoryChanged        -= HandleSkillInventoryChanged;
        PowerUpController.OnSkillActivationAttempted      -= HandleSkillActivationAttempted;
        AdPolicyCoordinator.OnRewardedAdOffered           -= HandleRewardedAdOffered;
        AdPolicyCoordinator.OnRewardedAdStarted           -= HandleRewardedAdStarted;
        AdPolicyCoordinator.OnRewardedAdCompleted         -= HandleRewardedAdCompleted;
        AdPolicyCoordinator.OnRewardedAdSkippedOrFailed   -= HandleRewardedAdSkippedOrFailed;
        AdPolicyCoordinator.OnInterstitialShownEvent      -= HandleInterstitialShown;
        AdPolicyCoordinator.OnInterstitialSuppressedEvent -= HandleInterstitialSuppressed;
        IAPManager.OnIapPurchaseInitiated                 -= HandleIapInitiated;
        IAPManager.OnIapPurchaseCompleted                 -= HandleIapCompleted;
        IAPManager.OnIapPurchaseFailedEvent               -= HandleIapFailed;
        IAPManager.OnIapRestoreCompleted                  -= HandleIapRestored;
        MissionService.OnMissionRewardClaimed             -= HandleMissionRewardClaimed;
    }

    // ─────────────────────────────────────────────────────────────
    //  Level
    // ─────────────────────────────────────────────────────────────

    private void HandleLevelStarted(LevelFlowController flow)
    {
        LevelData level = flow != null ? flow.CurrentLevelData : null;
        lastLevelState = flow != null ? flow.CurrentState : LevelState.Playing;
        AnalyticsService.Track(AnalyticsEvents.LevelStarted, LevelParams(level));
    }

    private void HandleLevelCompleted(LevelFlowController flow)
    {
        LevelData level = flow != null ? flow.CurrentLevelData : null;
        Dictionary<string, object> p = LevelParams(level);

        if (level != null && ProgressionManager.Instance != null)
            p["stars"] = ProgressionManager.Instance.GetLevelStars(level.LevelId);

        if (flow != null)
        {
            p["moves_used"] = flow.MovesUsedThisRun;
            p["used_skill"] = flow.UsedAnySkillThisRun;
        }

        AnalyticsService.Track(AnalyticsEvents.LevelCompleted, p);
    }

    private void HandleLevelFailed(LevelFlowController flow, string reason)
    {
        LevelData level = flow != null ? flow.CurrentLevelData : null;
        Dictionary<string, object> p = LevelParams(level);
        p["reason"] = reason;
        AnalyticsService.Track(AnalyticsEvents.LevelFailed, p);
    }

    private void HandleLevelRestarted(LevelFlowController flow)
    {
        LevelData level = flow != null ? flow.CurrentLevelData : null;
        AnalyticsService.Track(AnalyticsEvents.LevelRestarted, LevelParams(level));
    }

    private void HandleLevelStateChanged(LevelFlowController flow, LevelState state)
    {
        if (state != LevelState.Idle)
            lastLevelState = state;
    }

    private void HandleReturnToMap(LevelFlowController flow)
    {
        if (lastLevelState == LevelState.Playing)
        {
            LevelData level = flow != null ? flow.CurrentLevelData : null;
            AnalyticsService.Track(AnalyticsEvents.LevelAbandoned, LevelParams(level));
        }
        lastLevelState = LevelState.Idle;
    }

    private void HandleLevelUnlocked(LevelData level)
    {
        AnalyticsService.Track(AnalyticsEvents.LevelUnlocked, LevelParams(level));
    }

    // ─────────────────────────────────────────────────────────────
    //  Economy Ledger & Campaign Settlement (GDD §13)
    // ─────────────────────────────────────────────────────────────

    private void HandleCurrencyLedgerEvent(EconomyCurrencyType currency, int signedDelta, int newBalance, string tag)
    {
        if (signedDelta == 0) return;

        string eventName;
        if (currency == EconomyCurrencyType.Coins)
            eventName = signedDelta > 0 ? AnalyticsEvents.CoinEarned : AnalyticsEvents.CoinSpent;
        else
            eventName = signedDelta > 0 ? AnalyticsEvents.GemEarned : AnalyticsEvents.GemSpent;

        AnalyticsService.Track(eventName, new Dictionary<string, object>
        {
            ["amount"]  = Mathf.Abs(signedDelta),
            ["balance"] = newBalance,
            ["source"]  = tag ?? string.Empty
        });
    }

    private void HandleLevelEconomySettled(LevelEconomySettlement s)
    {
        AnalyticsService.Track(AnalyticsEvents.LevelEconomySettled, new Dictionary<string, object>
        {
            ["level_id"]            = s.LevelId,
            ["sector"]              = s.SectorNumber,
            ["is_first_clear"]      = s.IsFirstClear,
            ["earned_stars"]        = s.EarnedStars,
            ["newly_unlocked_stars"] = s.NewlyUnlockedStarsCount,
            ["moves_used"]          = s.MovesUsed,
            ["best_moves"]          = s.BestMoves,
            ["used_any_skill"]      = s.UsedAnySkill,
            ["coins_granted"]       = s.TotalCoinsGranted,
            ["gems_granted"]        = s.TotalGemsGranted
        });

        if (s.SectorCompletedThisRun)
        {
            AnalyticsService.Track(AnalyticsEvents.SectorCompleted, new Dictionary<string, object>
            {
                ["sector"] = s.SectorNumber,
                ["coins"]  = s.SectorCompletionCoinsGranted,
                ["gems"]   = s.SectorCompletionGemsGranted
            });
        }

        if (s.CampaignCompletedThisRun)
        {
            ProfileData profile = SaveManager.loadProfile();
            AnalyticsService.Track(AnalyticsEvents.CampaignCompleted, new Dictionary<string, object>
            {
                ["watched_any_ad"]      = profile != null && profile.hasWatchedAnyAdInCampaign,
                ["made_any_iap"]        = profile != null && profile.hasMadeAnyIapInCampaign,
                ["no_skill_clears"]     = profile != null ? profile.lifetimeNoSkillLevelClears : 0,
                ["total_deaths"]        = profile != null ? profile.deaths : 0
            });
        }
    }

    private void HandleSkillInventoryChanged(string skillId, int signedDelta, int remaining, int cap, string reason)
    {
        AnalyticsService.Track(AnalyticsEvents.SkillChargeChanged, new Dictionary<string, object>
        {
            ["skill_id"]  = skillId ?? string.Empty,
            ["delta"]     = signedDelta,
            ["remaining"] = remaining,
            ["cap"]       = cap,
            ["reason"]    = reason ?? string.Empty
        });
    }

    private void HandleSkillActivationAttempted(PowerUpType skillType, bool succeeded, string reason)
    {
        AnalyticsService.Track(AnalyticsEvents.SkillActivationAttempted, new Dictionary<string, object>
        {
            ["skill_type"] = skillType.ToString(),
            ["succeeded"]  = succeeded,
            ["reason"]     = reason ?? string.Empty
        });
    }

    private void HandleRewardedAdOffered(RewardedAdPlacement placement)
    {
        AnalyticsService.Track(AnalyticsEvents.RewardedAdOffered, new Dictionary<string, object>
        {
            ["placement"] = placement.ToString()
        });
    }

    private void HandleRewardedAdStarted(RewardedAdPlacement placement)
    {
        AnalyticsService.Track(AnalyticsEvents.RewardedAdStarted, new Dictionary<string, object>
        {
            ["placement"] = placement.ToString()
        });
    }

    private void HandleRewardedAdCompleted(RewardedAdPlacement placement, RewardItem item)
    {
        AnalyticsService.Track(AnalyticsEvents.RewardedAdCompleted, new Dictionary<string, object>
        {
            ["placement"]   = placement.ToString(),
            ["reward_type"] = item.Type.ToString(),
            ["amount"]      = item.Amount,
            ["item_id"]     = item.ItemId ?? string.Empty
        });
    }

    private void HandleRewardedAdSkippedOrFailed(RewardedAdPlacement placement, string reason)
    {
        AnalyticsService.Track(AnalyticsEvents.RewardedAdSkipped, new Dictionary<string, object>
        {
            ["placement"] = placement.ToString(),
            ["reason"]    = reason ?? string.Empty
        });
    }

    private void HandleInterstitialShown()
    {
        AnalyticsService.Track(AnalyticsEvents.InterstitialShown);
    }

    private void HandleInterstitialSuppressed(string reason)
    {
        AnalyticsService.Track(AnalyticsEvents.InterstitialSuppressed, new Dictionary<string, object>
        {
            ["reason"] = reason ?? string.Empty
        });
    }

    private void HandleIapInitiated(string productId)
    {
        AnalyticsService.Track(AnalyticsEvents.IapInitiated, new Dictionary<string, object>
        {
            ["product_id"] = productId ?? string.Empty
        });
    }

    private void HandleIapCompleted(string productId, string transactionId)
    {
        AnalyticsService.Track(AnalyticsEvents.IapCompleted, new Dictionary<string, object>
        {
            ["product_id"]     = productId ?? string.Empty,
            ["transaction_id"] = transactionId ?? string.Empty
        });
    }

    private void HandleIapFailed(string productId, string reason)
    {
        AnalyticsService.Track(AnalyticsEvents.IapFailed, new Dictionary<string, object>
        {
            ["product_id"] = productId ?? string.Empty,
            ["reason"]     = reason ?? string.Empty
        });
    }

    private void HandleIapRestored(bool succeeded, int restoredCount)
    {
        AnalyticsService.Track(AnalyticsEvents.IapRestored, new Dictionary<string, object>
        {
            ["succeeded"]      = succeeded,
            ["restored_count"] = restoredCount
        });
    }

    private void HandleMissionRewardClaimed(string missionId, MissionCategory category, RewardBundle bundle)
    {
        AnalyticsService.Track(AnalyticsEvents.MissionRewardClaimed, new Dictionary<string, object>
        {
            ["mission_id"] = missionId ?? string.Empty,
            ["category"]   = category.ToString(),
            ["coins"]      = bundle != null ? bundle.CoinCount : 0,
            ["gems"]       = bundle != null ? bundle.GemCount : 0
        });
    }

    // ─────────────────────────────────────────────────────────────
    //  Shop / Legacy Meta
    // ─────────────────────────────────────────────────────────────

    private void HandleItemPurchased(ShopItemDefinition item)
    {
        if (item == null) return;
        AnalyticsService.Track(AnalyticsEvents.ShopPurchaseSuccess, new Dictionary<string, object>
        {
            ["item_id"]     = item.ItemId,
            ["category"]    = item.Category.ToString(),
            ["cost_type"]   = item.CostType.ToString(),
            ["cost_amount"] = item.CostAmount
        });
    }

    private void HandleAdRewardGranted(RewardedAdPlacement placement, int contextValue)
    {
        AnalyticsService.Track(AnalyticsEvents.RewardDoubled, new Dictionary<string, object>
        {
            ["placement"] = placement.ToString(),
            ["amount"]    = contextValue
        });
    }

    private void HandleCoinBonusCollected(int amount)
    {
        AnalyticsService.Track(AnalyticsEvents.CoinBonusCollected, new Dictionary<string, object>
        {
            ["coins"] = amount
        });
    }

    // ─────────────────────────────────────────────────────────────
    //  Helpers
    // ─────────────────────────────────────────────────────────────

    private static Dictionary<string, object> LevelParams(LevelData level)
    {
        var p = new Dictionary<string, object>();
        if (level != null)
        {
            p["level_id"]    = level.LevelId;
            p["world_index"] = level.World;
        }
        return p;
    }
}
