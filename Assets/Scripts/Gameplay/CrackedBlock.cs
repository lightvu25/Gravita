using System;
using UnityEngine;

/// <summary>
/// Cracked Masonry block: a solid obstacle that behaves as a normal wall
/// for Tier 1–2 impacts, but is destroyed instantly by a Tier 3 Kinetic Ram
/// dash (the player keeps moving through the rubble) or the Breaker power-up.
///
/// Break particles &amp; camera shake are configured solely on <see cref="InteractionEffectPlayer"/>
/// (with global fallback in <see cref="PlayerImpactFeedback"/>).
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class CrackedBlock : MonoBehaviour, ICrushable, IPlayerInteractable
{
    /// <summary>Fired whenever any CrackedBlock is smashed across the active level.</summary>
    public static event Action<CrackedBlock> OnAnyBroken;

    [Tooltip("Minimum velocity tier needed to smash through this block.")]
    [SerializeField] private VelocityTier requiredTier = VelocityTier.KineticRam;

    public bool IsBroken { get; private set; }
    public Vector3 LastBreakWorldPosition { get; private set; }
    public Vector2 LastBreakDirection { get; private set; }

    /// <summary>Fired when the block is smashed by a Kinetic Ram dash or Breaker.</summary>
    public event Action<CrackedBlock> OnBroken;

    /// <summary>Fired when the player interacts with (breaks) this block (<see cref="IPlayerInteractable"/>).</summary>
    public event Action<InteractionContext> OnPlayerInteracted;

    private Renderer cachedRenderer;
    private Renderer[] allRenderers;
    private Collider2D cachedCollider;
    private Collider2D[] allColliders;
    private Vector2 lastImpactDirection;

    private void Awake()
    {
        EnsureCaches();

        if (cachedCollider != null && cachedCollider.isTrigger)
            Debug.LogWarning($"[CrackedBlock] '{name}': Collider2D must be solid (isTrigger = false).", this);

        int wallLayer = LayerMask.NameToLayer("Wall");
        if (wallLayer >= 0 && gameObject.layer == 0)
        {
            Debug.LogWarning($"[CrackedBlock] '{name}': GameObject was on Default layer; moving to 'Wall' layer ({wallLayer}) so PlayerMovement detects it.", this);
            gameObject.layer = wallLayer;
        }
    }

    private void EnsureCaches()
    {
        if (cachedCollider == null)
            cachedCollider = GetComponent<Collider2D>();
        if (cachedRenderer == null)
            cachedRenderer = GetComponentInChildren<Renderer>(true);
        if (allRenderers == null || allRenderers.Length == 0)
            allRenderers = GetComponentsInChildren<Renderer>(true);
        if (allColliders == null || allColliders.Length == 0)
            allColliders = GetComponentsInChildren<Collider2D>(true);
    }

    public bool TryCrush(PlayerMovement player)
    {
        if (IsBroken) return true;
        if (player == null || player.CurrentTier < requiredTier) return false;

        lastImpactDirection = player.CurrentDirection;
        Break();
        return true;
    }

    public Vector3 ResolveVisualWorldCenter()
    {
        EnsureCaches();
        return GameplayVisualUtility.ResolveVisualWorldCenter(transform, cachedRenderer, cachedCollider);
    }

    /// <summary>Smashes the block: emits Break interaction for pooled VFX, disables colliders &amp; visuals, and hides/returns to ObjectPool.</summary>
    public void Break(Vector2 breakDirection = default)
    {
        if (IsBroken) return;
        EnsureCaches();
        IsBroken = true;

        if (breakDirection != Vector2.zero)
            lastImpactDirection = breakDirection.normalized;
        LastBreakDirection = lastImpactDirection;

        Vector3 breakCenter = ResolveVisualWorldCenter();
        LastBreakWorldPosition = breakCenter;

        InteractionContext context = new InteractionContext(InteractionKind.Break, breakCenter, lastImpactDirection);
        OnPlayerInteracted?.Invoke(context);
        PlayerInteractableEvents.Raise(this, context);

        OnBroken?.Invoke(this);
        OnAnyBroken?.Invoke(this);

        GameplayVisualUtility.HideAndReturnToPool(gameObject, allColliders, allRenderers);
    }

    /// <summary>Restores the block for a level reset or pool reuse.</summary>
    public void ResetBlock()
    {
        EnsureCaches();
        IsBroken = false;
        lastImpactDirection = Vector2.zero;
        LastBreakDirection = Vector2.zero;

        GameplayVisualUtility.RestoreFromPool(gameObject, allColliders, allRenderers);
    }
}
