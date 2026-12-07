using UnityEngine;

/// <summary>
/// Brittle Flagstone (World 1 signature): safely walkable at Tier 1 (Drift),
/// but shatters into open walkable floor when crossed at Tier 2+ (Cruise / KineticRam)
/// or hit by the Breaker power-up, returning cleanly to <see cref="ObjectPoolManager"/>.
///
/// Break particles &amp; camera shake are configured solely on <see cref="InteractionEffectPlayer"/>
/// (with global fallback in <see cref="PlayerImpactFeedback"/>).
/// Implements <see cref="ICellInteraction"/> so velocity tier is evaluated deterministically at the exact
/// cell centre (after <see cref="PlayerMovement"/> accumulates full tile travel distance for this cell).
/// </summary>
public class BrittleFloor : MazeTile, ICellInteraction
{
    [Tooltip("Crossing at or above this tier shatters the floor.")]
    [SerializeField] private VelocityTier shatterTier = VelocityTier.Cruise;

    [Header("Sprite Visual (Optional)")]
    [Tooltip("Optional sprite shown after a safe low-speed (Drift) crossing cracks the surface. Intact sprite comes directly from the SpriteRenderer.")]
    [SerializeField] private Sprite crackedSprite;

    public int Priority => CellInteractionPriority.FailingTile;
    public bool IsShattered { get; private set; }

    public event System.Action<BrittleFloor> OnShattered;

    private SpriteRenderer cachedSpriteRenderer;
    private Sprite defaultSprite;
    private Collider2D entryTriggerCollider;
    private Renderer[] allRenderers;

    protected override void Awake()
    {
        base.Awake();
        EnsureCaches();
    }

    private void EnsureCaches()
    {
        if (entryTriggerCollider == null)
            entryTriggerCollider = GetComponent<Collider2D>();

        if (entryTriggerCollider != null)
        {
            entryTriggerCollider.isTrigger = true;
            entryTriggerCollider.enabled = true;
        }

        if (cachedSpriteRenderer == null)
            cachedSpriteRenderer = GetComponentInChildren<SpriteRenderer>(true);

        if (cachedSpriteRenderer != null && defaultSprite == null)
            defaultSprite = cachedSpriteRenderer.sprite;

        if (allRenderers == null || allRenderers.Length == 0)
            allRenderers = GetComponentsInChildren<Renderer>(true);
    }

    public bool BlocksEntryFrom(Vector2 incomingDirection) => false;

    public CellOutcome ResolveAtCenter(PlayerMovement player, Vector2 incomingDirection)
    {
        if (IsShattered || player == null)
            return CellOutcome.Continue();

        if (player.CurrentTier < shatterTier)
        {
            GameplayVisualUtility.ApplySprite(cachedSpriteRenderer, crackedSprite, defaultSprite);
            RaisePlayerInteracted(InteractionKind.Crack, incomingDirection);
            return CellOutcome.Continue();
        }

        Shatter(incomingDirection);
        return CellOutcome.Continue();
    }

    protected override void OnPlayerEnter(PlayerMovement player)
    {
        ResolveAtCenter(player, player != null ? player.CurrentDirection : Vector2.zero);
    }

    /// <summary>Shatters the brittle floor: emits Break interaction for pooled VFX, disables visuals/collider, and returns to ObjectPool.</summary>
    public void Shatter(Vector2 direction = default)
    {
        if (IsShattered) return;
        EnsureCaches();
        IsShattered = true;

        RaisePlayerInteracted(InteractionKind.Break, direction);
        OnShattered?.Invoke(this);

        GameplayVisualUtility.HideAndReturnToPool(gameObject, entryTriggerCollider, allRenderers);
    }

    public override void ResetTile()
    {
        EnsureCaches();
        IsShattered = false;

        GameplayVisualUtility.RestoreFromPool(gameObject, entryTriggerCollider, allRenderers);
        if (entryTriggerCollider != null)
            entryTriggerCollider.isTrigger = true;

        GameplayVisualUtility.ApplySprite(cachedSpriteRenderer, defaultSprite, null);
    }
}
