using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Fits a root, unrotated Simple sprite to the scene's World collider.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class FitSpriteToWorldBounds : MonoBehaviour
{
    private SpriteRenderer _renderer;

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
    }

    private void Start()
    {
        GameObject world = GameObject.FindGameObjectWithTag("World");
        Collider2D worldCollider = world != null ? world.GetComponent<Collider2D>() : null;
        Assert.IsNotNull(worldCollider);
        Assert.IsNotNull(_renderer.sprite);

        if (worldCollider == null || _renderer.sprite == null)
        {
            DisableOverlay("Needs an active World-tagged object with a Collider2D and an assigned sprite.");
            return;
        }

        if (transform.parent != null || Quaternion.Angle(transform.rotation, Quaternion.identity) > 0.01f
            || _renderer.drawMode != SpriteDrawMode.Simple || _renderer.flipX || _renderer.flipY)
        {
            DisableOverlay("Needs an unparented, unrotated Simple sprite without flipping.");
            return;
        }

        Bounds worldBounds = worldCollider.bounds;
        Bounds spriteBounds = _renderer.sprite.bounds;
        if (worldBounds.size.x <= 0f || worldBounds.size.y <= 0f
            || spriteBounds.size.x <= 0f || spriteBounds.size.y <= 0f)
        {
            DisableOverlay("World collider and sprite must have nonzero XY bounds.");
            return;
        }

        Vector3 scale = new Vector3(
            worldBounds.size.x / spriteBounds.size.x,
            worldBounds.size.y / spriteBounds.size.y,
            1f);
        transform.localScale = scale;

        Vector3 position = transform.position;
        position.x = worldBounds.center.x - spriteBounds.center.x * scale.x;
        position.y = worldBounds.center.y - spriteBounds.center.y * scale.y;
        transform.position = position;
    }

    private void DisableOverlay(string reason)
    {
        Debug.LogError($"FitSpriteToWorldBounds: {reason} Overlay disabled.", this);
        _renderer.enabled = false;
        if (TryGetComponent<CloudShadowCache>(out var cache))
            cache.enabled = false;
        enabled = false;
    }
}
