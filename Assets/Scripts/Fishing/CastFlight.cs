using System;
using UnityEngine;

/// <summary>Visual-only 2.5D flight: horizontal drag, ballistic height and optional ground-plane steering.</summary>
public sealed class CastFlight
{
    public float Duration { get; }
    public float Drag { get; }
    public float Gravity { get; }
    public Vector3 ReleaseVelocity { get; }
    private readonly Vector3 _start;
    private readonly Vector3 _end;
    private readonly Vector3 _steering;

    public CastFlight(Vector3 origin, Vector3 start, Vector3 end, Vector3 releaseVelocity,
        float power, float gravity = 32f, float shortCastGravityMultiplier = 1.5f)
    {
        if (!(gravity > 0f) || float.IsInfinity(gravity)
            || !(shortCastGravityMultiplier >= 1f) || float.IsInfinity(shortCastGravityMultiplier))
            throw new ArgumentException("Invalid cast flight gravity.");
        _start = start;
        _end = end;
        ReleaseVelocity = releaseVelocity;
        float height = Mathf.Max(0f, start.y - origin.y);
        float targetGravity = gravity * Mathf.Lerp(shortCastGravityMultiplier, 1f, Mathf.Clamp01(power));
        float riseSpeed = releaseVelocity.y;
        float duration = (riseSpeed + Mathf.Sqrt(riseSpeed * riseSpeed + 2f * targetGravity * height)) / targetGravity;
        Vector3 groundTravel = end - new Vector3(start.x, origin.y, start.z);
        float speed = Mathf.Max(0.01f, Mathf.Abs(releaseVelocity.x));
        // Leave room for non-negative drag even on long throws. No release-speed scaling.
        duration = Mathf.Max(0.1f, duration, groundTravel.magnitude / speed * 1.05f);
        Duration = duration;
        Gravity = 2f * (height + riseSpeed * Duration) / (Duration * Duration);

        // For sideways casts this solves the exact horizontal displacement. For casts
        // across the sprite's throw direction, brake first and steer the ground path.
        float forwardDistance = groundTravel.x * Mathf.Sign(releaseVelocity.x);
        float dragDistance = forwardDistance > 0.001f ? forwardDistance : groundTravel.magnitude;
        double lo = 0d;
        double hi = speed / Math.Max(0.001d, dragDistance);
        for (int i = 0; i < 48; i++)
        {
            double mid = (lo + hi) * 0.5d;
            if (speed * DragIntegral(mid, Duration) > dragDistance) lo = mid;
            else hi = mid;
        }
        Drag = (float)((lo + hi) * 0.5d);
        _steering = groundTravel - Vector3.right * (releaseVelocity.x * (float)DragIntegral(Drag, Duration));
    }

    public Vector3 Evaluate(float seconds)
    {
        if (seconds <= 0f) return _start;
        if (seconds >= Duration) return _end;
        float u = seconds / Duration;
        // Zero derivative at both ends: steering never changes the measured release velocity
        // or the downward arrival velocity. No per-frame physics integration or allocations.
        float steer = u * u * (3f - 2f * u);
        return _start + Vector3.right * (ReleaseVelocity.x * (float)DragIntegral(Drag, seconds))
            + Vector3.up * (ReleaseVelocity.y * seconds - 0.5f * Gravity * seconds * seconds)
            + _steering * steer;
    }

    private static double DragIntegral(double drag, double seconds)
    {
        double x = drag * seconds;
        // Avoid cancellation near zero drag (including the no-drag limit).
        return Math.Abs(x) < 0.00001d
            ? seconds * (1d - x * 0.5d + x * x / 6d)
            : (1d - Math.Exp(-x)) / drag;
    }
}
