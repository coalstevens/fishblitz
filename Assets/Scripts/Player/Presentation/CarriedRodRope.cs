using UnityEngine;

/// <summary>Cosmetic, world-space Verlet string. Segments keep their length but freely fold into slack.</summary>
public sealed class CarriedRodRope
{
    public Vector2[] Points { get; }
    private readonly Vector2[] _previous;
    private readonly float _segmentLength;
    private float _gravity;
    private float _damping;
    private int _iterations;
    private float _bobberInverseMass;
    private float _previousStep;

    public CarriedRodRope(int segments, float length, float gravity, float damping, int iterations, float bobberMass = 15f)
    {
        Points = new Vector2[segments + 1];
        _previous = new Vector2[segments + 1];
        _segmentLength = length / segments;
        SetDynamics(gravity, damping, iterations, bobberMass);
    }

    public void SetDynamics(float gravity, float damping, int iterations, float bobberMass)
    {
        _gravity = Mathf.Max(0f, gravity);
        _damping = Mathf.Max(0f, damping);
        _iterations = Mathf.Clamp(iterations, 8, 128);
        _bobberInverseMass = 1f / Mathf.Max(1f, bobberMass);
    }

    /// <summary>Move both Verlet histories equally: follow an attachment without adding velocity.</summary>
    public void Translate(Vector2 offset)
    {
        for (int i = 0; i < Points.Length; i++)
        {
            Points[i] += offset;
            _previous[i] += offset;
        }
    }

    public void Reset(Vector2 anchor)
    {
        for (int i = 0; i < Points.Length; i++)
            Points[i] = _previous[i] = anchor + Vector2.down * (_segmentLength * i);
        _previousStep = 0f;
    }

    public void Step(Vector2 anchor, float dt)
    {
        if (dt <= 0f) return;
        float timeRatio = _previousStep > 0f ? dt / _previousStep : 1f;
        float retention = Mathf.Exp(-_damping * dt);
        for (int i = 1; i < Points.Length; i++)
        {
            Vector2 current = Points[i];
            Vector2 velocity = (current - _previous[i]) * (timeRatio * retention);
            Points[i] += velocity + Vector2.down * (_gravity * dt * dt);
            _previous[i] = current;
        }
        _previousStep = dt;
        Points[0] = _previous[0] = anchor;
        for (int iteration = 0; iteration < _iterations; iteration++)
        {
            // Alternate sweep direction to reduce constraint bias along the chain.
            for (int j = 0; j < Points.Length - 1; j++)
            {
                int i = iteration % 2 == 0 ? j : Points.Length - 2 - j;
                Vector2 delta = Points[i + 1] - Points[i];
                float distance = delta.magnitude;
                if (distance < 0.000001f) continue;
                float a = i == 0 ? 0f : 1f;
                float b = i + 1 == Points.Length - 1 ? _bobberInverseMass : 1f;
                Vector2 correction = delta * ((distance - _segmentLength) / distance / (a + b));
                Points[i] += correction * a;
                Points[i + 1] -= correction * b;
            }
        }
        // A final anchor-outward projection removes residual stretch under sudden animation/facing
        // changes. Endpoint distance can still shrink freely because the segments can fold.
        for (int i = 0; i < Points.Length - 1; i++)
        {
            Vector2 delta = Points[i + 1] - Points[i];
            Vector2 direction = delta.sqrMagnitude > 0.000000000001f ? delta.normalized : Vector2.down;
            Points[i + 1] = Points[i] + direction * _segmentLength;
        }
    }
}
