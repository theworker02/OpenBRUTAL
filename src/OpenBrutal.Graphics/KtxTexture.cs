using System.Buffers.Binary;

namespace OpenBrutal.Graphics;
/// <summary>Reads 2D uncompressed unsigned-byte R, RG, RGB, BGR, RGBA, BGRA, alpha, luminance and luminance-alpha, plus packed RGB565, RGBA4 and RGB5_A1 KTX 1 textures into RGBA8. Legacy alpha and luminance use OpenGL expansion semantics. Missing color channels are zero and missing alpha is opaque. Metadata is not retained; pixel order is preserved. KTX 2, arrays, cubemaps, 3D and compressed formats are unsupported.</summary>
public static class KtxTexture
{
    private const int MaxDimension = 4096, MaxMetadataBytes = 16 * 1024 * 1024;
    public static TextureData Read(Stream input)
    {
        ArgumentNullException.ThrowIfNull(input);
        Span<byte> header = stackalloc byte[64];
        ReadExactly(input, header);
        ReadOnlySpan<byte> id = [0xAB, 0x4B, 0x54, 0x58, 0x20, 0x31, 0x31, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A];
        if (!header[..12].SequenceEqual(id)) throw new InvalidDataException("Not a KTX 1 texture.");
        uint marker = BinaryPrimitives.ReadUInt32LittleEndian(header[12..16]);
        bool little = marker switch { 0x04030201 => true, 0x01020304 => false, _ => throw new InvalidDataException("Invalid KTX endianness.") };
        uint type = U32(header[16..20], little), typeSize = U32(header[20..24], little);
        uint format = U32(header[24..28], little), internalFormat = U32(header[28..32], little);
        uint baseFormat = U32(header[32..36], little);
        bool rgb565 = type == 0x8363 && typeSize == 2 && format == 0x1907;
        bool rgba4444 = type == 0x8033 && typeSize == 2 && format == 0x1908 && (internalFormat is 0x1908 or 0x8056);
        bool rgba5551 = type == 0x8034 && typeSize == 2 && format == 0x1908 && (internalFormat is 0x1908 or 0x8057);
        int channels = format switch { 0x1903 or 0x1906 or 0x1909 => 1, 0x8227 or 0x190A => 2, 0x1907 or 0x80E0 => 3, 0x1908 or 0x80E1 => 4, _ => 0 };
        bool bgr = format is 0x80E0 or 0x80E1;
        bool legacy = format is 0x1906 or 0x1909 or 0x190A;
        bool supported = (!legacy && ((channels == 1 && (internalFormat is 0x1903 or 0x8229)) ||
            (channels == 2 && (internalFormat is 0x8227 or 0x822B)) ||
            (channels == 3 && (internalFormat is 0x1907 or 0x8051 or 0x8C41)) ||
            (channels == 4 && (internalFormat is 0x1908 or 0x8058 or 0x8C43)) ||
            bgr && internalFormat == format)) ||
            (format == 0x1906 && (internalFormat is 0x1906 or 0x803C)) ||
            (format == 0x1909 && (internalFormat is 0x1909 or 0x8040)) ||
            (format == 0x190A && (internalFormat is 0x190A or 0x8045));
        supported |= (rgb565 && internalFormat == 0x8D62) || rgba4444 || rgba5551;
        if ((!rgb565 && !rgba4444 && !rgba5551 && (type != 0x1401 || typeSize != 1)) || baseFormat != format || !supported)
            throw new InvalidDataException("Only supported uncompressed KTX 1 formats are accepted.");
        uint width = U32(header[36..40], little), height = U32(header[40..44], little);
        if (width is 0 or > MaxDimension || height is 0 or > MaxDimension ||
            U32(header[44..48], little) != 0 || U32(header[48..52], little) != 0 || U32(header[52..56], little) != 1)
            throw new InvalidDataException("Only bounded non-array 2D KTX is supported.");
        uint declaredLevels = U32(header[56..60], little);
        int maxLevels = 1;
        for (uint d = Math.Max(width, height); d > 1; d >>= 1) maxLevels++;
        if (declaredLevels > maxLevels) throw new InvalidDataException("Invalid KTX mip count.");
        uint metadataSize = U32(header[60..64], little);
        if (metadataSize > MaxMetadataBytes || (metadataSize & 3) != 0)
            throw new InvalidDataException("Invalid KTX metadata size.");
        byte[] metadata = new byte[(int)metadataSize];
        ReadExactly(input, metadata);
        ValidateMetadata(metadata, little);
        int count = declaredLevels == 0 ? 1 : (int)declaredLevels;
        byte[][] levels = new byte[count][];
        Span<byte> sizeBytes = stackalloc byte[4];
        for (int i = 0; i < count; i++)
        {
            int w = (int)Math.Max(1u, width >> i), h = (int)Math.Max(1u, height >> i);
            int size = ((w * (rgb565 || rgba4444 || rgba5551 ? 2 : channels) + 3) & ~3) * h;
            ReadExactly(input, sizeBytes);
            if (U32(sizeBytes, little) != size) throw new InvalidDataException("Invalid KTX image size.");
            levels[i] = new byte[w * h * 4];
            if (rgb565) ReadRgb565(input, levels[i], w, h, little);
            else if (rgba4444 || rgba5551) ReadPackedRgba(input, levels[i], w, h, little, rgba4444);
            else if (channels < 4 || bgr) ReadComponents(input, levels[i], w, h, channels, bgr, format);
            else ReadExactly(input, levels[i]);
                }
        var result = TextureData.FromArchive((int)width, (int)height, levels, internalFormat is 0x8C43 or 0x8C41, 0);
        return declaredLevels == 0 ? result.WithMipmaps() : result;
    }
    private static void ReadPackedRgba(Stream input, byte[] rgba, int width, int height, bool little, bool rgba4444)
    {
        byte[] row = new byte[(width * 2 + 3) & ~3];
        for (int y = 0; y < height; y++)
        {
            ReadExactly(input, row);
            for (int x = 0; x < width; x++)
            {
                int pixel = little ? BinaryPrimitives.ReadUInt16LittleEndian(row.AsSpan(x * 2, 2)) : BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(x * 2, 2));
                int target = (y * width + x) * 4;
                rgba[target] = (byte)(rgba4444 ? ((pixel >> 12) & 15) * 17 : (((pixel >> 11) & 31) * 255 + 15) / 31);
                rgba[target + 1] = (byte)(rgba4444 ? ((pixel >> 8) & 15) * 17 : (((pixel >> 6) & 31) * 255 + 15) / 31);
                rgba[target + 2] = (byte)(rgba4444 ? ((pixel >> 4) & 15) * 17 : (((pixel >> 1) & 31) * 255 + 15) / 31);
                rgba[target + 3] = (byte)(rgba4444 ? (pixel & 15) * 17 : (pixel & 1) * 255);
            }
        }
    }
    private static void ReadRgb565(Stream input, byte[] rgba, int width, int height, bool little)
    {
        byte[] row = new byte[(width * 2 + 3) & ~3];
        for (int y = 0; y < height; y++)
        {
            ReadExactly(input, row);
            for (int x = 0; x < width; x++)
            {
                int pixel = little ? BinaryPrimitives.ReadUInt16LittleEndian(row.AsSpan(x * 2, 2)) : BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(x * 2, 2));
                int r = pixel >> 11, g = (pixel >> 5) & 63, b = pixel & 31;
                int target = (y * width + x) * 4;
                rgba[target] = (byte)((r * 255 + 15) / 31);
                rgba[target + 1] = (byte)((g * 255 + 31) / 63);
                rgba[target + 2] = (byte)((b * 255 + 15) / 31);
                rgba[target + 3] = 255;
            }
        }
    }
    private static void ReadComponents(Stream input, byte[] rgba, int width, int height, int channels, bool bgr, uint format)
    {
        byte[] row = new byte[(width * channels + 3) & ~3];
        for (int y = 0; y < height; y++)
        {
            ReadExactly(input, row);
            for (int x = 0; x < width; x++)
            {
                int source = x * channels, target = (y * width + x) * 4;
                row.AsSpan(source, channels).CopyTo(rgba.AsSpan(target, channels));
                if (format == 0x1906)
                {
                    rgba[target] = 0;
                    rgba[target + 3] = row[source];
                }
                else if (format is 0x1909 or 0x190A)
                {
                    rgba[target + 1] = rgba[target + 2] = rgba[target];
                    rgba[target + 3] = format == 0x190A ? row[source + 1] : (byte)255;
                }
                else if (bgr) (rgba[target], rgba[target + 2]) = (rgba[target + 2], rgba[target]);
                if (channels < 4 && format is not (0x1906 or 0x1909 or 0x190A)) rgba[target + 3] = 255;
            }
        }
    }
    private static void ValidateMetadata(byte[] data, bool little)
    {
        int p = 0;
        while (p < data.Length)
        {
            if (data.Length - p < 4) throw new InvalidDataException("Truncated KTX metadata.");
            uint n = U32(data.AsSpan(p, 4), little);
            p += 4;
            if (n < 2 || n > data.Length - p) throw new InvalidDataException("Invalid KTX metadata entry.");
            int length = (int)n, padded = (length + 3) & ~3;
            if (padded > data.Length - p || data.AsSpan(p, length).IndexOf((byte)0) <= 0)
                throw new InvalidDataException("Invalid KTX metadata entry.");
            for (int i = length; i < padded; i++)
                if (data[p + i] != 0) throw new InvalidDataException("Invalid KTX metadata padding.");
            p += padded;
        }
    }
    private static uint U32(ReadOnlySpan<byte> data, bool little) =>
        little ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);
    private static void ReadExactly(Stream input, Span<byte> data)
    {
        try { input.ReadExactly(data); }
        catch (EndOfStreamException e) { throw new InvalidDataException("Truncated KTX texture.", e); }
    }
}
