using UnityEngine;

/// <summary>One player publishes a short influence history; grass filters bending, not feet position.</summary>
[DisallowMultipleComponent]
public sealed class PlayerGrassInteraction : MonoBehaviour
{
    // Keep in sync with GrassInteraction.hlsl: 24 historical samples plus the live sample.
    private const int HistoryCount = 24;
    private static readonly int SamplesId = Shader.PropertyToID("_GrassInteractionSamples");
    private static readonly int EnabledId = Shader.PropertyToID("_GrassInteractionEnabled");
    private static PlayerGrassInteraction _owner;

    [SerializeField] private Vector2 _feetOffset;
    [SerializeField, Min(0.01f)] private float _radius = 0.75f;
    [SerializeField, Min(0f)] private float _strength = 0.35f;
    [Tooltip("Seconds to reach about 63% of a new bend, or recover by 63%. Higher is slower.")]
    [SerializeField, Range(0.03f, 1f)] private float _bendResponse = 0.25f;

    private readonly Vector4[] _history = new Vector4[HistoryCount];
    private readonly double[] _sampleTimes = new double[HistoryCount];
    private readonly Vector4[] _shaderSamples = new Vector4[HistoryCount + 1];
    private Vector4 _previous;
    private double _previousTime;
    private double _nextSampleTime;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetGlobals()
    {
        _owner = null;
        Shader.SetGlobalFloat(EnabledId, 0f);
    }

    private Vector4 CurrentInfluence()
    {
        var feet = transform.TransformPoint(_feetOffset);
        return new Vector4(feet.x, feet.y, Mathf.Max(0.01f, _radius), Mathf.Max(0f, _strength));
    }

    private void OnEnable()
    {
        double now = Time.timeAsDouble;
        double interval = Mathf.Clamp(_bendResponse, 0.03f, 1f) / 6.0;
        _previous = CurrentInfluence();
        _previousTime = now;
        _nextSampleTime = now + interval;
        for (int i = 0; i < HistoryCount; i++)
        {
            _history[i] = _previous;
            _history[i].w = 0f; // Ease in on enable; never inherit another player's trail.
            _sampleTimes[i] = now - i * interval;
        }
        LateUpdate();
    }

    private void LateUpdate()
    {
        double now = Time.timeAsDouble;
        float response = Mathf.Clamp(_bendResponse, 0.03f, 1f);
        double interval = response / 6.0;
        var current = CurrentInfluence();
        // Fixed-time samples make the recovery duration independent of frame rate.
        // Bound catch-up after a hitch; a teleport must not paint a trail between endpoints.
        bool discontinuity = now - _previousTime > interval * HistoryCount
            || Vector2.Distance(_previous, current) > _radius * 2f;
        if (now - _nextSampleTime > interval * (HistoryCount - 1))
            _nextSampleTime = now - interval * (HistoryCount - 1);
        while (_nextSampleTime <= now)
        {
            System.Array.Copy(_history, 0, _history, 1, HistoryCount - 1);
            System.Array.Copy(_sampleTimes, 0, _sampleTimes, 1, HistoryCount - 1);
            float t = now > _previousTime ? (float)((_nextSampleTime - _previousTime) / (now - _previousTime)) : 1f;
            _history[0] = discontinuity ? current : Vector4.Lerp(_previous, current, t);
            _sampleTimes[0] = _nextSampleTime;
            _nextSampleTime += interval;
        }

        // Integrate exponential weights over each sample's time interval, including
        // the live fraction. This avoids visible stepping at the history sample rate.
        float youngerWeight = 1f;
        float olderWeight = Mathf.Exp(-(float)(now - _sampleTimes[0]) / response);
        _shaderSamples[0] = current;
        _shaderSamples[0].w *= youngerWeight - olderWeight;
        youngerWeight = olderWeight;
        for (int i = 0; i < HistoryCount; i++)
        {
            double olderTime = i + 1 < HistoryCount ? _sampleTimes[i + 1] : _sampleTimes[i] - interval;
            olderWeight = Mathf.Exp(-(float)(now - olderTime) / response);
            _shaderSamples[i + 1] = _history[i];
            _shaderSamples[i + 1].w *= youngerWeight - olderWeight;
            youngerWeight = olderWeight;
        }
        float normalization = 1f / Mathf.Max(0.0001f, 1f - olderWeight);
        for (int i = 0; i < _shaderSamples.Length; i++) _shaderSamples[i].w *= normalization;
        _owner = this;
        Shader.SetGlobalVectorArray(SamplesId, _shaderSamples);
        Shader.SetGlobalFloat(EnabledId, 1f);
        _previous = current;
        _previousTime = now;
    }

    private void OnDisable()
    {
        if (_owner != this) return;
        Shader.SetGlobalFloat(EnabledId, 0f);
        _owner = null;
    }
}
