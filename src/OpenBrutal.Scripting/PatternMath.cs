namespace OpenBrutal.Scripting;

public sealed partial class BrutalScript
{
    private static double SmoothStep(double low, double high, double x)
    {
        if (low >= high) throw new ArgumentException("smoothstep requires increasing edges.");
        if (x <= low) return 0;
        if (x >= high) return 1;
        double t = double.IsFinite(high - low)
            ? (x - low) / (high - low)
            : (x/2 - low/2) / (high/2 - low/2);
        return t * t * (3 - 2*t);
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
