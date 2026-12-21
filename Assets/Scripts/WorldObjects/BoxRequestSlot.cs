using UnityEngine;
using UnityEngine.Assertions;

/// <summary>One reusable request entry. Completion animation is transient; remaining count comes from box records.</summary>
public sealed class BoxRequestSlot : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _icon;
    [SerializeField] private PixelTextRenderer _quantity;
    [SerializeField, Min(0.01f)] private float _bloomSeconds = 0.12f;
    [SerializeField, Min(0.01f)] private float _shrinkSeconds = 0.2f;
    [SerializeField, Min(1f)] private float _bloomScale = 1.18f;
    private WeightyObjectType _type;
    private int _remaining = -1;
    private float _age = -1f;
    public Vector2 SizePixels { get; private set; }
    public bool IsAnimating => _age >= 0f;
    public bool IsShown => _type != null && (_remaining > 0 || IsAnimating);
    public int Remaining => _remaining;

    private void Awake()
    {
        Assert.IsNotNull(_icon);
        Assert.IsNotNull(_quantity);
    }

    public bool Sync(WeightyObjectType type, int remaining, bool reset)
    {
        remaining = Mathf.Max(0, remaining);
        if (!reset && type == _type && remaining == _remaining) return false;
        bool complete = !reset && type == _type && _remaining > 0 && remaining == 0;
        Vector2 previousSize = SizePixels;
        _type = type; _remaining = remaining;
        if (reset || !complete) _age = -1f;
        if (type != null)
        {
            _icon.sprite = type.NSCarry;
            _quantity.Text = remaining.ToString();
            if (!_quantity.HasVisibleGlyphs) _quantity.Rebuild();
            Measure();
        }
        if (complete)
        {
            _age = 0f;
            // Reserve the old cell until the flourish ends; the temporary zero must not resize the frame.
            SizePixels = previousSize;
        }
        transform.localScale = Vector3.one;
        gameObject.SetActive(IsShown);
        return true;
    }

    private void Measure()
    {
        var sprite = _icon.sprite;
        float fit = Mathf.Min(1f, 24f / Mathf.Max(sprite.rect.width, sprite.rect.height));
        Vector2 iconPixels = new Vector2(Mathf.Ceil(sprite.rect.width * fit), Mathf.Ceil(sprite.rect.height * fit));
        _icon.transform.localScale = new Vector3(iconPixels.x / (sprite.bounds.size.x * 32f), iconPixels.y / (sprite.bounds.size.y * 32f), 1f);
        Bounds text = _quantity.VisualBounds;
        SizePixels = new Vector2(iconPixels.x + 4f + Mathf.Ceil(text.size.x * 32f), Mathf.Max(iconPixels.y, Mathf.Ceil(text.size.y * 32f)));
        Vector3 centre = new Vector3((-SizePixels.x + iconPixels.x) / 64f, 0f, 0f);
        _icon.transform.localPosition = centre - Vector3.Scale(sprite.bounds.center, _icon.transform.localScale);
        _quantity.transform.localPosition = new Vector3((-SizePixels.x * 0.5f + iconPixels.x + 4f) / 32f - text.min.x, -text.center.y, 0f);
    }

    public bool Advance(float deltaTime)
    {
        if (!IsAnimating) return false;
        _age += Mathf.Max(0f, deltaTime);
        float scale;
        if (_age < _bloomSeconds)
        {
            float t = _age / _bloomSeconds;
            scale = Mathf.Lerp(1f, _bloomScale, 1f - Mathf.Pow(1f - t, 3f));
        }
        else
        {
            float t = Mathf.Clamp01((_age - _bloomSeconds) / _shrinkSeconds);
            scale = _bloomScale * (1f - t * t);
        }
        transform.localScale = Vector3.one * scale;
        if (_age < _bloomSeconds + _shrinkSeconds) return false;
        FinishAnimation();
        return true;
    }

    public void FinishAnimation()
    {
        _age = -1f;
        transform.localScale = Vector3.one;
        gameObject.SetActive(IsShown);
    }
}
