using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Authored player-relative timing HUD; maps model units into the frame's native-pixel channel.</summary>
public sealed class FishingTickerView : MonoBehaviour
{
    [Header("Authored renderers")]
    [SerializeField] private SpriteRenderer _frame;
    [SerializeField] private SpriteRenderer _cursor;
    [SerializeField] private SpriteRenderer _fill;
    [SerializeField] private SpriteRenderer _leftCap;
    [SerializeField] private SpriteRenderer _rightCap;
    [Header("Region palettes")]
    [SerializeField] private Sprite _armedCap;
    [SerializeField] private Sprite _armedFill;
    [SerializeField] private Sprite _disabledCap;
    [SerializeField] private Sprite _disabledFill;
    [SerializeField, Min(0f)] private float _trackInsetPixels = 5f;

    private void Awake()
    {
        Assert.IsNotNull(_frame);
        Assert.IsNotNull(_cursor);
        Assert.IsNotNull(_fill);
        Assert.IsNotNull(_leftCap);
        Assert.IsNotNull(_rightCap);
        Assert.IsNotNull(_armedCap);
        Assert.IsNotNull(_armedFill);
        Assert.IsNotNull(_disabledCap);
        Assert.IsNotNull(_disabledFill);
    }

    public void SetVisible(bool visible) => gameObject.SetActive(visible);

    public void Render(TickerPhase phase, float modelLength)
    {
        _fill.sprite = phase.IsArmed ? _armedFill : _disabledFill;
        _leftCap.sprite = _rightCap.sprite = phase.IsArmed ? _armedCap : _disabledCap;
        float travelWidth = Width(_frame.sprite) - 2f * _trackInsetPixels / _frame.sprite.pixelsPerUnit - Width(_cursor.sprite);
        float scale = travelWidth / modelLength;
        float width = phase.TargetWidth * scale;
        float capWidth = Width(_leftCap.sprite);
        Assert.IsTrue(width >= 2f * capWidth, "Ticker region must fit both native-width caps.");
        Vector3 centre = _frame.transform.localPosition;
        _leftCap.transform.localPosition = centre + Vector3.left * ((width - capWidth) * 0.5f);
        _rightCap.transform.localPosition = centre + Vector3.right * ((width - capWidth) * 0.5f);
        _fill.transform.localPosition = centre;
        _fill.transform.localScale = new Vector3(Mathf.Max(0f, width - 2f * capWidth) / Width(_fill.sprite), 1f, 1f);
        _cursor.transform.localPosition = centre + Vector3.right * (phase.CursorX * scale);
    }

    private static float Width(Sprite sprite) => sprite.rect.width / sprite.pixelsPerUnit;
}
