using System.Buffers.Binary;
using System.IO.Compression;

namespace OpenBrutal.Core;

/// <summary>Length-prefixed zlib data for trusted local assets. Lengths use little-endian bytes.</summary>
public static class CompressedBlock
{
    public static byte[] Pack(ReadOnlySpan<byte> source)
    {
        using var buffer = new MemoryStream();
        buffer.Write("OBZ1"u8);
        buffer.Write(new byte[8]);
        // Encode the empty block as a header only, independent of the platform zlib implementation.
        if (source.IsEmpty) return buffer.ToArray();
        using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(source);
        var block = buffer.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(4), source.Length);
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(8), block.Length - 12);
        return block;
    }

    public static byte[] Unpack(byte[] block, int limit = 16 * 1024 * 1024)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        if (block.Length < 12 || !block.AsSpan().StartsWith("OBZ1"u8) ||
            BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(8)) != block.Length - 12)
            throw new InvalidDataException("Invalid block header.");
        int size = BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(4));
        if (size == 0 && block.Length == 12) return [];
        if (size == 0 || block.Length < 20) throw new InvalidDataException("Invalid block payload.");
        if (size < 0 || size > limit) throw new InvalidDataException("Block exceeds output limit.");
        using var buffer = new MemoryStream(block, 12, block.Length - 12, writable: false);
        using var zlib = new ZLibStream(buffer, CompressionMode.Decompress);
        var result = new byte[size];
        if (zlib.ReadAtLeast(result, size, throwOnEndOfStream: false) != size || zlib.ReadByte() != -1)
            throw new InvalidDataException("Decoded length mismatch.");
        return result;
    }
}
