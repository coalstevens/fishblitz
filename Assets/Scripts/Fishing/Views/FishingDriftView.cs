using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Permanent player child; bobber/fish receive world positions, independent of player movement.</summary>
public sealed class FishingDriftView : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _bobber;
    [SerializeField] private SpriteRenderer _water;
    [SerializeField] private SpriteRenderer _silhouette;
    [SerializeField] private FishingLineView _line;
    [Header("String sag")]
    [SerializeField, Min(0f)] private float _lineSagPerUnit = 0.03f;
    [SerializeField, Min(0f)] private float _lineMaximumSag = 0.25f;

    public Sprite BobberSprite => _bobber.sprite;
    // Authored silhouette scale drives both its rendering and gameplay footprint/hook ellipse.
    public Vector2 SilhouetteSize => Vector2.Scale(_silhouette.sprite.bounds.size, _silhouette.transform.localScale);

    private void Awake()
    {
        Assert.IsNotNull(_bobber);
        Assert.IsNotNull(_water);
        Assert.IsNotNull(_silhouette);
        Assert.IsNotNull(_line);
    }

    public void SetVisible(bool visible)
    {
        if (!visible)
        {
            _line.SetVisible(false);
            _water.enabled = false;
        }
        gameObject.SetActive(visible);
    }

    public void SetFishDirection(bool forward) => _silhouette.flipX = !forward;
    public void HideFish() => _silhouette.gameObject.SetActive(false);

    public void HoldHookedFish(Vector3 position)
    {
        _bobber.enabled = false;
        _water.enabled = false;
        _line.SetVisible(false);
        _silhouette.transform.position = position;
    }

    public void RenderFish(bool visible, Vector3 position, bool horizontalControl, float opacity)
    {
        _silhouette.gameObject.SetActive(visible);
        if (!visible) return;
        _silhouette.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, horizontalControl ? 90f : 0f));
        Color color = _silhouette.color;
        // Renderer tint/maximum alpha stay prefab-authored; fade changes only runtime alpha.
        if (!_hasFishColor) { _fishColor = color; _hasFishColor = true; }
        color.a = _fishColor.a * Mathf.Clamp01(opacity);
        _silhouette.color = color;
    }

    private bool _hasFishColor;
    private Color _fishColor;

    public void RenderBobber(Vector3 position, float radius, Vector3 lineStart, bool onWater = true)
    {
        // Water art shares the bobber's authored canvas origin as a zero-offset child.
        _bobber.enabled = true;
        _water.enabled = onWater;
        float scale = radius * 2f / BobberSprite.bounds.size.x;
        _bobber.transform.localScale = Vector3.one * scale;
        _bobber.transform.rotation = Quaternion.identity;
        Vector2 offset = (Vector2)BobberSprite.bounds.center * scale;
        _bobber.transform.position = position - new Vector3(offset.x, offset.y, 0f);
        Bounds bounds = _bobber.bounds;
        float pixelHeight = bounds.size.y / BobberSprite.rect.height;
        Vector3 end = new Vector3(bounds.center.x, bounds.max.y - pixelHeight * 0.5f, bounds.center.z);
        float sag = Mathf.Min(_lineMaximumSag, Vector2.Distance(lineStart, end) * _lineSagPerUnit);
        _line.SetVisible(true);
        _line.Refresh(lineStart, end, sag);
    }
}
