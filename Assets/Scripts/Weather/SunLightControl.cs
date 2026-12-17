using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(Light2D))]
public class SunLightControl : MonoBehaviour
{
    [SerializeField] private DaylightSettings _settings;
    [SerializeField, Min(0f)] private float _intensityMultiplier = 1f;

    private Light2D _light;
    private GameClock _clock;
    private float _intensity;
    private bool _isFaded;
    private Coroutine _fadeRoutine;
    private Action _unsubscribeRain;

    // Unfaded daylight target, including this light's authored multiplier.
    public float Intensity => _intensity;
    public Color LightColor => _light.color;

    private void Awake()
    {
        _light = GetComponent<Light2D>();
        Assert.IsNotNull(_settings);
    }

    private void Start()
    {
        // Wait until every Awake has run before resolving the scene clock.
        _clock = GameClock.Instance;
        Assert.IsNotNull(_clock);
        Subscribe();
    }

    private void OnEnable()
    {
        if (_clock != null) Subscribe();
    }

    private void Subscribe()
    {
        _clock.OnGameMinuteTick += OnMinuteChange;
        _unsubscribeRain = WorldState.RainState.OnChange((curr, prev) => UpdateLight());
        UpdateLight();
    }

    private void OnDisable()
    {
        if (_clock != null) _clock.OnGameMinuteTick -= OnMinuteChange;
        _unsubscribeRain?.Invoke();
        _unsubscribeRain = null;
        StopFade();
    }

    private void OnMinuteChange()
    {
        // Clock-aligned cadence keeps lights synchronized even when enabled at different times.
        if (_clock.GameMinutesElapsed % _settings.UpdateIntervalGameMinutes != 0) return;
        UpdateLight();
    }

    private void UpdateLight()
    {
        float hour = _clock.GameHour + _clock.GameMinute / 60f;
        _settings.Evaluate(hour, WorldState.RainState.Value != WorldState.RainStates.NoRain,
            out float intensity, out Color color);
        _intensity = intensity * _intensityMultiplier;
        _light.color = color;
        if (_fadeRoutine == null)
            _light.intensity = _isFaded ? 0.005f : _intensity;
    }

    public void FadeOutLight(float duration) => BeginFade(true, duration);
    public void FadeInLight(float duration) => BeginFade(false, duration);

    private void BeginFade(bool fadeOut, float duration)
    {
        StopFade();
        _isFaded = fadeOut;
        if (duration <= 0f)
        {
            _light.intensity = fadeOut ? 0.005f : _intensity;
            return;
        }
        _fadeRoutine = StartCoroutine(FadeLightCoroutine(fadeOut, duration));
    }

    private void StopFade()
    {
        if (_fadeRoutine == null) return;
        StopCoroutine(_fadeRoutine);
        _fadeRoutine = null;
    }

    private IEnumerator FadeLightCoroutine(bool fadeOut, float duration)
    {
        float startIntensity = _light.intensity;
        float elapsedTime = 0f;
        while (elapsedTime < duration)
        {
            elapsedTime += Time.deltaTime;
            _light.intensity = ParabolicInterpolate(startIntensity, fadeOut ? 0.005f : _intensity,
                elapsedTime / duration, false);
            yield return null;
        }
        _light.intensity = fadeOut ? 0.005f : _intensity;
        _fadeRoutine = null;
    }

    public static float ParabolicInterpolate(float a, float b, float t, bool easeIn)
    {
        t = easeIn ? t * t : 1f - (1f - t) * (1f - t);
        return Mathf.Lerp(a, b, t);
    }
}
