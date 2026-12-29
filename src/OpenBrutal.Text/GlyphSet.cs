using System.Text;

namespace OpenBrutal.Text;

/// <summary>Managed, immutable grayscale glyphs for a single pixel size. Coordinates use a top-left origin.</summary>
public sealed class GlyphSet
{
    internal sealed record Glyph(int Width, int Rows, int Left, int Top, int Advance, byte[] Coverage);
    private readonly Dictionary<Rune, Glyph> _glyphs;
    public int PixelSize { get; }
    public int Count => _glyphs.Count;

    internal GlyphSet(Dictionary<Rune, Glyph> glyphs, int pixels)
    {
        _glyphs = glyphs;
        PixelSize = pixels;
    }

    private Glyph Lookup(Rune rune) => _glyphs.TryGetValue(rune, out var glyph) ? glyph
        : throw new ArgumentException($"U+{rune.Value:X4} was not requested when loading this set.");

    public int Measure(ReadOnlySpan<char> text)
    {
        int width = 0;
        foreach (var rune in text.EnumerateRunes()) width = checked(width + Lookup(rune).Advance);
        return width;
    }

    /// <summary>Draw one line over straight-alpha RGBA8 using a packed 0xRRGGBBAA color. Returns the advance.</summary>
    public int Draw(Span<byte> rgba, int width, int height, int x, int baseline, ReadOnlySpan<char> text, uint color)
    {
        if (width < 1 || height < 1 || (long)width * height > rgba.Length / 4)
            throw new ArgumentException("Invalid RGBA surface.");
        int advance = Measure(text);
        long pen = x;
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = Lookup(rune);
            long left = pen + glyph.Left, top = (long)baseline - glyph.Top;
            long endX = Math.Min(width, left + glyph.Width), endY = Math.Min(height, top + glyph.Rows);
            for (long row = Math.Max(0, top); row < endY; row++)
            for (long col = Math.Max(0, left); col < endX; col++)
            {
                int mask = glyph.Coverage[(int)((row - top) * glyph.Width + col - left)];
                int alpha = (mask * (byte)color + 127) / 255;
                if (alpha == 0) continue;
                var pixel = rgba[(int)((row * width + col) * 4)..];
                int background = pixel[3] * (255 - alpha);
                int total = alpha * 255 + background;
                for (int i = 0; i < 3; i++)
                {
                    int source = (byte)(color >> (24 - 8 * i));
                    pixel[i] = (byte)((source * alpha * 255 + pixel[i] * background + total / 2) / total);
                }
                pixel[3] = (byte)((total + 127) / 255);
            }
            pen += glyph.Advance;
        }
        return advance;
    }
}
