using UnityEngine;

/// <summary>
/// Vector Pad: a floor directional pad that redirects Subject G-0's active slide
/// along its configured <see cref="DirectionalMazeTile.Direction"/> upon reaching the cell centre,
/// preserving accumulated momentum (<see cref="PlayerMovement.TilesTraveled"/>).
///
/// Solid-bound: never phases through walls, only activates while sliding, and
/// participates in <see cref="PlayerMovement"/>'s infinite-loop guard.
/// </summary>
public class VectorPad : DirectionalMazeTile
{
    public override int Priority => CellInteractionPriority.VectorPad;

    public override CellOutcome ResolveAtCenter(PlayerMovement player, Vector2 incomingDirection)
    {
        Vector2 outDir = OutgoingVector;
        Vector2 inDir = CardinalDirectionUtil.SnapToCardinal(incomingDirection);

        // Already moving along this pad's direction: keep sliding without burning a redirect count.
        if (inDir == outDir)
            return CellOutcome.Continue();

        RaisePlayerInteracted(InteractionKind.Deflect, outDir);
        return CellOutcome.Redirect(outDir);
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        Vector3 center = new Vector3(CellCenter.x, CellCenter.y, transform.position.z);
        Vector3 dir3 = (Vector3)OutgoingVector;
        DrawDirectionArrowGizmo(
            center - dir3 * 0.25f,
            center + dir3 * 0.35f,
            dir3,
            headLength: 0.16f,
            new Color(0.2f, 0.92f, 1f, 0.85f));
    }
#endif
}
