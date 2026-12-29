using System.Buffers.Binary;
using System.Globalization;

namespace OpenBrutal.Graphics;

/// <summary>Render evenly spaced measurements to an offscreen RGBA8 texture.</summary>
public static class TracePlot
{
    public static TextureData Render(ReadOnlySpan<float> samples, string title)
    {
        if (samples.Length is < 2 or > 65536) throw new ArgumentOutOfRangeException(nameof(samples));
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Length > 30) throw new ArgumentException("Title exceeds 30 characters.", nameof(title));
        double min = samples[0], max = samples[0];
        foreach (float value in samples)
        {
            if (!float.IsFinite(value)) throw new ArgumentException("Expected finite values.", nameof(samples));
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        const int width = 1200, height = 600, left = 166, right = 1126, top = 160, bottom = 500;
        const uint ink = 0x080f1bff, text = 0xf4f7faff, muted = 0xa0b7caff, orange = 0xff622cff;
        var pixels = new byte[width * height * 4];
        void Pixel(int x, int y, uint color) =>
            BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan((width * y + x) * 4), color);
        void Label(int x, int y, string word, uint color, int scale = 2) =>
            PixelFont.Draw(pixels, width, height, x, y, word, color, scale);
        void Dot(int x, int y, int radius, uint color)
        {
            for (int v = -radius; v <= radius; v++)
            for (int u = -radius; u <= radius; u++)
                if (u*u + v*v <= radius*radius) Pixel(x+u,y+v,color);
        }
        for (int i = 0; i < pixels.Length; i += 4)
            BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan(i), ink);

        Label(48, 34, "OPENBRUTAL / TRACE", orange);
        Label(48, 76, title, text, 4);
        string count = samples.Length.ToString(CultureInfo.InvariantCulture) + " SAMPLES";
        Label(right - count.Length * 12, 85, count, muted);
        int last = samples.Length - 1;
        int X(int i) => left + (int)Math.Round((right-left) * (double)i / last);
        int Y(double value) => min == max ? (top+bottom)/2 :
            bottom - (int)Math.Round((bottom-top) * ((value-min)/(max-min)));

        // Keep the full vertical range of every pixel column, even for densely sampled traces.
        var upper = new int[width];
        var lower = new int[width];
        Array.Fill(upper, bottom);
        Array.Fill(lower, top);
        void Include(int x, int y)
        {
            upper[x] = Math.Min(upper[x], y);
            lower[x] = Math.Max(lower[x], y);
        }
        int px = left, py = Y(samples[0]);
        Include(px, py);
        for (int i = 1; i <= last; i++)
        {
            int x = X(i), y = Y(samples[i]);
            Include(x, y);
            for (int column = px + 1; column <= x; column++)
            {
                int h = py + (int)Math.Round((y-py) * (double)(column-px) / (x-px));
                Include(column, h);
                Include(column-1, h);
            }
            px = x; py = y;
        }
        for (int x = left; x <= right; x++)
            for (int y = upper[x]; y <= bottom; y++) Pixel(x, y, 0x142d39ff);

        for (int row = 0; row <= 5; row++)
        {
            int y = top + row * (bottom-top) / 5;
            for (int x = left; x <= right; x++) Pixel(x,y,0x2a414fff);
            if (max == min) continue;
            double value = max - row * (max-min)/5;
            string label = value.ToString("G5", CultureInfo.InvariantCulture);
            Label(left - 24 - label.Length*12, y-7, label, muted);
        }
        if (max == min)
        {
            string label = min.ToString("G5",CultureInfo.InvariantCulture);
            Label(left - 24 - label.Length*12,Y(min)-7,label,muted);
        }
        int divisions = Math.Min(4,last);
        for (int i = 0; i <= divisions; i++)
        {
            int index = (int)Math.Round(i * (double)last / divisions);
            int x = X(index);
            for (int y = top; y <= bottom; y++) Pixel(x,y,0x2a414fff);
            string label = index.ToString(CultureInfo.InvariantCulture);
            Label(x - label.Length * 6, bottom+25, label, muted);
        }
        Label(48, bottom+25, "INDEX", muted);
        for (int x = left; x <= right; x++)
            for (int y = upper[x]; y <= lower[x]; y++) Dot(x, y, 2, 0x63e4d2ff);
        foreach (int i in new[]{0,last})
        {
            Dot(X(i),Y(samples[i]),7,orange);
            Dot(X(i),Y(samples[i]),3,ink);
        }
        return new TextureData(width,height,pixels);
    }
}
