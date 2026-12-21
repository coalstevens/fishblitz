using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(ChatBubbleFrame))]
public sealed class BoxRequestView : MonoBehaviour
{
    [SerializeField] private BoxRequestSlot[] _slots = new BoxRequestSlot[6];
    [SerializeField, Min(0.01f)] private float _reflowSeconds = 0.2f;
    [SerializeField, Min(0f)] private float _gapPixels = 8f;
    [SerializeField, Min(0)] private int _singleItemRightPaddingPixels = 3;
    [SerializeField, Min(0)] private int _contentLeftShiftPixels = 1;
    private ChatBubbleFrame _frame;
    private readonly Vector2[] _positions = new Vector2[6];
    private readonly Vector2[] _from = new Vector2[6];
    private readonly Vector2[] _targets = new Vector2[6];
    private Vector2 _size, _fromSize, _targetSize;
    private float _rightPadding, _fromRightPadding, _targetRightPadding;
    private float _layoutAge;
    private bool _hasLayout, _shown;
    private int _visibleCount;
    public bool HasCompletionAnimations
    {
        get { foreach (var slot in _slots) if (slot.IsAnimating) return true; return false; }
    }
    public int VisibleCount => _visibleCount;
    public void SetAlpha(float alpha) => Frame.SetLifetimeAlpha(alpha);
    private ChatBubbleFrame Frame => _frame != null ? _frame : (_frame = GetComponent<ChatBubbleFrame>());

    private void Awake()
    {
        _frame = GetComponent<ChatBubbleFrame>();
        Assert.AreEqual(6, _slots.Length);
        foreach (var slot in _slots) Assert.IsNotNull(slot);
    }

    public void Sync(BoxData data, WeightyObjectStack contents, bool reset = false)
    {
        bool changed = reset;
        for (int i = 0; i < _slots.Length; i++)
        {
            var request = i < data.RequiredObjects.Count ? data.RequiredObjects[i] : null;
            int count = 0;
            if (request != null)
                foreach (var item in contents.StoredObjects) if (item.Type == request.Type) count++;
            changed |= _slots[i].Sync(request != null ? request.Type : null,
                request != null ? request.Quantity - count : 0, reset);
        }
        if (changed || !_hasLayout) Reflow(reset || !_hasLayout);
    }

    public void Show(Transform viewer)
    {
        if (!_shown) Frame.CaptureSide(viewer);
        _shown = true;
        Frame.SetLifetimeAlpha(1f);
        Advance(0f);
    }

    private void Reflow(bool immediate)
    {
        _visibleCount = 0;
        Vector2 cell = Vector2.zero;
        foreach (var slot in _slots)
            if (slot.IsShown) { _visibleCount++; cell = Vector2.Max(cell, slot.SizePixels); }
        cell = new Vector2(Mathf.Ceil(cell.x / 2f) * 2f, Mathf.Ceil(cell.y / 2f) * 2f);
        int columns = Mathf.Min(3, _visibleCount);
        int rows = Mathf.CeilToInt(_visibleCount / 3f);
        Vector2 content = new Vector2(columns * cell.x + Mathf.Max(0, columns - 1) * _gapPixels,
            rows * cell.y + Mathf.Max(0, rows - 1) * _gapPixels);
        _fromSize = _size;
        _targetSize = Frame.Measure(content);
        _fromRightPadding = _rightPadding;
        _targetRightPadding = _visibleCount == 1 ? _singleItemRightPaddingPixels : 0f;
        _targetSize.x += _targetRightPadding;
        _layoutAge = 0f;
        int index = 0;
        for (int i = 0; i < _slots.Length; i++)
        {
            _from[i] = _positions[i];
            if (!_slots[i].IsShown) continue;
            int column = index % 3, row = index / 3;
            _targets[i] = new Vector2(-content.x * 0.5f + cell.x * 0.5f + column * (cell.x + _gapPixels),
                content.y * 0.5f - cell.y * 0.5f - row * (cell.y + _gapPixels));
            index++;
        }
        _hasLayout = true;
        if (immediate)
        {
            _size = _fromSize = _targetSize;
            _rightPadding = _fromRightPadding = _targetRightPadding;
            for (int i = 0; i < _slots.Length; i++) _positions[i] = _from[i] = _targets[i];
            _layoutAge = _reflowSeconds;
        }
    }

    private void LateUpdate() => Advance(Time.deltaTime);

    public void Advance(float deltaTime)
    {
        bool removed = false;
        foreach (var slot in _slots) removed |= slot.Advance(deltaTime);
        if (removed) Reflow(false);
        _layoutAge += Mathf.Max(0f, deltaTime);
        float t = Mathf.Clamp01(_layoutAge / _reflowSeconds);
        t = 1f - Mathf.Pow(1f - t, 3f);
        _size = Vector2.Lerp(_fromSize, _targetSize, t);
        _rightPadding = Mathf.Round(Mathf.Lerp(_fromRightPadding, _targetRightPadding, t));
        if (_visibleCount == 0) { Frame.Hide(); return; }
        Frame.Render(_size);
        for (int i = 0; i < _slots.Length; i++)
        {
            if (!_slots[i].IsShown) continue;
            _positions[i] = Vector2.Lerp(_from[i], _targets[i], t);
            Vector2 pixel = new Vector2(Mathf.Round(_positions[i].x), Mathf.Round(_positions[i].y));
            // Grow the right margin, not both margins by recentering the entry. Keep half-pixel
            // compensation outside grid rounding so an odd padding count stays exactly asymmetric.
            Vector2 contentCentre = Frame.FrameRect.center
                - Vector2.right * ((_rightPadding * 0.5f + _contentLeftShiftPixels) / 32f);
            _slots[i].transform.localPosition = (Vector3)(contentCentre + pixel / 32f) + Vector3.down / 32f;
        }
    }

    private void OnDisable()
    {
        _shown = false;
        foreach (var slot in _slots) if (slot != null) slot.FinishAnimation();
        _hasLayout = false;
        Frame.Hide();
    }
}
