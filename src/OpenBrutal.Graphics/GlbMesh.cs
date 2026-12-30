using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json;

namespace OpenBrutal.Graphics;

/// <summary>Extract a local-space triangle primitive from a glTF 2.0 binary file with one embedded buffer.</summary>
public static class GlbMesh
{
    private readonly record struct Accessor(int Offset, int Stride, int Count, int Width, byte[]? Data = null);
    private static ReadOnlySpan<byte> At(Accessor accessor, ReadOnlySpan<byte> binary, int index) =>
    accessor.Data is null ? binary[(accessor.Offset + index * accessor.Stride)..] : accessor.Data.AsSpan(index * accessor.Stride);

    public static MeshData Read(ReadOnlyMemory<byte> file, int meshIndex = 0, int primitiveIndex = 0)
    {
        if (file.Length is < 28 or > 128 * 1024 * 1024) throw new FormatException("Invalid GLB size.");
        try { return Parse(file, meshIndex, primitiveIndex); }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException
            or IndexOutOfRangeException or OverflowException or ArgumentException)
        {
            throw new FormatException("Invalid GLB mesh or accessor.", e);
        }
    }

    private static int Int(JsonElement node, string key, int fallback = 0) =>
        node.TryGetProperty(key, out var value) ? value.GetInt32() : fallback;

    private static ReadOnlyMemory<byte> Chunk(ref ReadOnlyMemory<byte> remaining, uint type)
    {
        var header = remaining.Span;
        if (header.Length < 8 || BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) != type)
            throw new FormatException("Unexpected GLB chunk.");
        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length < 0 || length % 4 != 0 || length > remaining.Length - 8)
            throw new FormatException("Invalid GLB chunk length.");
        var chunk = remaining.Slice(8, length);
        remaining = remaining[(8 + length)..];
        return chunk;
    }

    private static MeshData Parse(ReadOnlyMemory<byte> file, int meshIndex, int primitiveIndex)
    {
        if (!file.Span.StartsWith("glTF"u8) || BinaryPrimitives.ReadUInt32LittleEndian(file.Span[4..]) != 2 ||
            BinaryPrimitives.ReadInt32LittleEndian(file.Span[8..]) != file.Length)
            throw new FormatException("Expected GLB version 2.");
        var remaining = file[12..];
        var json = Chunk(ref remaining, 0x4E4F534A);
        if (json.Length > 8 * 1024 * 1024) throw new FormatException("GLB metadata too large.");
        var binaryMemory = Chunk(ref remaining, 0x004e4942);
        var binary = binaryMemory.Span;
        while (!remaining.IsEmpty)
        {
            if (remaining.Length < 8) throw new FormatException("Invalid GLB chunk header.");
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(remaining.Span[4..]);
            if (type == 0x4e4f534a || type == 0x004e4942) throw new FormatException("Duplicate GLB chunk.");
            _ = Chunk(ref remaining, type);
        }
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var buffers = root.GetProperty("buffers");
        if (root.GetProperty("asset").GetProperty("version").GetString() != "2.0" ||
            root.TryGetProperty("extensionsRequired", out _) || buffers.GetArrayLength() != 1 ||
            buffers[0].TryGetProperty("uri", out _))
            throw new FormatException("Expected one embedded glTF 2.0 buffer without required extensions.");
        int size = Int(buffers[0], "byteLength");
        if (size <= 0 || binary.Length - size is < 0 or > 3) throw new FormatException("Invalid binary length.");
        var primitive = root.GetProperty("meshes")[meshIndex].GetProperty("primitives")[primitiveIndex];
        int mode = Int(primitive, "mode", 4);
        if (mode is not (4 or 5 or 6)) throw new FormatException("Expected triangle primitive.");
        var attributes = primitive.GetProperty("attributes");

        Accessor Get(JsonElement index, string type, int elements, bool normalizedUv = false)
        {
            var a = root.GetProperty("accessors")[index.GetInt32()];
            bool scalar = type == "SCALAR";
            int component = Int(a, "componentType");
            int width = component switch
            {
                5121 when scalar || normalizedUv => 1,
                5123 when scalar || normalizedUv => 2,
                5125 when scalar => 4,
                5126 when !scalar => 4,
                _ => throw new FormatException("Unsupported component type.")
            };
            if (a.GetProperty("type").GetString() != type || (a.TryGetProperty("normalized", out var norm) && norm.GetBoolean()) != (normalizedUv && component != 5126)) throw new FormatException("Unsupported accessor format.");
            int count = Int(a, "count"), offset = Int(a, "byteOffset"), elementSize = width * elements, start = 0, stride = elementSize;
            if (count <= 0 || count > (scalar ? 12_000_000 : 4_000_000)) throw new FormatException("Invalid accessor count.");
            bool hasView = a.TryGetProperty("bufferView", out var viewIndex);
            if (hasView)
            {
                var view = root.GetProperty("bufferViews")[viewIndex.GetInt32()];
                start = Int(view, "byteOffset");
                int bytes = Int(view, "byteLength");
                stride = Int(view, "byteStride", elementSize);
                if (Int(view, "buffer", -1) != 0 || start < 0 || bytes <= 0 || (long)start + bytes > size || offset < 0 || offset % width != 0 || start % width != 0 || stride < elementSize || stride > 252 || stride % width != 0 || (scalar && view.TryGetProperty("byteStride", out _)) || offset + (long)(count - 1) * stride + elementSize > bytes) throw new FormatException("Accessor outside buffer view or unsupported stride.");

            }
            else if (a.TryGetProperty("byteOffset", out _)) throw new FormatException("Accessor without a buffer view has an offset.");
            bool hasSparse = a.TryGetProperty("sparse", out var sparse);
            if (!hasView || hasSparse)
            {
                var data = new byte[checked(count * elementSize)];
                if (hasView)
                    for (int i = 0; i < count; i++)
                        binaryMemory.Span.Slice(start + offset + i * stride, elementSize).CopyTo(data.AsSpan(i * elementSize));
                if (hasSparse) ApplySparse(root, sparse, binaryMemory, size, count, width, elementSize, data);
                return new(0, elementSize, count, width, data);

            }
            return new(start + offset, stride, count, width);
        }

        var positions = Get(attributes.GetProperty("POSITION"), "VEC3", 3);
        var normals = attributes.TryGetProperty("NORMAL", out var normal) ? Get(normal, "VEC3", 3) : default;
        var uv = attributes.TryGetProperty("TEXCOORD_0", out var coord) ? Get(coord, "VEC2", 2, true) : default;
        if ((normals.Count != 0 && normals.Count != positions.Count) || (uv.Count != 0 && uv.Count != positions.Count))
            throw new FormatException("Mismatched vertex counts.");
        var ids = primitive.TryGetProperty("indices", out var index) ? Get(index, "SCALAR", 1) : default;
        int count = ids.Count == 0 ? positions.Count : ids.Count;
        if (mode == 4 ? count % 3 != 0 : count < 3 || (long)(count - 2) * 3 > 12_000_000) throw new FormatException("Invalid triangle count.");
        var indices = new uint[count];
        for (int i = 0; i < count; i++)
        {
            var data = At(ids, binary, i);
            indices[i] = ids.Width switch
            {
                1 => data[0],
                2 => BinaryPrimitives.ReadUInt16LittleEndian(data),
                4 => BinaryPrimitives.ReadUInt32LittleEndian(data),
                _ => (uint)i
            };
            if (indices[i] >= positions.Count) throw new FormatException("Invalid vertex index.");
        }

        if (mode != 4)
        {
            var triangles = new uint[(count - 2) * 3];
            for (int i = 0; i < count - 2; i++)
            {
                triangles[3 * i] = mode == 6 ? indices[0] : indices[i + (i & 1)];
                triangles[3 * i + 1] = mode == 6 ? indices[i + 1] : indices[i + 1 - (i & 1)];
                triangles[3 * i + 2] = indices[i + 2];
            }
            indices = triangles;
        }
        var vertices = new MeshVertex[positions.Count];
        for (int i = 0; i < vertices.Length; i++)
        {
            var p = At(positions, binary, i);
            var n = At(normals, binary, i);
            var t = At(uv, binary, i);
            vertices[i] = new(new Vector3(F(p), F(p[4..]), F(p[8..])),
                normals.Count == 0 ? Vector3.Zero : new Vector3(F(n), F(n[4..]), F(n[8..])),
                uv.Count == 0 ? Vector2.Zero : ReadUv(t, uv.Width));
        }
        if (normals.Count == 0)
        {
            if (indices.Length > 4_000_000) throw new FormatException("Too many flat-shaded vertices.");
            var flat = new MeshVertex[indices.Length];
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i + 1]];
                var c = vertices[indices[i + 2]];
                var face = FlatNormal(a.Position, b.Position, c.Position);
                flat[i] = a with { Normal = face };
                flat[i + 1] = b with { Normal = face };
                flat[i + 2] = c with { Normal = face };
                indices[i] = (uint)i;
                indices[i + 1] = (uint)(i + 1);
                indices[i + 2] = (uint)(i + 2);
            }
            vertices = flat;
        }

        return new MeshData(vertices, indices);
    }
    private static void ApplySparse(JsonElement root, JsonElement sparse, ReadOnlyMemory<byte> binary, int size, int count, int width, int elementSize, byte[] data)
    {
        int sparseCount = Int(sparse, "count");
        if (sparseCount <= 0 || sparseCount > count) throw new FormatException("Invalid sparse count.");
        var indices = sparse.GetProperty("indices");
        var values = sparse.GetProperty("values");
        int indexWidth = Int(indices, "componentType") switch { 5121 => 1, 5123 => 2, 5125 => 4, _ => throw new FormatException("Invalid sparse index type.") };
        int SparseOffset(JsonElement part, int alignment, long length) { var view = root.GetProperty("bufferViews")[part.GetProperty("bufferView").GetInt32()]; int start = Int(view, "byteOffset"), bytes = Int(view, "byteLength"), offset = Int(part, "byteOffset"); if (Int(view, "buffer", -1) != 0 || view.TryGetProperty("byteStride", out _) || start < 0 || bytes <= 0 || (long)start + bytes > size || offset < 0 || start % alignment != 0 || offset % alignment != 0 || offset + length > bytes) throw new FormatException("Sparse data outside buffer view or misaligned."); return start + offset; }
        int indexStart = SparseOffset(indices, indexWidth, (long)sparseCount * indexWidth);
        int valueStart = SparseOffset(values, width, (long)sparseCount * elementSize);
        long previous = -1;
        var span = binary.Span;
        for (int i = 0; i < sparseCount; i++) { var p = span[(indexStart + i * indexWidth)..]; uint index = indexWidth switch { 1 => p[0], 2 => BinaryPrimitives.ReadUInt16LittleEndian(p), _ => BinaryPrimitives.ReadUInt32LittleEndian(p) }; if (index >= count || (long)index <= previous) throw new FormatException("Sparse indices must be increasing and in range."); span.Slice(valueStart + i * elementSize, elementSize).CopyTo(data.AsSpan((int)index * elementSize, elementSize)); previous = index; }
    }
    private static Vector3 FlatNormal(Vector3 a, Vector3 b, Vector3 c)
    {
        double ux = (double)b.X - a.X, uy = (double)b.Y - a.Y, uz = (double)b.Z - a.Z;
        double vx = (double)c.X - a.X, vy = (double)c.Y - a.Y, vz = (double)c.Z - a.Z;
        double x = uy * vz - uz * vy, y = uz * vx - ux * vz, z = ux * vy - uy * vx;
        double length = Math.Sqrt(x * x + y * y + z * z);
        // A degenerate face has no geometric normal.
        return length > 0 && double.IsFinite(length) ? new Vector3((float)(x / length), (float)(y / length), (float)(z / length)) : Vector3.UnitZ;
    }

    private static Vector2 ReadUv(ReadOnlySpan<byte> bytes, int width) =>
        width == 1 ? new Vector2(bytes[0] / 255f, bytes[1] / 255f) :
        width == 2 ? new Vector2(BinaryPrimitives.ReadUInt16LittleEndian(bytes) / 65535f,
            BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]) / 65535f) :
        new Vector2(F(bytes), F(bytes[4..]));

    private static float F(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadSingleLittleEndian(bytes);
}
