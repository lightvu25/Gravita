using UnityEngine;

/// <summary>
/// Shared, allocation-free helper for gameplay world entities (tiles, blocks, hazards,
/// gates, switches, pickups, exits):
///   - Collider-offset-aware cell center and visual center resolution
///   - Sprite-first state visuals with optional color-tint fallback
///   - Consistent break/hide-to-pool and level-reset restore lifecycle
/// </summary>
public static class GameplayVisualUtility
{
    /// <summary>
    /// Resolves the world-space center of <paramref name="collider"/> taking its local
    /// <see cref="Collider2D.offset"/> into account (required for bottom-pivot sprites).
    /// </summary>
    public static Vector2 ResolveColliderCenter(Transform fallbackTransform, Collider2D collider)
    {
        if (collider != null)
            return collider.transform.TransformPoint(collider.offset);

        return fallbackTransform != null ? (Vector2)fallbackTransform.position : Vector2.zero;
    }

    /// <summary>
    /// Resolves the best world-space visual center from an active renderer, active collider,
    /// collider offset, or transform origin.
    /// </summary>
    public static Vector3 ResolveVisualWorldCenter(Transform fallbackTransform, Renderer renderer, Collider2D collider)
    {
        if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy)
            return renderer.bounds.center;

        if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy)
            return collider.bounds.center;

        if (collider != null)
            return collider.transform.TransformPoint(collider.offset);

        if (renderer != null)
            return renderer.transform.position;

        return fallbackTransform != null ? fallbackTransform.position : Vector3.zero;
    }

    /// <summary>
    /// Array overload of <see cref="ResolveVisualWorldCenter(Transform, Renderer, Collider2D)"/>
    /// for multi-part gameplay entities such as hazards.
    /// </summary>
    public static Vector3 ResolveVisualWorldCenter(Transform fallbackTransform, Renderer[] renderers, Collider2D[] colliders)
    {
        if (renderers != null)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r != null && r.enabled && r.gameObject.activeInHierarchy)
                    return r.bounds.center;
            }
        }

        if (colliders != null)
        {
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider2D c = colliders[i];
                if (c != null && c.enabled && c.gameObject.activeInHierarchy)
                    return c.bounds.center;
            }
        }

        return fallbackTransform != null ? fallbackTransform.position : Vector3.zero;
    }

    /// <summary>
    /// Applies <paramref name="preferredSprite"/> (or <paramref name="fallbackSprite"/>) to
    /// <paramref name="renderer"/> when non-null.
    /// </summary>
    public static void ApplySprite(SpriteRenderer renderer, Sprite preferredSprite, Sprite fallbackSprite)
    {
        if (renderer == null) return;
        Sprite target = preferredSprite != null ? preferredSprite : fallbackSprite;
        if (target != null)
            renderer.sprite = target;
    }

    /// <summary>
    /// Applies a dedicated state <see cref="Sprite"/> at full white tint when assigned,
    /// or restores <paramref name="defaultBaseSprite"/> tinted with <paramref name="fallbackTint"/>.
    /// </summary>
    public static void ApplySpriteOrTint(
        SpriteRenderer renderer,
        Sprite stateSprite,
        Sprite defaultBaseSprite,
        Color fallbackTint)
    {
        if (renderer == null) return;

        if (stateSprite != null)
        {
            renderer.sprite = stateSprite;
            renderer.color = Color.white;
            return;
        }

        if (defaultBaseSprite != null)
            renderer.sprite = defaultBaseSprite;

        renderer.color = fallbackTint;
    }

    public static void SetCollidersEnabled(Collider2D[] colliders, bool enabled)
    {
        if (colliders == null) return;
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
                colliders[i].enabled = enabled;
        }
    }

    public static void SetRenderersEnabled(Renderer[] renderers, bool enabled)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
                renderers[i].enabled = enabled;
        }
    }

    /// <summary>
    /// Standard break/consume teardown: disables colliders and renderers, then returns pooled
    /// instances to <see cref="ObjectPoolManager"/> or deactivates scene-placed instances.
    /// </summary>
    public static void HideAndReturnToPool(GameObject target, Collider2D[] colliders, Renderer[] renderers)
    {
        SetCollidersEnabled(colliders, false);
        SetRenderersEnabled(renderers, false);
        if (target != null)
            ObjectPoolManager.ReturnOrDeactivate(target);
    }

    public static void HideAndReturnToPool(GameObject target, Collider2D primaryCollider, Renderer[] renderers)
    {
        if (primaryCollider != null)
            primaryCollider.enabled = false;
        SetRenderersEnabled(renderers, false);
        if (target != null)
            ObjectPoolManager.ReturnOrDeactivate(target);
    }

    /// <summary>
    /// Standard level-reset / pool-reuse restore: reactivates the GameObject and re-enables
    /// its renderers and colliders.
    /// </summary>
    public static void RestoreFromPool(GameObject target, Collider2D[] colliders, Renderer[] renderers)
    {
        if (target != null && !target.activeSelf)
            target.SetActive(true);
        SetRenderersEnabled(renderers, true);
        SetCollidersEnabled(colliders, true);
    }

    public static void RestoreFromPool(GameObject target, Collider2D primaryCollider, Renderer[] renderers)
    {
        if (target != null && !target.activeSelf)
            target.SetActive(true);
        SetRenderersEnabled(renderers, true);
        if (primaryCollider != null)
            primaryCollider.enabled = true;
    }
}
