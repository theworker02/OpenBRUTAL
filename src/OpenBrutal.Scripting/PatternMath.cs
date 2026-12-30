namespace OpenBrutal.Scripting;

public sealed partial class BrutalScript
{
    private static double BoxDistance(double x, double y, double halfWidth, double halfHeight)
    {
        if (halfWidth <= 0 || halfHeight <= 0) throw new ArgumentException("Expected positive half extents.");
        double dx = Math.Abs(x) - halfWidth, dy = Math.Abs(y) - halfHeight;
        return double.Hypot(Math.Max(dx, 0), Math.Max(dy, 0)) + Math.Min(Math.Max(dx, dy), 0);
    }

    private static double ReflectAxis(double x, double y, double nx, double ny)
    {
        double scale = Math.Max(Math.Abs(nx), Math.Abs(ny));
        if (scale == 0) throw new ArgumentException("Reflection requires a nonzero normal.");
        nx /= scale;
        ny /= scale;
        return x - (2 * nx / (nx * nx + ny * ny)) * (x * nx + y * ny);
    }

    private static double Wrap(double value, double period)
    {
        if (period <= 0) throw new ArgumentOutOfRangeException(nameof(period));
        double remainder = value % period;
        return remainder < 0 ? Math.Min(period + remainder, double.BitDecrement(period)) : remainder;
    }

    private static double DeltaAngle(double from, double to)
    {
        const double turn = 2 * Math.PI;
        return Wrap(to % turn - from % turn + Math.PI, turn) - Math.PI;
    }

    private static double Ease(double value)
    {
        double t = Math.Clamp(value, 0, 1);
        return Math.Clamp(t*t*t * (t * (6*t - 15) + 10), 0, 1);
    }

    private static double Damp(double current, double target, double halfLife, double elapsed)
    {
        if (halfLife <= 0) throw new ArgumentOutOfRangeException(nameof(halfLife));
        if (elapsed < 0) throw new ArgumentOutOfRangeException(nameof(elapsed));
        return double.Lerp(target, current, Math.Pow(2, -elapsed / halfLife));
    }

    private static double InverseLerp(double start, double end, double value)
    {
        if (start == end) throw new ArgumentException("inverseLerp requires distinct endpoints.");
        double width = end - start, offset = value - start;
        return double.IsFinite(width) && double.IsFinite(offset) ? offset / width
            : (value/2 - start/2) / (end/2 - start/2);
    }

    private static double Halton(double index, double radix)
    {
        if (!double.IsInteger(index) || index<0 || index>int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(index));
        if (!double.IsInteger(radix) || radix<2 || radix>65536)
            throw new ArgumentOutOfRangeException(nameof(radix));
        double sum=0, place=1;
        for (int n=(int)index; n>0; n/=(int)radix)
        {
            place/=radix;
            sum+=place*(n%(int)radix);
        }
        return sum;
    }

    private static double Hermite(double start, double end, double initialSlope, double finalSlope, double t)
    {
        double delta = end-start;
        return start + t*(initialSlope + t*(3*delta-2*initialSlope-finalSlope +
            t*(initialSlope+finalSlope-2*delta)));
    }

    private static double SmoothStep(double low, double high, double x, bool quintic=false)
    {
        if (low >= high) throw new ArgumentException("smoothstep requires increasing edges.");
        if (x <= low) return 0;
        if (x >= high) return 1;
        double t = double.IsFinite(high - low)
            ? (x - low) / (high - low)
            : (x/2 - low/2) / (high/2 - low/2);
        return quintic ? t*t*t*(10+t*(6*t-15)) : t*t*(3-2*t);
    }

    private static double Noise(double x, double y)
    {
        // Stable lattice samples without mutable random state. Wrap every 65536 cells.
        static double Sample(int i, int j)
        {
            unchecked
            {
                uint v = (uint)(i & 65535) | ((uint)j << 16);
                v ^= v >> 16;
                v *= 0x7feb352d;
                v ^= v >> 15;
                v *= 0x846ca68b;
                v ^= v >> 16;
                return v / (double)uint.MaxValue;
            }
        }

        double left = Math.Floor(x), top = Math.Floor(y);
        int ix = (int)(left % 65536), iy = (int)(top % 65536);
        double u = SmoothStep(0, 1, x - left), v = SmoothStep(0, 1, y - top);
        double a = double.Lerp(Sample(ix, iy), Sample(ix+1, iy), u);
        double b = double.Lerp(Sample(ix, iy+1), Sample(ix+1, iy+1), u);
        return double.Lerp(a, b, v);
    }
}
