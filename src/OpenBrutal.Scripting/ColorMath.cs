using OpenBrutal.Shared;

namespace OpenBrutal.Scripting;

public sealed partial class BrutalScript
{
    private static uint Color(double value)
    {
        if (value < 0 || value > uint.MaxValue || value != Math.Truncate(value))
            throw new ArgumentOutOfRangeException(nameof(value), "Expected a packed RGBA32 integer.");
        return (uint)value;
    }

    private static uint Pack(double red, double green, double blue, double alpha)
    {
        static uint Channel(double x)
        {
            if (x < 0 || x > 255 || x != Math.Truncate(x))
                throw new ArgumentOutOfRangeException(nameof(x), "Expected a whole color channel from 0 to 255.");
            return (uint)x;
        }
        return Channel(red) << 24 | Channel(green) << 16 | Channel(blue) << 8 | Channel(alpha);
    }

    private static double Linear(uint color, int shift) => Srgb.Decode((byte)((color >> shift) & 255));

    private static double Luminance(uint color) =>
        .2126 * Linear(color, 24) + .7152 * Linear(color, 16) + .0722 * Linear(color, 8);

    private static uint Blend(uint a, uint b, double? amount)
    {
        if (amount is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(amount));
        // Keep alpha in byte units so half-byte ties round like the image filter.
        double wa = a & 255, wb = b & 255;
        if (amount is double t)
        {
            wa *= 1 - t;
            wb *= t;
        }
        else wb *= 1 - wa / 255d; // Source over background.
        double alpha = wa + wb;
        uint opacity = (uint)Math.Round(alpha, MidpointRounding.AwayFromZero);
        if (opacity == 0) return 0;
        uint Channel(int shift) => Srgb.Encode((Linear(a, shift) * wa + Linear(b, shift) * wb) / alpha);
        return Channel(24) << 24 | Channel(16) << 16 | Channel(8) << 8 | opacity;
    }
}
