using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Fits persistent hint text to the shared frame. Lesson owners still control visibility/lifetime.</summary>
[RequireComponent(typeof(ChatBubbleFrame))]
public sealed class TextBubbleView : MonoBehaviour
{
    [SerializeField] private PixelTextRenderer _text;
    private ChatBubbleFrame _frame;
    private void Awake()
    {
        _frame = GetComponent<ChatBubbleFrame>();
        Assert.IsNotNull(_text);
    }
    private void OnEnable()
    {
        if (_frame == null) _frame = GetComponent<ChatBubbleFrame>();
        _frame.CaptureSide(null);
        _frame.SetLifetimeAlpha(1f);
        _text.Rebuild();
        Refresh();
    }
    private void LateUpdate() => Refresh();
    public void Refresh()
    {
        if (_frame == null) _frame = GetComponent<ChatBubbleFrame>();
        if (!_text.HasVisibleGlyphs) { _frame.Hide(); return; }
        Bounds bounds = _text.VisualBounds;
        _frame.Render(_frame.Measure((Vector2)bounds.size * 32f));
        _text.transform.localPosition = (Vector3)_frame.FrameRect.center - bounds.center + Vector3.down / 32f;
    }
}
