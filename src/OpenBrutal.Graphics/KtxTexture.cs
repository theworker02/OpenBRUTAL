using System.Buffers.Binary;

namespace OpenBrutal.Graphics;
/// <summary>Reads 2D uncompressed RGB8 and RGBA8 KTX 1 textures. Metadata is not retained; pixel order is preserved. KTX 2, arrays, cubemaps, 3D and compressed formats are unsupported.</summary>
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
        bool rgb = format == 0x1907;
        bool rgba = format == 0x1908;
        bool supported = (rgb && (internalFormat == 0x1907 || internalFormat == 0x8051 || internalFormat == 0x8C41))
            || (rgba && (internalFormat == 0x1908 || internalFormat == 0x8058 || internalFormat == 0x8C43));
        if (type != 0x1401 || typeSize != 1 || baseFormat != format || !supported)
            throw new InvalidDataException("Only unsigned-byte RGB8 or RGBA8 KTX is supported.");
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
            int size = ((w * (rgb ? 3 : 4) + 3) & ~3) * h;
            ReadExactly(input, sizeBytes);
            if (U32(sizeBytes, little) != size) throw new InvalidDataException("Invalid KTX image size.");
            levels[i] = new byte[w * h * 4];
            if (rgb) ReadRgb(input, levels[i], w, h);
            else ReadExactly(input, levels[i]);
                }
        var result = TextureData.FromArchive((int)width, (int)height, levels, internalFormat is 0x8C43 or 0x8C41, 0);
        return declaredLevels == 0 ? result.WithMipmaps() : result;
    }
    private static void ReadRgb(Stream input, byte[] rgba, int width, int height)
    {
        byte[] row = new byte[(width * 3 + 3) & ~3];
        for (int y = 0; y < height; y++)
        {
            ReadExactly(input, row);
            for (int x = 0; x < width; x++)
            {
                int source = x * 3, target = (y * width + x) * 4;
                row.AsSpan(source, 3).CopyTo(rgba.AsSpan(target, 3));
                rgba[target + 3] = 255;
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
