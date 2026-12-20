using System;

/// <summary>Pure cast charge/range rules. Landing validation and flight presentation belong to FishingGame.</summary>
public sealed class CastPhase
{
    public float ChargeDuration { get; }
    public float MinimumDistance { get; }
    public float MaximumDistance { get; }
    public float HeldSeconds { get; private set; }
    public float Power => Math.Min(1f, HeldSeconds / ChargeDuration);
    public float Distance => MinimumDistance + (MaximumDistance - MinimumDistance) * Power;

    public CastPhase(float chargeDuration = 1f, float minimumDistance = 1f, float maximumDistance = 8f)
    {
        if (!Finite(chargeDuration) || chargeDuration <= 0f || !Finite(minimumDistance)
            || minimumDistance <= 0f || !Finite(maximumDistance) || maximumDistance < minimumDistance)
            throw new ArgumentException("Invalid cast charge time or distance limits.");
        ChargeDuration = chargeDuration;
        MinimumDistance = minimumDistance;
        MaximumDistance = maximumDistance;
    }

    public void SetHeldTime(float seconds)
    {
        if (!Finite(seconds)) return;
        HeldSeconds = Math.Max(0f, Math.Min(ChargeDuration, seconds));
    }

    // The landing must remain exactly where released: never clamp/snap it to water or range.
    public bool TryLimitSpan(float origin, float landing, float waterMinimum, float waterMaximum,
        out float minimum, out float maximum)
    {
        minimum = Math.Max(waterMinimum, origin - MaximumDistance);
        maximum = Math.Min(waterMaximum, origin + MaximumDistance);
        return Finite(origin) && Finite(landing) && Finite(waterMinimum) && Finite(waterMaximum)
            && Finite(minimum) && Finite(maximum)
            && maximum > minimum && landing >= minimum && landing <= maximum;
    }

    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
}
