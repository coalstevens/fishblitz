using UnityEngine;

/// <summary>Local visual motion only. Keep physics, shadows and orbit anchors on other transforms.</summary>
[DefaultExecutionOrder(-10)]
[DisallowMultipleComponent]
public class VisualBobAndSpin : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _bobAmplitude = 0.05f;
    [SerializeField, Min(0.01f)] private float _bobPeriod = 2f;
    [SerializeField] private float _spinDegreesPerSecond;
    [SerializeField] private float _phaseDegrees;

    private Vector3 _restPosition;
    private Quaternion _restRotation;

    private void Awake()
    {
        _restPosition = transform.localPosition;
        _restRotation = transform.localRotation;
    }

    // Shared scene time keeps phase offsets intact when ammo visuals disappear/reappear.
    private void OnEnable() => ApplyMotion(Time.timeSinceLevelLoad);
    private void Update() => ApplyMotion(Time.timeSinceLevelLoad);

    private void ApplyMotion(float elapsed)
    {
        float phase = _phaseDegrees * Mathf.Deg2Rad;
        float wave = Mathf.Sin(elapsed * (2f * Mathf.PI / Mathf.Max(0.01f, _bobPeriod)) + phase);
        transform.localPosition = _restPosition + Vector3.up * (_bobAmplitude * wave);
        float spin = _spinDegreesPerSecond == 0f ? 0f : elapsed * _spinDegreesPerSecond + _phaseDegrees;
        transform.localRotation = _restRotation * Quaternion.Euler(0f, 0f, spin);
    }

    private void OnDisable()
    {
        transform.localPosition = _restPosition;
        transform.localRotation = _restRotation;
    }
}
