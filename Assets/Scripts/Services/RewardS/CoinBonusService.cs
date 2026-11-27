using System;
using UnityEngine;

/// <summary>
/// Manages the periodic coin bonus pickup in Kinetic Maze.
/// The bonus amount scales with the player's total star count and
/// supports cooldown tracking plus an optional rewarded-ad doubler.
/// </summary>
public class CoinBonusService : MonoBehaviour, IPersistentManagedService
{
    public static CoinBonusService Instance { get; private set; }

    public const double BonusCooldownHours = 4.0;
    public const int BaseBonusCoins = 30;
    public const int StarBonusCoinMultiplier = 2;

    public event Action<int> OnCoinBonusClaimed;

    public bool IsInitialized { get; private set; }
    private bool isInitializing;
    private long lastClaimUtcTicks;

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
        LoadFromProfile();
        IsInitialized = true;
        isInitializing = false;
    }

    private void OnEnable()
    {
        if (!IsInitialized)
            return;
    }

    private void OnDisable()
    {
    }

    private void OnDestroy()
    {
        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    /// <summary>
    /// Checks if the coin bonus is ready for collection.
    /// </summary>
    public bool CanCollectBonus()
    {
        if (lastClaimUtcTicks == 0) return true;

        var lastClaim = new DateTime(lastClaimUtcTicks, DateTimeKind.Utc);
        return (DateTime.UtcNow - lastClaim).TotalHours >= BonusCooldownHours;
    }

    /// <summary>
    /// Time remaining until the next coin bonus is available.
    /// </summary>
    public TimeSpan GetTimeUntilNextBonus()
    {
        if (CanCollectBonus()) return TimeSpan.Zero;

        var lastClaim = new DateTime(lastClaimUtcTicks, DateTimeKind.Utc);
        var nextAvailable = lastClaim.AddHours(BonusCooldownHours);
        var diff = nextAvailable - DateTime.UtcNow;
        return diff > TimeSpan.Zero ? diff : TimeSpan.Zero;
    }

    /// <summary>
    /// Calculates current coin bonus yield based on total stars earned.
    /// </summary>
    public int CalculateBonusAmount()
    {
        int stars = ProgressionManager.Instance != null ? ProgressionManager.Instance.TotalStars : 0;
        return BaseBonusCoins + (stars * StarBonusCoinMultiplier);
    }

    /// <summary>
    /// Collects the coin bonus.
    /// </summary>
    /// <param name="doubleWithAd">If true, attempts to watch a rewarded ad to double the bonus.</param>
    /// <param name="onComplete">Callback with true on successful collection.</param>
    public void CollectBonus(bool doubleWithAd = false, Action<bool> onComplete = null)
    {
        if (!CanCollectBonus())
        {
            Debug.LogWarning("[CoinBonusService] Bonus not ready to collect yet.");
            onComplete?.Invoke(false);
            return;
        }

        int amount = CalculateBonusAmount();
        var rewardService = RewardService.Instance ?? FindAnyObjectByType<RewardService>();

        if (doubleWithAd)
        {
            var adService = AdRewardService.Instance ?? FindAnyObjectByType<AdRewardService>();
            if (adService != null && adService.IsAdAvailable(RewardedAdPlacement.CoinBonusMultiplier))
            {
                adService.WatchAdForReward(RewardedAdPlacement.CoinBonusMultiplier, amount, adSuccess =>
                {
                    if (adSuccess)
                    {
                        GrantBaseAndFinalize(amount, amount * 2, rewardService);
                        onComplete?.Invoke(true);
                    }
                    else
                    {
                        // User cancelled/skipped ad: grant nothing and keep bonus available
                        onComplete?.Invoke(false);
                    }
                });
                return;
            }
        }

        GrantBaseAndFinalize(amount, amount, rewardService);
        onComplete?.Invoke(true);
    }

    private void GrantBaseAndFinalize(int baseAmount, int totalClaimedAmount, RewardService rewardService)
    {
        if (rewardService != null)
        {
            var bundle = new RewardBundle();
            bundle.Add(RewardType.Coins, baseAmount);
            rewardService.GrantRewardBundle(bundle, "CoinBonus");
        }

        lastClaimUtcTicks = DateTime.UtcNow.Ticks;
        SaveToProfile();

        OnCoinBonusClaimed?.Invoke(totalClaimedAmount);
        Debug.Log($"[CoinBonusService] Successfully collected {totalClaimedAmount} bonus coins.");
    }

    // ─────────────────────────────────────────────────────────────
    //  Persistence Integration
    // ─────────────────────────────────────────────────────────────

    public void LoadFromProfile()
    {
        ProfileData profile = SaveManager.loadProfile();
        if (profile != null)
        {
            lastClaimUtcTicks = profile.lastCoinBonusClaimUtcTicks;
        }
        else
        {
            lastClaimUtcTicks = 0;
        }
    }

    private void SaveToProfile()
    {
        ProfileData profile = SaveManager.loadProfile() ?? new ProfileData();
        profile.lastCoinBonusClaimUtcTicks = lastClaimUtcTicks;
        SaveManager.saveProfile(profile);
    }

    public void ResetForTesting()
    {
        lastClaimUtcTicks = 0;
        SaveToProfile();
    }
}
