using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Reusable frame for non-dialogue content. Owners supply size/lifetime; overlap supplies a separate multiplier.</summary>
public sealed class ChatBubbleFrame : MonoBehaviour, IPlayerOcclusionVisual
{
    [SerializeField] private SpriteRenderer[] _pieces = new SpriteRenderer[9];
    [SerializeField] private SpriteRenderer _tail;
    [SerializeField] private SpriteRenderer _bottomAfterTail;
    [SerializeField] private BoxCollider2D _sensor;
    [SerializeField] private ReduceOpacityWhenPlayerBehind _fade;
    [SerializeField] private PixelTextRenderer[] _texts = new PixelTextRenderer[0];
    [SerializeField] private SpriteRenderer[] _icons = new SpriteRenderer[0];
    [SerializeField] private Vector2Int _paddingPixels = new Vector2Int(6, 4);
    [SerializeField] private int _bottomPixels = 8;
    private bool _flipped;
    private float _alpha = 1f;
    private float _occlusion = 1f;
    public Rect FrameRect { get; private set; }
    public float DisplayAlpha => _alpha * _occlusion;
    public bool IsVisible { get; private set; }

    private void Awake()
    {
        Assert.AreEqual(9, _pieces.Length);
        foreach (var piece in _pieces) Assert.IsNotNull(piece);
        Assert.IsNotNull(_tail); Assert.IsNotNull(_bottomAfterTail);
        Assert.IsNotNull(_sensor); Assert.IsNotNull(_fade);
    }

    public void CaptureSide(Transform viewer)
    {
        _flipped = viewer != null && viewer.root != transform.root && viewer.position.x < transform.position.x;
    }

    public Vector2 Measure(Vector2 contentPixels) => ChatBubbleGeometry.Measure(contentPixels, _paddingPixels, _pieces, _tail);

    public void Render(Vector2 outerPixels)
    {
        IsVisible = true;
        foreach (var piece in _pieces) piece.enabled = true;
        _tail.enabled = _bottomAfterTail.enabled = true;
        outerPixels = new Vector2(Mathf.Round(outerPixels.x), Mathf.Round(outerPixels.y));
        outerPixels = Vector2.Max(outerPixels, Measure(Vector2.zero));
        FrameRect = ChatBubbleGeometry.Position(outerPixels, _pieces, _tail, _flipped, 2f, 0f, _bottomPixels, out float inset);
        ChatBubbleGeometry.Draw(_pieces, _tail, _bottomAfterTail, FrameRect, inset, 2f);
        if (_sensor.offset != FrameRect.center || _sensor.size != FrameRect.size)
        {
            _sensor.offset = FrameRect.center; _sensor.size = FrameRect.size;
            _fade.InvalidateOverlap();
        }
        if (!_sensor.enabled) _fade.InvalidateOverlap();
        _sensor.enabled = _fade.enabled = true;
        ApplyAlpha();
    }

    public void SetLifetimeAlpha(float alpha) { _alpha = Mathf.Clamp01(alpha); ApplyAlpha(); }
    public void SetOcclusionOpacity(float opacity) { _occlusion = Mathf.Clamp01(opacity); ApplyAlpha(); }

    private void ApplyAlpha()
    {
        foreach (var piece in _pieces) Tint(piece);
        Tint(_tail); Tint(_bottomAfterTail);
        foreach (var icon in _icons) Tint(icon);
        foreach (var text in _texts) if (text != null) text.OpacityMultiplier = DisplayAlpha;

        void Tint(SpriteRenderer renderer)
        {
            if (renderer == null) return;
            Color color = renderer.color; color.a = DisplayAlpha; renderer.color = color;
        }
    }

    public void Hide()
    {
        IsVisible = false;
        foreach (var piece in _pieces) if (piece != null) piece.enabled = false;
        if (_tail != null) _tail.enabled = false;
        if (_bottomAfterTail != null) _bottomAfterTail.enabled = false;
        if (_sensor != null) _sensor.enabled = false;
        if (_fade != null) _fade.enabled = false;
        SetOcclusionOpacity(1f);
    }

    private void OnDisable() => Hide();
}
