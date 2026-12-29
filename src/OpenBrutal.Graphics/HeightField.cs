using System.Numerics;

namespace OpenBrutal.Graphics;

public static class HeightField
{
    /// <summary>Sample a centered two-unit XZ square. UVs run from zero to one including both edges.</summary>
    public static MeshData Build(int columns, int rows, Func<float, float, float> height)
    {
        ArgumentNullException.ThrowIfNull(height);
        if (columns is < 2 or > 1024) throw new ArgumentOutOfRangeException(nameof(columns));
        if (rows is < 2 or > 1024) throw new ArgumentOutOfRangeException(nameof(rows));
        var vertices = new MeshVertex[columns * rows];
        var indices = new uint[6 * (columns-1) * (rows-1)];
        int cursor = 0;
        for (int y = 0; y < rows; y++)
        for (int x = 0; x < columns; x++)
        {
            float u = x / (columns-1f), v = y / (rows-1f);
            float h = height(u, v);
            if (!float.IsFinite(h)) throw new ArgumentException("Non-finite height.", nameof(height));
            int i = y * columns + x;
            vertices[i] = new(new(2*u-1, h, 2*v-1), Vector3.Zero, new(u,v));
            if (x == 0 || y == 0) continue;
            int corner = i-columns-1;
            Triangle(corner, i-1, i);
            Triangle(corner, i, i-columns);
        }
        return new MeshData(vertices, indices);

        void Triangle(int a, int b, int c)
        {
            indices[cursor++] = (uint)a;
            indices[cursor++] = (uint)b;
            indices[cursor++] = (uint)c;
            var origin = vertices[a].Position;
            var normal = Vector3.Cross(vertices[b].Position-origin, vertices[c].Position-origin);
            vertices[a] = vertices[a] with { Normal = vertices[a].Normal + normal };
            vertices[b] = vertices[b] with { Normal = vertices[b].Normal + normal };
            vertices[c] = vertices[c] with { Normal = vertices[c].Normal + normal };
        }
    }
}
