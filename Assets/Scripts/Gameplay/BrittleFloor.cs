using UnityEngine;

/// <summary>
/// Brittle Flagstone (World 1 signature): safely walkable at Tier 1 (Drift),
/// but shatters into break particles and returns to pool / deactivates when crossed at Tier 2+,
/// leaving an open walkable floor cell behind.
/// </summary>
public class BrittleFloor : MazeTile
{
    [Tooltip("Crossing at or above this tier shatters the floor.")]
    [SerializeField] private VelocityTier shatterTier = VelocityTier.Cruise;

    [Tooltip("Optional floor visual disabled when the floor shatters.")]
    [SerializeField] private GameObject intactVisual;

    [Tooltip("Legacy pit collider field kept disabled so shattered cells become open walkable floor.")]
    [SerializeField] private Collider2D pitCollider;

    [Tooltip("Subtle camera shake emitted when this floor shatters (if InteractionEffectPlayer does not supply one).")]
    [SerializeField, Min(0f)] private float shatterShakeForce = 0.12f;

    public bool IsShattered { get; private set; }

    public event System.Action<BrittleFloor> OnShattered;

    private Collider2D entryTriggerCollider;
    private Renderer[] allRenderers;
    private InteractionEffectPlayer interactionEffectPlayer;

    protected override void Awake()
    {
        base.Awake();
        EnsureCaches();
    }

    private void EnsureCaches()
    {
        if (entryTriggerCollider == null)
            entryTriggerCollider = GetComponent<Collider2D>();

        // Guard against legacy prefab mis-wiring where pitCollider pointed at the trigger entry collider itself.
        if (pitCollider != null && (pitCollider == entryTriggerCollider || pitCollider.isTrigger))
            pitCollider = null;

        if (pitCollider != null)
            pitCollider.enabled = false;

        if (entryTriggerCollider != null)
        {
            entryTriggerCollider.isTrigger = true;
            entryTriggerCollider.enabled = true;
        }

        if (allRenderers == null || allRenderers.Length == 0)
            allRenderers = GetComponentsInChildren<Renderer>(true);

        if (interactionEffectPlayer == null)
            interactionEffectPlayer = GetComponent<InteractionEffectPlayer>();
    }

    protected override void OnPlayerEnter(PlayerMovement player)
    {
        if (IsShattered) return;

        if (player.CurrentTier < shatterTier)
        {
            RaisePlayerInteracted(InteractionKind.Crack, player.CurrentDirection);
            return;
        }

        Shatter(player.CurrentDirection);
    }

    private void Shatter(Vector2 direction)
    {
        if (IsShattered) return;
        EnsureCaches();
        IsShattered = true;

        Vector3 breakCenter = ResolveVisualWorldCenter();
        RaisePlayerInteracted(InteractionKind.Break, direction);

        if (interactionEffectPlayer == null || !interactionEffectPlayer.HasConfiguredEffectFor(InteractionKind.Break))
            PlayerImpactFeedback.SpawnFallbackBreakEffect(breakCenter, direction);

        if (shatterShakeForce > 0f
            && CinemachineCameraShake2D.Instance != null
            && (interactionEffectPlayer == null || !interactionEffectPlayer.HasConfiguredShake))
        {
            Vector2 shakeDir = direction != Vector2.zero ? direction : Vector2.down;
            CinemachineCameraShake2D.Instance.ShakeCamera(shakeDir, shatterShakeForce);
        }

        if (entryTriggerCollider != null)
            entryTriggerCollider.enabled = false;

        if (pitCollider != null)
            pitCollider.enabled = false;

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

        OnShattered?.Invoke(this);
        ObjectPoolManager.ReturnOrDeactivate(gameObject);
    }

    public override void ResetTile()
    {
        EnsureCaches();
        IsShattered = false;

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

        if (entryTriggerCollider != null)
        {
            entryTriggerCollider.isTrigger = true;
            entryTriggerCollider.enabled = true;
        }

        if (pitCollider != null)
            pitCollider.enabled = false;
    }
}
