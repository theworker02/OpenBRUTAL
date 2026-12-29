using System.Buffers.Binary;

namespace OpenBrutal.Graphics;

/// <summary>Original 5 by 7 bitmap alphabet for diagnostic panels, with one pixel of tracking.</summary>
public static class PixelFont
{
    // Each row is five bits. A set bit replaces the destination RGBA pixel.
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 .:-+/?";
    private static readonly byte[][] Glyphs =
    [
        [14,17,17,31,17,17,17], [30,17,17,30,17,17,30], [15,16,16,16,16,16,15],
        [30,17,17,17,17,17,30], [31,16,16,30,16,16,31], [31,16,16,30,16,16,16],
        [15,16,16,23,17,17,15], [17,17,17,31,17,17,17], [31,4,4,4,4,4,31],
        [7,2,2,2,2,18,12], [17,18,20,24,20,18,17], [16,16,16,16,16,16,31],
        [17,27,21,21,17,17,17], [17,25,25,21,19,19,17], [14,17,17,17,17,17,14],
        [30,17,17,30,16,16,16], [14,17,17,17,21,18,13], [30,17,17,30,20,18,17],
        [15,16,16,14,1,1,30], [31,4,4,4,4,4,4], [17,17,17,17,17,17,14],
        [17,17,17,17,17,10,4], [17,17,17,21,21,27,17], [17,17,10,4,10,17,17],
        [17,17,10,4,4,4,4], [31,1,2,4,8,16,31],
        [14,17,19,21,25,17,14], [4,12,4,4,4,4,14], [14,17,1,2,4,8,31],
        [30,1,1,14,1,1,30], [2,6,10,18,31,2,2], [31,16,16,30,1,1,30],
        [14,16,16,30,17,17,14], [31,1,2,4,8,8,8], [14,17,17,14,17,17,14],
        [14,17,17,15,1,1,14], [0,0,0,0,0,0,0], [0,0,0,0,0,6,6],
        [0,6,6,0,6,6,0], [0,0,0,31,0,0,0], [0,4,4,31,4,4,0],
        [1,2,2,4,8,8,16], [14,17,1,2,4,0,4]
    ];

    public static void Draw(Span<byte> rgba, int width, int height, int x, int y,
        ReadOnlySpan<char> text, uint color, int scale = 1)
    {
        if (width <= 0 || height <= 0 || (long)width * height > rgba.Length / 4)
            throw new ArgumentException("Expected an RGBA surface.");
        if (scale is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(scale));
        long origin = x;
        foreach (char character in text)
        {
            if (origin >= width) break;
            int index = Alphabet.IndexOf(char.ToUpperInvariant(character));
            byte[] rows = Glyphs[index < 0 ? Glyphs.Length - 1 : index];
            for (int row = 0; row < 7; row++)
            for (int col = 0; col < 5; col++)
            {
                if ((rows[row] & (16 >> col)) == 0) continue;
                long left = origin + col * scale, top = (long)y + row * scale;
                for (long py = Math.Max(0, top); py < Math.Min(height, top + scale); py++)
                for (long px = Math.Max(0, left); px < Math.Min(width, left + scale); px++)
                    BinaryPrimitives.WriteUInt32BigEndian(rgba[(int)((py * width + px) * 4)..], color);
            }
            origin += 6 * scale;
        }
    }
}
