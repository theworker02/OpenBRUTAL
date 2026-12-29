namespace OpenBrutal.Graphics;

public static class MeshPacking
{
    /// <summary>Deduplicate equal vertex attributes in first-use order, discarding unused vertices.</summary>
    public static MeshData Compact(MeshData mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var indexByVertex = new Dictionary<MeshVertex, uint>();
        var vertices = new List<MeshVertex>();
        var indices = new uint[mesh.Indices.Length];
        for (int i = 0; i < indices.Length; i++)
        {
            var vertex = mesh.Vertices[(int)mesh.Indices[i]];
            if (!indexByVertex.TryGetValue(vertex, out uint index))
            {
                index = (uint)vertices.Count;
                indexByVertex.Add(vertex, index);
                vertices.Add(vertex);
            }
            indices[i] = index;
        }
        return new MeshData(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(vertices), indices);
    }
}
