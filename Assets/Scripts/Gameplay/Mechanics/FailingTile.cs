using System;
using UnityEngine;
using UnityEngine.Serialization;

public enum FailingTileState
{
    Intact     = 0,
    Warning    = 1,
    Collapsing = 2,
    Collapsed  = 3,
}

/// <summary>
/// Failing Tile: structural station floor that destabilizes when Subject G-0 enters it
/// (or when triggered by a <see cref="BreachSequencer"/> event via <see cref="ISwitchable"/>).
///
/// Approved rules (D3):
///   - Arms on enter -> Warning (0.6 s) -> Collapsing (0.3 s) -> Collapsed (spawns break particle &amp; hides to ObjectPool).
///   - Driven strictly by <see cref="LevelClock"/> so delayed collapse can never fire
///     after death, level restart, or scene teardown.
/// </summary>
public class FailingTile : MazeTile, ICellInteraction, ILevelClockListener, ISwitchable
{
    public event Action<FailingTileState> OnStateChanged;

    [Header("Collapse Timing")]
    [SerializeField, Min(0.05f)] private float warningDuration = 0.6f;
    [SerializeField, Min(0.05f)] private float collapseDuration = 0.3f;

    [Header("Sprite Visuals (Pre-wired on Prefab)")]
    [HideInInspector]
    [SerializeField] private Hazard collapsedPitHazard;

    [FormerlySerializedAs("fallbackSpriteRenderer")]
    [Tooltip("SpriteRenderer displaying this tile's state (auto-resolved if left empty).")]
    [SerializeField] private SpriteRenderer spriteRenderer;

    [Tooltip("Optional sprite displayed when Intact.")]
    [SerializeField] private Sprite intactSprite;

    [Tooltip("Optional sprite displayed during Warning countdown.")]
    [SerializeField] private Sprite warningSprite;

    [Tooltip("Optional sprite displayed right before Collapsing.")]
    [SerializeField] private Sprite collapsingSprite;

    [Header("Fallback State Tints (Used when State Sprites are Unassigned)")]
    [SerializeField] private Color intactTint = new Color(0.55f, 0.72f, 0.85f, 0.9f);
    [SerializeField] private Color warningTint = new Color(1f, 0.72f, 0.18f, 1f);
    [SerializeField] private Color collapsingTint = new Color(1f, 0.38f, 0.15f, 0.95f);
    [SerializeField] private Color collapsedTint = new Color(0.85f, 0.12f, 0.22f, 1f);

    public int Priority => CellInteractionPriority.FailingTile;
    public FailingTileState State { get; private set; } = FailingTileState.Intact;
    public bool IsArmed => isArmed;
    public bool IsPowered => isArmed;

    private Sprite defaultBaseSprite;
    private LevelRoot levelRoot;
    private Collider2D entryTriggerCollider;
    private Renderer[] allRenderers;
    private bool isArmed;
    private float armedAtClockTime;
    private float latestClockTime;

    protected override void Awake()
    {
        base.Awake();
        EnsureCaches();
        ApplyState(FailingTileState.Intact, force: true);
    }

    private void EnsureCaches()
    {
        if (levelRoot == null)
            levelRoot = GetComponentInParent<LevelRoot>();
        if (entryTriggerCollider == null)
            entryTriggerCollider = GetComponent<Collider2D>();
        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        if (spriteRenderer != null && defaultBaseSprite == null)
            defaultBaseSprite = spriteRenderer.sprite;
        if (allRenderers == null || allRenderers.Length == 0)
            allRenderers = GetComponentsInChildren<Renderer>(true);
    }

    public static FailingTileState EvaluateState(
        bool armed,
        float elapsedSeconds,
        float warningSeconds,
        float collapseSeconds)
    {
        if (!armed)
            return FailingTileState.Intact;

        const float BoundaryEpsilon = 0.0001f;
        float safeWarn = Mathf.Max(0f, warningSeconds);
        float safeCollapse = Mathf.Max(0f, collapseSeconds);

        if (elapsedSeconds + BoundaryEpsilon < safeWarn)
            return FailingTileState.Warning;

        if (elapsedSeconds + BoundaryEpsilon < safeWarn + safeCollapse)
            return FailingTileState.Collapsing;

        return FailingTileState.Collapsed;
    }

    public bool BlocksEntryFrom(Vector2 incomingDirection) => false;

    public CellOutcome ResolveAtCenter(PlayerMovement player, Vector2 incomingDirection)
    {
        if (!isArmed && State == FailingTileState.Intact)
        {
            ArmNow();
        }
        return CellOutcome.Continue();
    }

    /// <summary>Arms the collapse countdown starting at the current <see cref="LevelClock"/> time.</summary>
    public void ArmNow()
    {
        if (isArmed) return;

        if (levelRoot == null)
            levelRoot = GetComponentInParent<LevelRoot>();

        float now = levelRoot != null ? levelRoot.Clock.Time : latestClockTime;
        isArmed = true;
        armedAtClockTime = now;
        RaisePlayerInteracted(InteractionKind.Crack, Vector2.zero);
        ApplyState(EvaluateState(true, 0f, warningDuration, collapseDuration), force: false);
    }

    public void SetPowered(bool powered)
    {
        if (powered)
            ArmNow();
        else
            ResetTile();
    }

    public void TogglePowered()
    {
        SetPowered(!isArmed);
    }

    public void ResetSwitchState()
    {
        ResetTile();
    }

    public void OnLevelClockTick(float levelTime, float deltaTime)
    {
        if (IsHaltedForDeath)
            return;

        latestClockTime = levelTime;
        if (!isArmed || State == FailingTileState.Collapsed)
            return;

        float elapsed = Mathf.Max(0f, levelTime - armedAtClockTime);
        FailingTileState next = EvaluateState(true, elapsed, warningDuration, collapseDuration);
        ApplyState(next, force: false);
    }

    public bool IsHaltedForDeath { get; private set; }

    public void HaltForPlayerDeath()
    {
        IsHaltedForDeath = true;
    }

    public void RestoreAfterRevive()
    {
        IsHaltedForDeath = false;
    }

    public void OnLevelClockReset()
    {
        ResetTile();
    }

    public override void ResetTile()
    {
        EnsureCaches();
        IsHaltedForDeath = false;
        isArmed = false;
        armedAtClockTime = 0f;
        latestClockTime = 0f;

        GameplayVisualUtility.RestoreFromPool(gameObject, entryTriggerCollider, allRenderers);
        if (entryTriggerCollider != null)
            entryTriggerCollider.isTrigger = true;

        ApplyState(FailingTileState.Intact, force: true);
    }

    private void ApplyState(FailingTileState next, bool force)
    {
        if (!force && State == next)
            return;

        EnsureCaches();
        State = next;

        if (collapsedPitHazard != null)
            collapsedPitHazard.gameObject.SetActive(false);

        if (next == FailingTileState.Collapsed)
        {
            RaisePlayerInteracted(InteractionKind.Break, Vector2.zero);
            OnStateChanged?.Invoke(next);
            GameplayVisualUtility.HideAndReturnToPool(gameObject, entryTriggerCollider, allRenderers);
            return;
        }

        if (entryTriggerCollider != null)
            entryTriggerCollider.enabled = true;

        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
            Sprite chosenSprite = next switch
            {
                FailingTileState.Warning    => warningSprite,
                FailingTileState.Collapsing => collapsingSprite,
                _                           => intactSprite,
            };
            Color fallbackTint = next switch
            {
                FailingTileState.Warning    => warningTint,
                FailingTileState.Collapsing => collapsingTint,
                FailingTileState.Collapsed  => collapsedTint,
                _                           => intactTint,
            };
            GameplayVisualUtility.ApplySpriteOrTint(spriteRenderer, chosenSprite, defaultBaseSprite, fallbackTint);
        }

        OnStateChanged?.Invoke(next);
    }
}
