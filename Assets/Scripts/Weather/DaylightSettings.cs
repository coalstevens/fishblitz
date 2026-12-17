using UnityEngine;

[CreateAssetMenu(fileName = "DaylightSettings", menuName = "Weather/Daylight Settings")]
public sealed class DaylightSettings : ScriptableObject
{
    [SerializeField, Min(1)] private int _lightUpdateIntervalGameMins = 1;
    [Header("Daytime and Nighttime")]
    [SerializeField, Min(0f)] private float _dayLightIntensity = 1f;
    [SerializeField, Min(0f)] private float _nightLightIntensity = 0.08f;
    [SerializeField] private Color _dayTimeLight = new Color(1f, 254f / 255f, 250f / 255f);
    [SerializeField] private Color _nightTimeLight = new Color(227f / 255f, 233f / 255f, 1f);
    [SerializeField] private Color _rainOverlay = new Color(0.8f, 0.8f, 1f);

    [Header("Sunrise and Sunset (ordered within one day)")]
    [SerializeField, Range(0f, 24f)] private float _sunriseStartHour24h = 6f;
    [SerializeField, Range(0f, 24f)] private float _sunriseEndHour24h = 10f;
    [SerializeField, Range(0f, 24f)] private float _sunsetStartHour24h = 18f;
    [SerializeField, Range(0f, 24f)] private float _sunsetEndHour24h = 22f;
    [SerializeField] private Gradient _sunrise = new Gradient();
    [SerializeField] private Gradient _sunset = new Gradient();

    public int UpdateIntervalGameMinutes => Mathf.Max(1, _lightUpdateIntervalGameMins);

    // Pure evaluation: all lights use the same clock/weather input, without mutating this asset.
    public void Evaluate(float hour24h, bool raining, out float intensity, out Color color)
    {
        float hour = Mathf.Repeat(hour24h, 24f);
        if (hour >= _sunriseStartHour24h && hour < _sunriseEndHour24h)
        {
            float t = Mathf.InverseLerp(_sunriseStartHour24h, _sunriseEndHour24h, hour);
            intensity = Mathf.Lerp(_nightLightIntensity, _dayLightIntensity, t);
            color = _sunrise.Evaluate(t);
        }
        else if (hour >= _sunsetStartHour24h && hour < _sunsetEndHour24h)
        {
            float t = Mathf.InverseLerp(_sunsetStartHour24h, _sunsetEndHour24h, hour);
            intensity = Mathf.Lerp(_dayLightIntensity, _nightLightIntensity, t);
            color = _sunset.Evaluate(t);
        }
        else
        {
            bool daytime = hour >= _sunriseEndHour24h && hour < _sunsetStartHour24h;
            intensity = daytime ? _dayLightIntensity : _nightLightIntensity;
            color = daytime ? _dayTimeLight : _nightTimeLight;
        }
        if (raining) color *= _rainOverlay;
    }

    private void OnValidate()
    {
        const float minimumTwilightHours = 1f / 60f;
        _sunriseStartHour24h = Mathf.Clamp(_sunriseStartHour24h, 0f, 24f - 2f * minimumTwilightHours);
        _sunriseEndHour24h = Mathf.Clamp(_sunriseEndHour24h,
            _sunriseStartHour24h + minimumTwilightHours, 24f - minimumTwilightHours);
        _sunsetStartHour24h = Mathf.Clamp(_sunsetStartHour24h, _sunriseEndHour24h, 24f - minimumTwilightHours);
        _sunsetEndHour24h = Mathf.Clamp(_sunsetEndHour24h, _sunsetStartHour24h + minimumTwilightHours, 24f);
    }
}
