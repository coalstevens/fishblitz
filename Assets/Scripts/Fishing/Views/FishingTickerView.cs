using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Reusable ticker HUD and world-anchored hook callout; presentation never advances the timing model.</summary>
public sealed class FishingTickerView : MonoBehaviour
{
    [Header("Authored renderers")]
    [SerializeField] private SpriteRenderer _frame;
    [SerializeField] private SpriteRenderer _frameRight;
    [SerializeField] private SpriteRenderer _frameFill;
    [SerializeField] private SpriteRenderer _timer;
    [SerializeField] private SpriteRenderer _cursor;
    [SerializeField] private SpriteRenderer _fill;
    [SerializeField] private SpriteRenderer _leftCap;
    [SerializeField] private SpriteRenderer _rightCap;
    [Header("Hook callout")]
    [SerializeField] private SpriteRenderer _hook;
    [SerializeField] private Animator _hookAnimator;
    [SerializeField] private AnimationClip _hookClip;
    [SerializeField] private Vector2 _hookOffset = new Vector2(0.85f, 0.15f);
    [Header("Region palettes")]
    [SerializeField] private Sprite _armedCap;
    [SerializeField] private Sprite _armedFill;
    [SerializeField] private Sprite _disabledCap;
    [SerializeField] private Sprite _disabledFill;
    [Header("Layout (world units / native pixels)")]
    [SerializeField, Min(0.1f)] private float _frameWidth = 5f;
    [SerializeField, Min(0f)] private float _trackInsetPixels = 5f;
    [SerializeField] private float _trackYPixels = 3f;
    [SerializeField] private float _timerYPixels = -5.5f;
    [SerializeField, Min(1f)] private float _timerHeightPixels = 2f;
    [SerializeField, Min(0f)] private float _timerInsetPixels = 13f;
    [Header("Intro")]
    [SerializeField, Min(0.01f)] private float _expandDuration = 0.3f;
    [SerializeField, Min(0.01f)] private float _fadeDuration = 0.1f;
    [SerializeField, Min(0f)] private float _rise = 0.15f;

    private float _elapsed;
    private Vector3 _restPosition;
    private Vector3 _hookPosition;
    private bool _hasRestPosition;
    private bool _intro;
    private float IntroStart => _hookClip.length * 0.75f;
    public bool IsReady => !_intro || _elapsed >= IntroStart + _expandDuration;
    public bool IsHookPlaying => _intro && _elapsed < _hookClip.length;

    private void Awake()
    {
        Assert.IsNotNull(_frame);
        Assert.IsNotNull(_frameRight);
        Assert.IsNotNull(_frameFill);
        Assert.IsNotNull(_timer);
        Assert.IsNotNull(_cursor);
        Assert.IsNotNull(_fill);
        Assert.IsNotNull(_leftCap);
        Assert.IsNotNull(_rightCap);
        Assert.IsNotNull(_hook);
        Assert.IsNotNull(_hookAnimator);
        Assert.IsNotNull(_hookClip);
        Assert.IsNotNull(_armedCap);
        Assert.IsNotNull(_armedFill);
        Assert.IsNotNull(_disabledCap);
        Assert.IsNotNull(_disabledFill);
        CacheRestPosition();
    }

    private void CacheRestPosition()
    {
        if (_hasRestPosition) return;
        _restPosition = transform.localPosition;
        _hasRestPosition = true;
    }

    public void SetVisible(bool visible)
    {
        CacheRestPosition();
        if (!visible)
        {
            transform.localPosition = _restPosition;
            _intro = false;
            _elapsed = 0f;
            _hook.enabled = false;
        }
        gameObject.SetActive(visible);
    }

    public void BeginIntro(Vector3 fishPosition)
    {
        SetVisible(true);
        _hookPosition = fishPosition + (Vector3)_hookOffset;
        _elapsed = 0f;
        _intro = true;
        // Drive the authored Animator from the same scaled clock as the intro, not a second automatic clock.
        _hookAnimator.speed = 0f;
        _hookAnimator.Play(0, 0, 0f);
        _hookAnimator.Update(0f);
    }

    /// <returns>Only time after the intro completes, so a long frame cannot consume the intro twice.</returns>
    public float AdvancePresentation(float deltaTime)
    {
        if (deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime)) return 0f;
        if (!_intro) return deltaTime;
        float before = Mathf.Max(0f, _elapsed - IntroStart - _expandDuration);
        _elapsed += deltaTime;
        return Mathf.Max(0f, _elapsed - IntroStart - _expandDuration) - before;
    }

    public void Render(TickerPhase phase, float modelLength)
    {
        CacheRestPosition();
        float age = _intro ? _elapsed - IntroStart : _expandDuration;
        float progress = Mathf.Clamp01(age / _expandDuration);
        float expansion = 1f - Mathf.Pow(1f - progress, 3f);
        float alpha = Mathf.Clamp01(age / _fadeDuration);
        transform.localPosition = _restPosition + Vector3.down * (_rise * (1f - expansion));
        float ppu = _frame.sprite.pixelsPerUnit;
        float capWidth = Width(_frame.sprite);
        float middleWidth = PixelWidth(Mathf.Max(0f, _frameWidth - 2f * capWidth) * expansion, ppu);
        _frame.transform.localPosition = Vector3.left * ((middleWidth + capWidth) * 0.5f);
        _frameRight.transform.localPosition = -_frame.transform.localPosition;
        _frameFill.transform.localScale = new Vector3(middleWidth / Width(_frameFill.sprite), 1f, 1f);
        SetAppearance(_frame, alpha);
        SetAppearance(_frameRight, alpha);
        SetAppearance(_frameFill, alpha, middleWidth > 0f);

        float timerWidth = PixelWidth(Mathf.Max(0f, _frameWidth - 2f * _timerInsetPixels / ppu) * expansion, ppu);
        float remaining = phase.RemainingFraction;
        float remainingWidth = PixelWidth(timerWidth * remaining, ppu);
        _timer.transform.localPosition = new Vector3((remainingWidth - timerWidth) * 0.5f, _timerYPixels / ppu, 0f);
        _timer.transform.localScale = new Vector3(remainingWidth / Width(_timer.sprite),
            _timerHeightPixels / ppu / (_timer.sprite.rect.height / _timer.sprite.pixelsPerUnit), 1f);
        _timer.color = new Color(195f / 255f, 195f / 255f, 195f / 255f, alpha);
        _timer.enabled = alpha > 0f && remaining > 0f && timerWidth > 0f;

        _fill.sortingOrder = Mathf.Min(_leftCap.sortingOrder, _rightCap.sortingOrder) - 1;
        _fill.sprite = phase.IsArmed ? _armedFill : _disabledFill;
        _leftCap.sprite = _rightCap.sprite = phase.IsArmed ? _armedCap : _disabledCap;
        float travelWidth = _frameWidth - 2f * _trackInsetPixels / ppu - Width(_cursor.sprite);
        float scale = travelWidth / modelLength;
        float width = phase.TargetWidth * scale;
        float targetCapWidth = Width(_leftCap.sprite);
        Assert.IsTrue(width >= 2f * targetCapWidth, "Ticker region must fit both native-width caps.");
        Vector3 centre = Vector3.up * (_trackYPixels / ppu);
        _leftCap.transform.localPosition = centre + Vector3.left * ((width - targetCapWidth) * 0.5f);
        _rightCap.transform.localPosition = centre + Vector3.right * ((width - targetCapWidth) * 0.5f);
        _fill.transform.localPosition = centre;
        // Cover the exact model gap with whole pixels; the native caps hide the subpixel overlap.
        _fill.transform.localScale = new Vector3(PixelWidth(Mathf.Max(0f, width - 2f * targetCapWidth), ppu) / Width(_fill.sprite), 1f, 1f);
        _cursor.transform.localPosition = centre + Vector3.right * (phase.CursorX * scale);
        SetAppearance(_cursor, 1f, IsReady);
        SetAppearance(_fill, 1f, IsReady);
        SetAppearance(_leftCap, 1f, IsReady);
        SetAppearance(_rightCap, 1f, IsReady);

        _hook.enabled = IsHookPlaying;
        if (_hook.enabled)
        {
            _hookAnimator.Play(0, 0, _elapsed / _hookClip.length);
            _hookAnimator.Update(0f);
            _hook.transform.position = _hookPosition;
        }
    }

    private static void SetAppearance(SpriteRenderer renderer, float alpha, bool visible = true)
    {
        renderer.color = new Color(1f, 1f, 1f, alpha);
        renderer.enabled = visible && alpha > 0f;
    }

    private static float PixelWidth(float width, float ppu) => Mathf.Ceil(width * ppu - 0.00001f) / ppu;
    private static float Width(Sprite sprite) => sprite.rect.width / sprite.pixelsPerUnit;
}
