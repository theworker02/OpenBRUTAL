using System.Buffers.Binary;
using System.Numerics;
using System.Security.Cryptography;

namespace OpenBrutal.Graphics;

/// <summary>Single indexed triangle mesh, little-endian OBM version 1. Streams remain caller-owned.</summary>
public static class MeshArchive
{
    private const int HeaderSize = 16;
    private const int Limit = 32 * 1024 * 1024;

    private static int PayloadSize(uint vertices, uint indices)
    {
        long length = vertices * 32L + indices * 4L;
        if (vertices == 0 || indices == 0 || indices % 3 != 0 || length > Limit)
            throw new InvalidDataException("Invalid mesh counts or payload exceeds 32 MiB.");
        return (int)length;
    }

    /// <summary>Write one archive and return its lowercase content digest.</summary>
    public static string Write(Stream destination, MeshData mesh)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(mesh);
        int size = PayloadSize((uint)mesh.Vertices.Length, (uint)mesh.Indices.Length);
        using var data = new MemoryStream(HeaderSize + size);
        using var writer = new BinaryWriter(data);
        writer.Write("OBM\0"u8);
        writer.Write(1);
        writer.Write(mesh.Vertices.Length);
        writer.Write(mesh.Indices.Length);
        foreach (var v in mesh.Vertices)
        {
            writer.Write(v.Position.X); writer.Write(v.Position.Y); writer.Write(v.Position.Z);
            writer.Write(v.Normal.X); writer.Write(v.Normal.Y); writer.Write(v.Normal.Z);
            writer.Write(v.UV.X); writer.Write(v.UV.Y);
        }
        foreach (uint index in mesh.Indices) writer.Write(index);
        writer.Flush();
        var bytes = data.GetBuffer().AsSpan(0, (int)data.Length);
        byte[] digest = SHA256.HashData(bytes);
        destination.Write(bytes);
        destination.Write(digest);
        return Convert.ToHexStringLower(digest);
    }

    /// <summary>Read and verify exactly one archive from the current stream position.</summary>
    public static MeshData Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Span<byte> header = stackalloc byte[HeaderSize];
        source.ReadExactly(header);
        if (!header[..4].SequenceEqual("OBM\0"u8) || BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != 1)
            throw new InvalidDataException("Expected an OBM version 1 mesh.");
        uint vertices = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        uint indices = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        int size = PayloadSize(vertices, indices);
        if (source.CanSeek && source.Length - source.Position < size + SHA256.HashSizeInBytes)
            throw new EndOfStreamException("Incomplete mesh archive.");
        var data = new byte[HeaderSize + size];
        header.CopyTo(data);
        source.ReadExactly(data.AsSpan(HeaderSize));
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        source.ReadExactly(digest);
        if (!digest.SequenceEqual(SHA256.HashData(data))) throw new InvalidDataException("Mesh digest mismatch.");
        using var reader = new BinaryReader(new MemoryStream(data, HeaderSize, size, writable: false));
        var points = new MeshVertex[vertices];
        var triangles = new uint[indices];
        Vector3 ReadVector() => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        for (int i = 0; i < points.Length; i++)
            points[i] = new(ReadVector(), ReadVector(), new(reader.ReadSingle(), reader.ReadSingle()));
        for (int i = 0; i < triangles.Length; i++) triangles[i] = reader.ReadUInt32();
        try { return new MeshData(points, triangles, preserveNormals: true); }
        catch (ArgumentException e) { throw new InvalidDataException("Invalid mesh geometry.", e); }
    }
}
