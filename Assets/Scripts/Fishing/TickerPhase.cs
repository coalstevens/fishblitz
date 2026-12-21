using System;

/// <summary>The Ticker: art/input-independent bounce, targets and countdown. Distances are model units; time is seconds.</summary>
public sealed class TickerPhase
{
    public enum ClickResult { Ignored, Hit, Caught, Missed }

    private readonly float[] _targetWidths;
    private readonly double _length;
    private readonly double _speed;
    private double _phase;
    private double _rearmHalfWidth;
    private readonly double _duration;
    private double _remaining;

    public float CursorX { get; private set; }
    public int Hits { get; private set; }
    public bool IsFinished { get; private set; }
    public bool IsArmed { get; private set; } = true;
    public bool HasTimedOut { get; private set; }
    public float RemainingFraction => (float)(_remaining / _duration);
    public float TargetWidth => _targetWidths[Math.Min(Hits, _targetWidths.Length - 1)];

    public TickerPhase(float length, float speed, float[] targetWidths, float duration = 10f)
    {
        if (!IsPositiveFinite(length) || !IsPositiveFinite(speed) || !IsPositiveFinite(duration)
            || targetWidths == null || targetWidths.Length == 0)
            throw new ArgumentException("Fishing needs positive finite length/speed/duration and target widths.");
        float previous = length;
        foreach (float width in targetWidths)
        {
            if (!IsPositiveFinite(width) || width >= previous)
                throw new ArgumentException("Fishing targets must shrink strictly and fit inside the bar.");
            previous = width;
        }
        _length = length;
        _duration = _remaining = duration;
        _speed = speed;
        _targetWidths = (float[])targetWidths.Clone();
        CursorX = -length * 0.5f;
    }

    public void Advance(float deltaTime)
    {
        if (IsFinished || deltaTime <= 0f || float.IsNaN(deltaTime) || float.IsInfinity(deltaTime)) return;
        // Once this advance expires the timer, subsequent presses are ignored.
        _remaining = Math.Max(0d, _remaining - deltaTime);
        if (_remaining == 0d)
        {
            IsFinished = HasTimedOut = true;
            return;
        }
        double distance = _speed * deltaTime;
        if (!IsArmed)
        {
            // Require motion out of the region that was HIT, not just shrinkage away
            // from the cursor. Track the path so even a whole round trip in one frame rearms.
            double exitDistance = _phase < _length
                ? _rearmHalfWidth - CursorX
                : CursorX + _rearmHalfWidth;
            if (distance > exitDistance) IsArmed = true;
        }
        _phase = (_phase + distance) % (_length * 2d);
        CursorX = (float)((_phase <= _length ? _phase : _length * 2d - _phase) - _length * 0.5d);
    }

    public ClickResult Click()
    {
        if (IsFinished) return ClickResult.Ignored;
        // Off-target clicks always fail, even during the leave-region lockout.
        if (Math.Abs(CursorX) > TargetWidth * 0.5f)
        {
            IsFinished = true;
            return ClickResult.Missed;
        }
        if (!IsArmed) return ClickResult.Ignored;
        _rearmHalfWidth = TargetWidth * 0.5d;
        IsArmed = false;
        Hits++;
        if (Hits < _targetWidths.Length) return ClickResult.Hit;
        IsFinished = true;
        return ClickResult.Caught;
    }

    private static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value);
}
