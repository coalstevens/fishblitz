using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Presentation only: three seconds visible, then one-second unscaled fade.</summary>
public sealed class StoveFuelBar : MonoBehaviour
{
    private FireWorldObject _owner;
    private SpriteRenderer _background;
    private SpriteRenderer _fill;
    private float _width, _height, _offset;
    private float _revealedAt = float.NegativeInfinity;

    public static StoveFuelBar Create(FireWorldObject owner, SpriteRenderer style, float height)
    {
        Assert.IsNotNull(owner);
        Assert.IsNotNull(style);
        Assert.IsNotNull(style.sprite);
        var root = new GameObject("Fuel bar");
        root.transform.SetParent(owner.transform, false);
        var bar = root.AddComponent<StoveFuelBar>();
        bar._owner = owner;
        bar._width = style.sprite.bounds.size.x;
        bar._height = style.sprite.bounds.size.y;
        bar._offset = height;
        bar._background = bar.Strip(style, "Background", 1);
        bar._fill = bar.Strip(style, "Fuel", 2);
        bar.Hide();
        return bar;
    }

    private SpriteRenderer Strip(SpriteRenderer style, string label, int order)
    {
        var strip = new GameObject(label).AddComponent<SpriteRenderer>();
        strip.transform.SetParent(transform, false);
        strip.sprite = style.sprite;
        strip.sharedMaterial = style.sharedMaterial;
        strip.sortingLayerID = style.sortingLayerID;
        strip.sortingOrder = style.sortingOrder + order;
        return strip;
    }

    public void Reveal() { _revealedAt = Time.unscaledTime; LateUpdate(); }
    public void Hide()
    {
        _revealedAt = float.NegativeInfinity;
        if (_background != null) _background.enabled = false;
        if (_fill != null) _fill.enabled = false;
    }

    private void LateUpdate()
    {
        if (_owner == null) return;
        float alpha = Mathf.Clamp01(1f - Mathf.Max(0f, Time.unscaledTime - _revealedAt - 3f));
        var process = _owner.SavedState;
        bool visible = alpha > 0f && process.RemainingMinutes > 0 && _owner.isActiveAndEnabled;
        _background.enabled = _fill.enabled = visible;
        if (!visible) return;
        transform.position = _owner.transform.position + Vector3.up * _offset;
        transform.rotation = Quaternion.identity;
        var scale = _owner.transform.lossyScale;
        transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(scale.y)), 1f);
        _background.color = new Color(0.15f, 0.1f, 0.04f, alpha);
        _fill.color = new Color(1f, 0.75f, 0.25f, alpha);
        SetWidth(_background, _width);
        SetWidth(_fill, _width * Mathf.Clamp01((float)process.RemainingMinutes / process.TotalDuration));
    }

    private void SetWidth(SpriteRenderer strip, float width)
    {
        var bounds = strip.sprite.bounds;
        var scale = new Vector3(width / bounds.size.x, _height / bounds.size.y, 1f);
        strip.transform.localScale = scale;
        strip.transform.localPosition = new Vector3(-_width * 0.5f, -_height * 0.5f, 0f) - Vector3.Scale(bounds.min, scale);
    }
    private void OnDisable() => Hide();
}
