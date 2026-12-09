using UnityEngine;

/// <summary>
/// Exit tile marking the goal of a maze level.
/// Implements <see cref="ICellInteraction"/> so the sliding player glides at normal full
/// speed into the exact cell center, halts cleanly in place, triggers goal feedback/haptics,
/// and notifies the parent <see cref="LevelRoot"/> to start the Goal cutscene immediately.
/// </summary>
public class LevelExit : MazeTile, ICellInteraction
{
    [Tooltip("Optional id if a layout ever needs multiple exits.")]
    [SerializeField] private string exitId;

    public string ExitId => exitId;
    public int Priority => CellInteractionPriority.Goal;

    private LevelRoot levelRoot;
    private bool triggered;

    protected override void Awake()
    {
        base.Awake();
        levelRoot = GetComponentInParent<LevelRoot>();
    }

    public bool BlocksEntryFrom(Vector2 incomingDirection) => false;

    public CellOutcome ResolveAtCenter(PlayerMovement player, Vector2 incomingDirection)
    {
        if (triggered || player == null)
            return CellOutcome.Stop(requireFreshInput: false);

        player.HaltAt(InteractionCellCenter, requireFreshInput: false);
        TriggerExit(player, incomingDirection);
        return CellOutcome.Stop(requireFreshInput: false);
    }

    protected override void OnTriggerEnter2D(Collider2D other)
    {
        if (triggered || other == null)
            return;

        PlayerMovement player = other.GetComponentInParent<PlayerMovement>();
        if (player == null || player.IsPhasing || player.IsMoving)
            return;

        // Stationary fallback (e.g. spawn/teleport directly onto Goal) — ignore adjacent-cell edge grazing.
        float maxRadius = InteractionCellSize * 0.45f;
        if ((InteractionCellCenter - (Vector2)player.transform.position).sqrMagnitude > maxRadius * maxRadius)
            return;

        player.HaltAt(InteractionCellCenter, requireFreshInput: false);
        TriggerExit(player, Vector2.zero);
    }

    private void TriggerExit(PlayerMovement player, Vector2 direction)
    {
        if (triggered)
            return;

        triggered = true;
        RaisePlayerInteracted(InteractionKind.Exit, direction);

        if (levelRoot == null)
            levelRoot = GetComponentInParent<LevelRoot>();

        levelRoot?.NotifyExitReached(this);
    }

    /// <summary>Re-arms the exit for a level reset.</summary>
    public void ResetExit()
    {
        triggered = false;
    }

    public override void ResetTile()
    {
        ResetExit();
    }
}
