using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Nine-piece, 32-PPU dialogue frame fitted to visible glyphs, with a separately anchored tail.</summary>
[RequireComponent(typeof(PixelTextRenderer))]
public sealed class DialogueBubble : MonoBehaviour, IPlayerOcclusionVisual
{
    [Tooltip("Bottom left/middle/right, middle left/centre/right, top left/middle/right.")]
    [SerializeField] private SpriteRenderer[] _pieces = new SpriteRenderer[9];
    [SerializeField] private SpriteRenderer _tail;
    [Tooltip("Second bottom-edge segment; _pieces[1] renders the segment before the tail.")]
    [SerializeField] private SpriteRenderer _bottomAfterTail;
    [Header("Player overlap fade")]
    [SerializeField] private BoxCollider2D _occlusionCollider;
    [SerializeField] private ReduceOpacityWhenPlayerBehind _occlusionFade;
    [SerializeField] private Vector2Int _paddingPixels = new Vector2Int(6, 4);
    [Tooltip("Desired tail tip X relative to the speaker, in art pixels.")]
    [SerializeField] private int _tailXPixels;
    [Tooltip("Tip X within the tail sprite, measured from its left edge.")]
    [SerializeField] private int _tailTipPixels = 2;
    [SerializeField, Min(0)] private int _tailOverlapPixels = 2;
    [Tooltip("Tail anchor horizontal offset and bubble bottom edge relative to the speaker.")]
    [SerializeField] private Vector2Int _bubbleOffsetPixels = new Vector2Int(0, 8);
    private PixelTextRenderer _text;
    private bool _flipTail;
    private const float Ppu = 32f;
    public Rect BubbleRect { get; private set; }

    private void Awake()
    {
        _text = GetComponent<PixelTextRenderer>();
        Assert.AreEqual(9, _pieces.Length);
        foreach (var piece in _pieces) Assert.IsNotNull(piece);
        Assert.IsNotNull(_tail);
        Assert.IsNotNull(_bottomAfterTail);
        Assert.IsNotNull(_occlusionCollider);
        Assert.IsNotNull(_occlusionFade);
    }

    /// <summary>Capture once per posted message, even when replacing it with identical text.</summary>
    public void BeginMessage(Transform viewer)
    {
        // Self-dialogue, missing player and equal X use the authored orientation.
        _flipTail = viewer != null && viewer.root != transform.root && viewer.position.x < transform.position.x;
    }

    private void LateUpdate() => Refresh();

    public void SetOcclusionOpacity(float opacity)
    {
        if (_text == null) _text = GetComponent<PixelTextRenderer>();
        if (_text == null) return;
        _text.OpacityMultiplier = opacity;
        float alpha = _text.Alpha * _text.OpacityMultiplier;
        foreach (var piece in _pieces) Apply(piece);
        Apply(_tail);
        Apply(_bottomAfterTail);

        void Apply(SpriteRenderer renderer)
        {
            if (renderer == null) return;
            Color color = renderer.color;
            color.a = alpha;
            renderer.color = color;
        }
    }

    private void UpdateOcclusionSensor(bool visible)
    {
        if (_occlusionCollider == null || _occlusionFade == null) return;
        if (!visible)
        {
            _occlusionCollider.enabled = false;
            _occlusionFade.enabled = false;
            SetOcclusionOpacity(1f);
            return;
        }
        if (_occlusionCollider.offset != BubbleRect.center || _occlusionCollider.size != BubbleRect.size)
        {
            _occlusionCollider.offset = BubbleRect.center;
            _occlusionCollider.size = BubbleRect.size;
            _occlusionFade.InvalidateOverlap();
        }
        if (!_occlusionCollider.enabled) _occlusionFade.InvalidateOverlap();
        _occlusionCollider.enabled = true;
        _occlusionFade.enabled = true;
    }

    public void Refresh()
    {
        if (_text == null) _text = GetComponent<PixelTextRenderer>();
        if (_pieces.Length != 9 || _tail == null || _bottomAfterTail == null) return;
        foreach (var piece in _pieces) if (piece == null) return;
        bool visible = _text.HasVisibleGlyphs && _text.Alpha > 0f;
        foreach (var piece in _pieces) SetVisible(piece);
        SetVisible(_tail);
        SetVisible(_bottomAfterTail);
        if (!visible)
        {
            UpdateOcclusionSensor(false);
            return;
        }

        // Refit from unshifted glyphs, so rebuilding/changing messages never accumulates offsets.
        _text.SetLayoutOffset(Vector3.zero);
        Bounds bounds = _text.VisualBounds;
        Vector2 size = ChatBubbleGeometry.Measure((Vector2)bounds.size * Ppu, _paddingPixels, _pieces, _tail);
        BubbleRect = ChatBubbleGeometry.Position(size, _pieces, _tail, _flipTail, _tailTipPixels,
            _bubbleOffsetPixels.x + _tailXPixels, _bubbleOffsetPixels.y, out float tailInset);
        UpdateOcclusionSensor(true);
        Vector3 offset = (Vector3)BubbleRect.center - bounds.center;
        offset.x = Mathf.Round(offset.x * Ppu) / Ppu;
        // Optical alignment: text sits one art pixel below the geometric centre.
        offset.y = (Mathf.Round(offset.y * Ppu) - 1f) / Ppu;
        _text.SetLayoutOffset(offset);

        ChatBubbleGeometry.Draw(_pieces, _tail, _bottomAfterTail, BubbleRect, tailInset, _tailOverlapPixels);

        void SetVisible(SpriteRenderer renderer)
        {
            renderer.enabled = visible;
            renderer.color = new Color(1f, 1f, 1f, _text.Alpha * _text.OpacityMultiplier);
        }
    }

    private void OnDisable()
    {
        UpdateOcclusionSensor(false);
        foreach (var piece in _pieces) if (piece != null) piece.enabled = false;
        if (_tail != null) _tail.enabled = false;
        if (_bottomAfterTail != null) _bottomAfterTail.enabled = false;
    }
}
