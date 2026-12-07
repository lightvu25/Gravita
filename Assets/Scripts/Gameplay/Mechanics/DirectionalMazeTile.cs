using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Shared base class for cardinal directional <see cref="MazeTile"/>s
/// (<see cref="VectorPad"/>, <see cref="VectorLauncher"/>).
/// Unifies Inspector direction configuration, sprite-facing-aware visual rotation
/// (safely preserving child target world positions when rotating the root Transform),
/// and directional Gizmo rendering.
/// </summary>
public abstract class DirectionalMazeTile : MazeTile, ICellInteraction
{
    [Header("Direction")]
    [FormerlySerializedAs("postLandingDirection")]
    [Tooltip("Configured cardinal direction for this tile.")]
    [SerializeField] private CardinalDirection direction = CardinalDirection.Up;

    [Header("Visuals (Optional)")]
    [Tooltip("Transform rotated to face the resolved direction.")]
    [SerializeField] private Transform directionalVisual;

    [SerializeField] private bool autoRotateVisual = true;

    [Tooltip("Direction the unrotated sprite art points at Z = 0.")]
    [SerializeField] private CardinalDirection defaultSpriteFacing = CardinalDirection.Up;

    public abstract int Priority { get; }

    public CardinalDirection Direction => direction;
    public Vector2 OutgoingVector => CardinalDirectionUtil.ToVector2(direction);
    public Transform DirectionalVisual => directionalVisual;
    public CardinalDirection DefaultSpriteFacing => defaultSpriteFacing;

    /// <summary>
    /// Optional child Transform whose world position must stay fixed when
    /// <see cref="directionalVisual"/> rotates (e.g. <see cref="VectorLauncher.LandingTarget"/>
    /// when <see cref="directionalVisual"/> points to the root Transform).
    /// </summary>
    protected virtual Transform PreservedWorldPositionChild => null;

    /// <summary>
    /// Returns the world-space cardinal vector that <see cref="directionalVisual"/> should point toward.
    /// Defaults to <see cref="OutgoingVector"/>.
    /// </summary>
    protected virtual Vector2 ResolveVisualDirectionVector() => OutgoingVector;

    protected override void Awake()
    {
        base.Awake();
        ApplyVisualRotation();
    }

    protected virtual void OnValidate()
    {
        ApplyVisualRotation();
    }

    public void SetDirection(CardinalDirection newDirection)
    {
        direction = newDirection;
        ApplyVisualRotation();
    }

    public virtual bool BlocksEntryFrom(Vector2 incomingDirection) => false;

    public abstract CellOutcome ResolveAtCenter(PlayerMovement player, Vector2 incomingDirection);

    public void ApplyVisualRotation()
    {
        if (!autoRotateVisual || directionalVisual == null)
            return;

        Vector2 resolvedDir = ResolveVisualDirectionVector();
        if (resolvedDir.sqrMagnitude <= 0.0001f)
            return;

        CardinalDirection facing = CardinalDirectionUtil.FromVector2(resolvedDir);
        float targetAngle = CardinalDirectionUtil.ToZAngleDegrees(facing, defaultSpriteFacing);
        Quaternion targetRotation = Quaternion.Euler(0f, 0f, targetAngle);

        Transform preservedChild = PreservedWorldPositionChild;
        bool shouldPreserveChild = preservedChild != null
            && preservedChild != directionalVisual
            && preservedChild.IsChildOf(directionalVisual);

        Vector3 savedWorldPos = shouldPreserveChild ? preservedChild.position : Vector3.zero;
        directionalVisual.localRotation = targetRotation;

        if (shouldPreserveChild)
            preservedChild.position = savedWorldPos;
    }

#if UNITY_EDITOR
    protected static void DrawDirectionArrowGizmo(
        Vector3 start,
        Vector3 tip,
        Vector3 direction,
        float headLength,
        Color color)
    {
        Gizmos.color = color;
        Gizmos.DrawLine(start, tip);

        Vector3 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.up;
        Vector3 perp = new Vector3(-dir.y, dir.x, 0f) * (headLength * 0.85f);
        Gizmos.DrawLine(tip, tip - dir * headLength + perp);
        Gizmos.DrawLine(tip, tip - dir * headLength - perp);
    }
#endif
}
