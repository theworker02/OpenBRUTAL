namespace OpenBrutal.Diagnostics;

public readonly record struct FrameStats(int Count, double MeanMs, double P95Ms, double WorstMs);

/// <summary>Single-threaded rolling frame timings. Readings are milliseconds.</summary>
public sealed class FrameHistory
{
    private readonly double[] _samples;
    private int _count, _next;

    public FrameHistory(int capacity = 120)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _samples = new double[capacity];
    }

    public void Record(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        _samples[_next] = elapsed.TotalMilliseconds;
        _next = (_next + 1) % _samples.Length;
        _count = Math.Min(_count + 1, _samples.Length);
    }

    public FrameStats Summarize()
    {
        if (_count == 0) return default;
        double[] sorted = _samples[.._count];
        Array.Sort(sorted);
        return new(_count, sorted.Average(), sorted[(int)Math.Ceiling(_count * .95) - 1], sorted[^1]);
    }

    public string Plot(double ceilingMs)
    {
        if (!double.IsFinite(ceilingMs) || ceilingMs <= 0) throw new ArgumentOutOfRangeException(nameof(ceilingMs));
        const string scale = " .:-=+*#%@";
        var chars = new char[_count];
        int first = _count == _samples.Length ? _next : 0;
        for (int i = 0; i < chars.Length; i++)
        {
            double fraction = Math.Min(1, _samples[(first + i) % _samples.Length] / ceilingMs);
            chars[i] = scale[(int)Math.Round(fraction * (scale.Length - 1))];
        }
        return new string(chars);
    }
}
