using System;
using UnityEngine;

public enum CollectibleType
{
    Coin = 0,
    Star = 1
}

[RequireComponent(typeof(Collider2D))]
public class Collectible : MonoBehaviour, IPlayerInteractable
{
    public static event Action<Collectible> OnAnyCollectibleCollected;
    public static event Action<Collectible> OnAnyStarCollected;
    public static event Action<Collectible> OnAnyCoinCollected;
    public event Action<InteractionContext> OnPlayerInteracted;

    [Header("Collectible Settings")]
    [Tooltip("Determines whether this pickup grants Coins or counts as a level Star.")]
    [SerializeField] private CollectibleType collectibleType = CollectibleType.Coin;

    [Tooltip("Optional id used by objectives that target a specific pickup.")]
    [SerializeField] private string pickupId;

    [Tooltip("Coin amount or star count granted when collected.")]
    [SerializeField, Min(1)] private int value = 1;

    [Header("Visual Reference (Optional)")]
    [Tooltip("Optional SpriteRenderer reference for this collectible. Auto-resolved from this object or children if left empty.")]
    [SerializeField] private SpriteRenderer visualRenderer;

    [Header("Audio (Optional)")]
    [Tooltip("Optional sound clip played via SoundManager when collected.")]
    [SerializeField] private AudioClip collectSfx;

    [Tooltip("Volume multiplier for the collection sound effect.")]
    [SerializeField, Range(0f, 1f)] private float collectSfxVolume = 1f;

    public CollectibleType Type => IsStar ? CollectibleType.Star : collectibleType;
    public bool IsStar => collectibleType == CollectibleType.Star;
    public bool IsCoin => !IsStar && collectibleType == CollectibleType.Coin;
    public string PickupId => pickupId;
    public int Value => Mathf.Max(1, value);
    public bool IsCollected { get; private set; }
    public Vector3 LastCollectWorldPosition { get; private set; }
    public SpriteRenderer VisualRenderer => visualRenderer;
    public AudioClip CollectSfx => collectSfx;
    public float CollectSfxVolume => collectSfxVolume;
    public bool HasCustomCollectSfx => collectSfx != null;

    private LevelRoot levelRoot;
    private Collider2D triggerCollider;
    private Vector3 initialLocalPosition;
    private bool hasInitialPosition;

    protected void SetCollectibleType(CollectibleType type)
    {
        collectibleType = type;
    }

    protected virtual void Awake()
    {
        initialLocalPosition = transform.localPosition;
        hasInitialPosition = true;

        levelRoot = GetComponentInParent<LevelRoot>();

        if (visualRenderer == null)
            visualRenderer = GetComponentInChildren<SpriteRenderer>();

        triggerCollider = GetComponent<Collider2D>();
        if (triggerCollider != null && !triggerCollider.isTrigger)
        {
            Debug.LogWarning($"[Collectible] '{name}': Collider2D must be a trigger. Setting isTrigger = true.", this);
            triggerCollider.isTrigger = true;
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (IsCollected) return;
        if (!IsPlayer(other)) return;

        Collect();
    }

    private static bool IsPlayer(Collider2D other)
    {
        if (other == null) return false;
        return other.GetComponentInParent<PlayerMovement>() != null || other.CompareTag("Player");
    }

    public Vector3 ResolveVisualWorldCenter()
    {
        if (visualRenderer == null)
            visualRenderer = GetComponentInChildren<SpriteRenderer>();
        if (triggerCollider == null)
            triggerCollider = GetComponent<Collider2D>();

        return GameplayVisualUtility.ResolveVisualWorldCenter(transform, visualRenderer, triggerCollider);
    }

    public void Collect()
    {
        if (IsCollected) return;
        IsCollected = true;

        Vector3 collectPosition = ResolveVisualWorldCenter();
        LastCollectWorldPosition = collectPosition;

        if (triggerCollider != null)
            triggerCollider.enabled = false;

        if (IsCoin && EconomyBalanceConfig.Active.GrantWalletCoinsFromInLevelPickups)
            GrantCoinReward(Value);

        // Notify InteractionEffectPlayer & global listeners before returning/deactivating the GameObject
        InteractionContext context = new InteractionContext(InteractionKind.Collect, collectPosition, Vector2.zero);
        OnPlayerInteracted?.Invoke(context);
        PlayerInteractableEvents.Raise(this, context);
        PlayCollectAudio();

        ObjectPoolManager.ReturnOrDeactivate(gameObject);

        if (levelRoot == null)
            levelRoot = GetComponentInParent<LevelRoot>();

        levelRoot?.NotifyCollectibleCollected(this);
        OnAnyCollectibleCollected?.Invoke(this);

        if (IsStar)
            OnAnyStarCollected?.Invoke(this);
        else if (IsCoin)
            OnAnyCoinCollected?.Invoke(this);

        OnCollected();
    }

    private void GrantCoinReward(int coinAmount)
    {
        if (coinAmount <= 0) return;

        var rewardService = RewardService.Instance != null
            ? RewardService.Instance
            : FindAnyObjectByType<RewardService>();

        if (rewardService != null)
        {
            var bundle = new RewardBundle();
            bundle.Add(RewardType.Coins, coinAmount);
            rewardService.GrantRewardBundle(bundle, "CoinPickup");
            return;
        }

        var economy = EconomyManager.Instance != null
            ? EconomyManager.Instance
            : FindAnyObjectByType<EconomyManager>();

        if (economy != null)
        {
            economy.AddCoins(coinAmount, "CoinPickup");
        }
        else
        {
            Debug.LogWarning($"[Collectible] '{name}': Neither RewardService nor EconomyManager is available to grant {coinAmount} coin(s).", this);
        }
    }

    private void PlayCollectAudio()
    {
        bool handledByEntityAudio = IsCoin && EntityAudio.HasActiveInstance;
        if (collectSfx != null && SoundManager.Instance != null && !handledByEntityAudio)
        {
            SoundManager.Instance.PlaySFX(collectSfx, collectSfxVolume);
        }
    }

    /// <summary>Hook invoked after this pickup is collected — override for special pickups.</summary>
    protected virtual void OnCollected() { }

    /// <summary>Updates spawn baseline when pulled from an ObjectPool for runtime room population.</summary>
    public void PrepareForRuntimeSpawn(Vector3 worldPosition)
    {
        transform.position = worldPosition;
        initialLocalPosition = transform.localPosition;
        hasInitialPosition = true;
        IsCollected = false;
        if (triggerCollider == null)
            triggerCollider = GetComponent<Collider2D>();
        if (triggerCollider != null)
        {
            triggerCollider.isTrigger = true;
            triggerCollider.enabled = true;
        }
        gameObject.SetActive(true);
    }

    /// <summary>Restores the pickup for a level reset.</summary>
    public void ResetCollectible()
    {
        IsCollected = false;
        if (hasInitialPosition)
            transform.localPosition = initialLocalPosition;
        if (triggerCollider != null)
            triggerCollider.enabled = true;
        gameObject.SetActive(true);
    }
}
