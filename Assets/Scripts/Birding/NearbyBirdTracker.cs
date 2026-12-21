using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Samples enabled birds, not trigger contacts. The disabled circle retains authored range.</summary>
[RequireComponent(typeof(CircleCollider2D))]
public class NearbyBirdTracker : MonoBehaviour
{
    [SerializeField, Min(0.02f)] private float _sampleInterval = 0.2f;
    [SerializeField] private int _nearbyBirdsCount;
    private readonly HashSet<BirdBrain> _nearbyBirds = new();
    private BirdBrain _thisBird;
    private CircleCollider2D _range;
    private float _nextSample;
    public CircleCollider2D Range => _range;

    public IReadOnlyCollection<BirdBrain> NearbyBirds
    {
        get
        {
            if (isActiveAndEnabled && Time.time >= _nextSample) Refresh();
            return _nearbyBirds;
        }
    }

    private void Awake()
    {
        _thisBird = GetComponentInParent<BirdBrain>();
        _range = GetComponent<CircleCollider2D>();
        Assert.IsNotNull(_thisBird);
        _range.enabled = false;
    }

    private void OnEnable() => _nextSample = float.NegativeInfinity;
    private void OnDisable()
    {
        _nearbyBirds.Clear();
        _nearbyBirdsCount = 0;
    }

    public void Refresh()
    {
        _nextSample = Time.time + Mathf.Max(0.02f, _sampleInterval);
        _nearbyBirds.Clear();
        Vector2 centre = _range.transform.TransformPoint(_range.offset);
        Vector3 scale = _range.transform.lossyScale;
        float radius = _range.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        foreach (var bird in BirdBrain.ActiveBirds)
        {
            if (bird == null || bird == _thisBird || !bird.isActiveAndEnabled
                || bird.gameObject.scene.GetPhysicsScene2D() != gameObject.scene.GetPhysicsScene2D()) continue;
            if (((Vector2)bird.transform.position - centre).sqrMagnitude <= radius * radius)
                _nearbyBirds.Add(bird);
        }
        _nearbyBirdsCount = _nearbyBirds.Count;
    }
}
