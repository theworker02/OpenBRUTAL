namespace OpenBrutal.Shared;

// Compiled into both libraries so scripts and texture filters agree without a runtime dependency.
internal static class Srgb
{
    private static readonly double[] Linear = Enumerable.Range(0, 256).Select(i =>
    {
        double x = i / 255d;
        return x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4);
    }).ToArray();

    internal static double Decode(byte channel) => Linear[channel];

    internal static byte Encode(double linear)
    {
        double x = Math.Clamp(linear, 0, 1);
        double encoded = x <= .0031308 ? 12.92 * x : 1.055 * Math.Pow(x, 1 / 2.4) - .055;
        return (byte)Math.Round(encoded * 255, MidpointRounding.AwayFromZero);
    }
}
