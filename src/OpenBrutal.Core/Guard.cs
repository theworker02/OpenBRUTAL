namespace OpenBrutal.Core;

public static class Guard
{
    public static void Index(int index, int count)
    {
        if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
    }

    public static nuint AlignUp(nuint size, nuint alignment)
    {
        if (alignment == 0 || (alignment & (alignment - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(alignment), "Alignment must be a power of two.");
        return checked(size + alignment - 1) & ~(alignment - 1);
    }
}

public readonly record struct FrameTime(ulong Frame, TimeSpan Elapsed, TimeSpan Delta);

/// <summary>Fixed-step clock with explicit catch-up limit; callers choose how to handle excess time.</summary>
public sealed class FixedStepClock
{
    private readonly TimeSpan _step;
    private readonly int _maximumSteps;
    private TimeSpan _pending;
    private ulong _frame;
    private TimeSpan _elapsed;
    public TimeSpan Pending => _pending;

    public FixedStepClock(TimeSpan step, int maximumSteps = 8)
    {
        if (step <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(step));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumSteps);
        _step = step;
        _maximumSteps = maximumSteps;
    }

    public int Advance(TimeSpan elapsed, Action<FrameTime> tick)
    {
        ArgumentNullException.ThrowIfNull(tick);
        if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        _pending += elapsed;
        int count = 0;
        while (_pending >= _step && count < _maximumSteps)
        {
            _pending -= _step;
            _elapsed += _step;
            tick(new FrameTime(checked(++_frame), _elapsed, _step));
            count++;
        }
        return count;
    }
}
