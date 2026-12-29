using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace OpenBrutal.Graphics;

/// <summary>One OBT v1 texture with all supplied levels, a build key and a content digest.</summary>
public static class TextureArchive
{
    private const int HeaderSize = 48;

    public static string Write(Stream output, TextureData texture, ReadOnlySpan<byte> buildKey = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(texture);
        if (!buildKey.IsEmpty && buildKey.Length != 32) throw new ArgumentException("Expected a 32-byte build key.");
        Span<byte> header = stackalloc byte[HeaderSize];
        header.Clear();
        "OBT\0"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header[8..], (ushort)texture.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[10..], (ushort)texture.Height);
        header[12] = (byte)texture.MipCount;
        header[13] = texture.IsSrgb ? (byte)1 : (byte)0;
        header[14] = texture.RenderingIntent;
        buildKey.CopyTo(header[16..]);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(header);
        output.Write(header);
        for (int i = 0; i < texture.MipCount; i++)
        {
            var bytes = texture.GetMipLevel(i).Rgba;
            hash.AppendData(bytes);
            output.Write(bytes);
        }
        byte[] digest = hash.GetHashAndReset();
        output.Write(digest);
        return Convert.ToHexStringLower(digest);
    }

    public static TextureData Read(Stream input, ReadOnlySpan<byte> expectedKey = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!expectedKey.IsEmpty && expectedKey.Length != 32) throw new ArgumentException("Expected a 32-byte build key.");
        Span<byte> header = stackalloc byte[HeaderSize];
        input.ReadExactly(header);
        if (!header[..4].SequenceEqual("OBT\0"u8) || BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != 1)
            throw new InvalidDataException("Expected an OBT version 1 texture.");
        int w = BinaryPrimitives.ReadUInt16LittleEndian(header[8..]);
        int h = BinaryPrimitives.ReadUInt16LittleEndian(header[10..]);
        int count = header[12];
        if (w is < 1 or > 4096 || h is < 1 or > 4096 ||
            (count != 1 && count != BitOperations.Log2((uint)Math.Max(w,h)) + 1) ||
            header[13] > 1 || header[14] > 3 || (header[13] == 0 && header[14] != 0) || header[15] != 0)
            throw new InvalidDataException("Invalid OBT dimensions, mip count or color metadata.");
        if (!expectedKey.IsEmpty && !expectedKey.SequenceEqual(header[16..]))
            throw new InvalidDataException("Texture build key mismatch.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(header);
        var levels = new byte[count][];
        for (int i = 0; i < count; i++)
        {
            int size = Math.Max(1,w >> i) * Math.Max(1,h >> i) * 4;
            if (input.CanSeek && input.Length - input.Position < size + 32)
                throw new EndOfStreamException("Incomplete texture archive.");
            levels[i] = new byte[size];
            input.ReadExactly(levels[i]);
            hash.AppendData(levels[i]);
        }
        Span<byte> digest = stackalloc byte[32];
        input.ReadExactly(digest);
        if (!digest.SequenceEqual(hash.GetHashAndReset())) throw new InvalidDataException("Texture digest mismatch.");
        return TextureData.FromArchive(w, h, levels, header[13] == 1, header[14]);
    }
}
