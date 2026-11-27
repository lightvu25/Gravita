using System;
using UnityEngine;

/// <summary>
/// Cracked Masonry block: a solid obstacle that behaves as a normal wall
/// for Tier 1–2 impacts, but is destroyed instantly by a Tier 3 Kinetic Ram
/// dash (the player keeps moving through the rubble).
///
/// The collider sits on the wall layer so PlayerMovement's cast detects it
/// as a stopper; the tier check happens at the moment of impact.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class CrackedBlock : MonoBehaviour, ICrushable, IPlayerInteractable
{
    /// <summary>Fired whenever any CrackedBlock is smashed across the active level.</summary>
    public static event Action<CrackedBlock> OnAnyBroken;

    [Tooltip("Minimum velocity tier needed to smash through this block.")]
    [SerializeField] private VelocityTier requiredTier = VelocityTier.KineticRam;

    [Tooltip("Optional visual swapped off when the block breaks.")]
    [SerializeField] private GameObject intactVisual;

    public bool IsBroken { get; private set; }
    public Vector3 LastBreakWorldPosition { get; private set; }
    public Vector2 LastBreakDirection { get; private set; }
    public bool HasCustomBreakEffect =>
        interactionEffectPlayer != null && interactionEffectPlayer.HasConfiguredEffectFor(InteractionKind.Break);

    /// <summary>Fired when the block is smashed by a Kinetic Ram dash.</summary>
    public event Action<CrackedBlock> OnBroken;

    /// <summary>Fired when the player interacts with (breaks) this block (<see cref="IPlayerInteractable"/>).</summary>
    public event Action<InteractionContext> OnPlayerInteracted;

    private Renderer cachedRenderer;
    private Renderer[] allRenderers;
    private Collider2D cachedCollider;
    private Collider2D[] allColliders;
    private InteractionEffectPlayer interactionEffectPlayer;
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
        if (interactionEffectPlayer == null)
            interactionEffectPlayer = GetComponent<InteractionEffectPlayer>();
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
        if (cachedRenderer == null)
            cachedRenderer = GetComponentInChildren<Renderer>();

        if (cachedRenderer != null && cachedRenderer.enabled && cachedRenderer.gameObject.activeInHierarchy)
            return cachedRenderer.bounds.center;

        if (cachedCollider != null && cachedCollider.enabled && cachedCollider.gameObject.activeInHierarchy)
            return cachedCollider.bounds.center;

        return transform.position;
    }

    /// <summary>Smashes the block: spawns break VFX, disables colliders & visuals, and returns to pool/deactivates.</summary>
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

        OnPlayerInteracted?.Invoke(new InteractionContext(InteractionKind.Break, breakCenter, lastImpactDirection));
        OnBroken?.Invoke(this);
        OnAnyBroken?.Invoke(this);

        if (allColliders != null)
        {
            for (int i = 0; i < allColliders.Length; i++)
            {
                if (allColliders[i] != null)
                    allColliders[i].enabled = false;
            }
        }

        if (intactVisual != null)
            intactVisual.SetActive(false);

        if (allRenderers != null)
        {
            for (int i = 0; i < allRenderers.Length; i++)
            {
                if (allRenderers[i] != null)
                    allRenderers[i].enabled = false;
            }
        }

        ObjectPoolManager.ReturnOrDeactivate(gameObject);
    }

    /// <summary>Restores the block for a level reset or pool reuse.</summary>
    public void ResetBlock()
    {
        EnsureCaches();
        IsBroken = false;
        lastImpactDirection = Vector2.zero;
        LastBreakDirection = Vector2.zero;

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (intactVisual != null)
            intactVisual.SetActive(true);

        if (allRenderers != null)
        {
            for (int i = 0; i < allRenderers.Length; i++)
            {
                if (allRenderers[i] != null)
                    allRenderers[i].enabled = true;
            }
        }

        if (allColliders != null)
        {
            for (int i = 0; i < allColliders.Length; i++)
            {
                if (allColliders[i] != null)
                    allColliders[i].enabled = true;
            }
        }
    }
}
