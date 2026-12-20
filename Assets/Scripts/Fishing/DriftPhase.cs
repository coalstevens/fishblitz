using System;

/// <summary>The Drift: one-axis bobber movement and perpendicular fish passes, independent of Unity/input/art.</summary>
public sealed class DriftPhase
{
    public float Minimum { get; }
    public float Maximum { get; }
    public float Bobber { get; private set; }
    public float BobberVelocity { get; private set; }
    public bool HasFish { get; private set; }
    public float FishAlong { get; private set; }
    public float FishAcross { get; private set; }
    private readonly float _bobberSpeed;
    private readonly float _bobberAcceleration;
    private readonly float _bobberRadius;
    private readonly float _fishHalfLength;
    private readonly float _fishHalfWidth;
    private float _fishStart;
    private float _fishEnd;
    private float _fishVelocity;

    public DriftPhase(float waterMinimum, float waterMaximum, float bobberRadius,
        float bobberSpeed, float fishLength, float fishWidth, float bankClearance = -1f, float? initialBobber = null,
        float bobberAcceleration = 0f)
    {
        // Collider-derived bounds may already include clearance; legacy callers inset by radius.
        if (bankClearance == -1f) bankClearance = bobberRadius;
        if (!Finite(bankClearance) || bankClearance < 0f || !Finite(waterMinimum) || !Finite(waterMaximum) || !Positive(bobberRadius)
            || !Positive(bobberSpeed) || !Positive(fishLength) || !Positive(fishWidth)
            || !Finite(bobberAcceleration) || bobberAcceleration < 0f
            || waterMaximum - waterMinimum <= bankClearance * 2f)
            throw new ArgumentException("Invalid bobber bounds, movement speed or silhouette size.");
        Minimum = waterMinimum + bankClearance;
        Maximum = waterMaximum - bankClearance;
        Bobber = initialBobber ?? (Minimum + Maximum) * 0.5f;
        if (!Finite(Bobber) || Bobber < Minimum || Bobber > Maximum)
            throw new ArgumentException("Bobber landing must be inside the drift bounds.");
        _bobberRadius = bobberRadius;
        _bobberSpeed = bobberSpeed;
        _bobberAcceleration = bobberAcceleration;
        _fishHalfLength = fishLength * 0.5f;
        _fishHalfWidth = fishWidth * 0.5f;
    }

    public void Advance(float input, float deltaTime)
    {
        if (!Positive(deltaTime)) return;
        if (!Finite(input)) input = 0f;
        input = Math.Max(-1f, Math.Min(1f, input));
        float targetVelocity = input * _bobberSpeed;
        float displacement;
        if (_bobberAcceleration == 0f) // Legacy callers may opt out of acceleration.
        {
            BobberVelocity = targetVelocity;
            displacement = BobberVelocity * deltaTime;
        }
        else
        {
            // Integrate the ramp and remaining constant-speed segment exactly.
            float rampTime = Math.Min(deltaTime, Math.Abs(targetVelocity - BobberVelocity) / _bobberAcceleration);
            float acceleration = Math.Sign(targetVelocity - BobberVelocity) * _bobberAcceleration;
            displacement = BobberVelocity * rampTime + 0.5f * acceleration * rampTime * rampTime;
            BobberVelocity += acceleration * rampTime;
            displacement += targetVelocity * (deltaTime - rampTime);
        }
        Bobber = Math.Max(Minimum, Math.Min(Maximum, Bobber + displacement));
        if ((Bobber <= Minimum && BobberVelocity < 0f) || (Bobber >= Maximum && BobberVelocity > 0f))
            BobberVelocity = 0f;
        if (!HasFish) return;
        FishAcross += _fishVelocity * deltaTime;
        if ((_fishVelocity > 0f && FishAcross > _fishEnd)
            || (_fishVelocity < 0f && FishAcross < _fishEnd))
            HasFish = false;
    }

    public bool TrySpawnFish(float along, float acrossStart, float acrossEnd, float speed)
    {
        if (HasFish || !Finite(along) || along < Minimum || along > Maximum || !Positive(speed)
            || !Finite(acrossStart) || !Finite(acrossEnd)
            || !((acrossStart < 0f && acrossEnd > 0f) || (acrossStart > 0f && acrossEnd < 0f)))
            return false;
        FishAlong = along;
        FishAcross = acrossStart;
        _fishStart = acrossStart;
        _fishEnd = acrossEnd;
        _fishVelocity = acrossEnd > acrossStart ? speed : -speed;
        HasFish = true;
        return true;
    }

    // Distance-based time envelope: no extra timers, frame-partition independent in either direction.
    // Short passes fade to a lower peak instead of popping between overlapping fades.
    public float GetFishOpacity(float fadeDuration)
    {
        if (!HasFish) return 0f;
        if (!Positive(fadeDuration)) return 1f;
        float fadeDistance = Math.Abs(_fishVelocity) * fadeDuration;
        float edgeDistance = Math.Min(Math.Abs(FishAcross - _fishStart), Math.Abs(_fishEnd - FishAcross));
        float t = Math.Max(0f, Math.Min(1f, edgeDistance / fadeDistance));
        return t * t * (3f - 2f * t);
    }

    // Prototype hit area: fish ellipse expanded by bobber radius. No physics/colliders.
    public bool CanHook()
    {
        if (!HasFish) return false;
        float along = (Bobber - FishAlong) / (_fishHalfWidth + _bobberRadius);
        float across = FishAcross / (_fishHalfLength + _bobberRadius);
        return along * along + across * across <= 1f;
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool Positive(float value) => Finite(value) && value > 0f;
}
