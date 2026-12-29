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

    private static double Reflectance(double ior)
    {
        if (ior <= 0) throw new ArgumentOutOfRangeException(nameof(ior));
        double r = (ior-1)/(ior+1);
        return r*r;
    }

    private static uint Hsv(double degrees, double saturation, double value)
    {
        if (saturation is < 0 or > 1 || value is < 0 or > 1)
            throw new ArgumentException("Expected saturation and value in [0,1].");
        double hue = Wrap(degrees, 360) / 60;
        double Channel(int offset)
        {
            double k = (offset + hue) % 6;
            double amount = Math.Clamp(Math.Min(k, 4 - k), 0, 1);
            return Math.Floor(255 * value * (1 - saturation * amount) + .5);
        }
        return Pack(Channel(5), Channel(3), Channel(1), 255);
    }

    private static uint Expose(uint color, double stops)
    {
        if (stops is < -32 or > 32) throw new ArgumentOutOfRangeException(nameof(stops));
        double scale = Math.Pow(2, stops);
        uint Channel(int shift) => Srgb.Encode(Math.Min(1, Linear(color, shift) * scale));
        return Channel(24) << 24 | Channel(16) << 16 | Channel(8) << 8 | (color & 255);
    }

    private static uint AddLight(uint a, uint b)
    {
        uint Channel(int shift) => Srgb.Encode(Math.Min(1, Linear(a, shift) + Linear(b, shift)));
        return Channel(24) << 24 | Channel(16) << 16 | Channel(8) << 8 | 255;
    }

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
