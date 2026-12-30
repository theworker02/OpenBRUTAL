using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

public static unsafe partial class VulkanRuntime
{
    public sealed unsafe partial class SceneRenderer
    {
        private const int HeaderWords = SceneLighting.Words + 27, LeafSize = 6;
        public uint MaxRayBufferBytes { get; private set; }

        private readonly record struct RayTriangle(Vector3 A, Vector3 B, Vector3 C,
            Vector3 Tint, MeshVisibility Flags, float Mirror, float Roughness, int Source, float Emission, Vector2 U, Vector2 V, Vector2 W, int Instance, Vector3 Normals)
        {
            public Vector3 Center => (A+B+C)/3;
        }

        private static readonly Comparison<RayTriangle>[] AxisOrder =
        [
            (a,b) => a.Center.X.CompareTo(b.Center.X),
            (a,b) => a.Center.Y.CompareTo(b.Center.Y),
            (a,b) => a.Center.Z.CompareTo(b.Center.Z)
        ];
        private Vector4[] tree = [];
        private RayTriangle[] ordered = [];
        private int[] permutation = [];
        private MeshDraw[] previous = [];
        private ulong revision;
        private int consecutiveRefits;
        public ulong TreeBuilds { get; private set; }
        public ulong TreeRefits { get; private set; }
        public ulong TreeReuses { get; private set; }

        private Vector4[] UpdateTree(ReadOnlySpan<MeshDraw> rays)
        {
            if (tree.Length != 0 && rays.SequenceEqual(previous))
            {
                TreeReuses++;
                return tree;
            }

            bool refit = tree.Length != 0 && rays.Length == previous.Length && consecutiveRefits < 120;
            for (int i=0; refit && i<rays.Length; i++) refit = rays[i].Mesh == previous[i].Mesh;
            if (!refit)
            {
                (tree,ordered) = AllocateTree(rays);
                permutation = new int[ordered.Length];
                previous = new MeshDraw[rays.Length];
            }
            try
            {
                int cursor = 0;
                for (int i=0; i<rays.Length; i++)
                {
                    if (refit && rays[i] == previous[i])
                        cursor += geometrySources[rays[i].Mesh].Indices.Length/3;
                    else PackTriangles(ordered,rays[i],i,ref cursor,refit);
                }
                if (cursor != 0) BuildTree(tree,ordered,0,cursor,0,refit);
                if (refit)
                {
                    TreeRefits++;
                    consecutiveRefits++;
                }
                else
                {
                    for (int i=0; i<ordered.Length; i++) permutation[ordered[i].Source] = i;
                    TreeBuilds++;
                    consecutiveRefits = 0;
                }
                rays.CopyTo(previous);
                revision++;
                return tree;
            }
            catch
            {
                // A failed transform may have overwritten some leaves. Force a rebuild.
                tree = [];
                throw;
            }
        }

        private MeshData[] geometrySources = [];
        private (Vector3 Min,Vector3 Max)[] bounds = [];
        private ulong[] views = [];
        private int[] mipCounts = [];

        private static (Vector3,Vector3) Bounds(MeshData mesh)
        {
            Vector3 min = new(float.MaxValue), max = new(float.MinValue);
            foreach (var v in mesh.Vertices)
            {
                min = Vector3.Min(min,v.Position);
                max = Vector3.Max(max,v.Position);
            }
            return (min,max);
        }

        private bool Outside(int mesh, Matrix4x4 mvp)
        {
            var (lo,hi) = bounds[mesh];
            int common = 63;
            for (int i=0; i<8 && common!=0; i++)
            {
                var p = Vector4.Transform(new Vector4((i&1)==0 ? lo.X : hi.X,
                    (i&2)==0 ? lo.Y : hi.Y, (i&4)==0 ? lo.Z : hi.Z, 1),mvp);
                common &= (p.X < -p.W ? 1 : 0) | (p.X > p.W ? 2 : 0) |
                          (p.Y < -p.W ? 4 : 0) | (p.Y > p.W ? 8 : 0) |
                          (p.Z < 0 ? 16 : 0) | (p.Z > p.W ? 32 : 0);
            }
            return common != 0;
        }

        private static long TreeWords(int count)
        {
            if (count == 0) return 0;
            if (count <= LeafSize) return 2 + 7*count;
            int half = count/2;
            return 2 + TreeWords(half) + TreeWords(count-half);
        }

        private (Vector4[],RayTriangle[]) AllocateTree(ReadOnlySpan<MeshDraw> draws)
        {
            long count = 0;
            foreach (var draw in draws)
            {
                if ((uint)draw.Mesh >= geometrySources.Length) throw new ArgumentException("Invalid mesh.");
                count += geometrySources[draw.Mesh].Indices.Length/3;
            }
            long words = count > MaxRayBufferBytes/64 ? long.MaxValue : HeaderWords+TreeWords((int)count)+(long)InstanceWords*draws.Length;
            if (words > MaxRayBufferBytes/16)
                throw new ArgumentException($"Ray scene exceeds the {MaxRayBufferBytes} byte storage range.");
            var data = new Vector4[words];
            return (data,new RayTriangle[count]);
        }

        private void PackTriangles(RayTriangle[] triangles, MeshDraw draw, int instance, ref int cursor, bool refit)
        {
            var mesh = geometrySources[draw.Mesh];
            var tint = draw.ReflectionColor;
            if (!(tint.LengthSquared() <= 1e10f) || Vector3.Min(tint,Vector3.Zero) != Vector3.Zero)
                throw new ArgumentException("Invalid linear reflection color.");
            Vector3 World(int i)
            {
                var v = Vector3.Transform(mesh.Vertices[(int)mesh.Indices[i]].Position,draw.Model);
                if (!float.IsFinite(v.LengthSquared())) throw new ArgumentException("Ray transform overflow.");
                return v;
            }
            Matrix4x4.Invert(draw.Model,out var inverse);
            var normalMatrix=Matrix4x4.Transpose(inverse);
            float Normal(int i)
            {
                var n=Vector3.Normalize(Vector3.TransformNormal(mesh.Vertices[(int)mesh.Indices[i]].Normal,normalMatrix));
                static int Encode(float component) => (int)MathF.Round((component+1)*511.5f);
                return BitConverter.Int32BitsToSingle(Encode(n.X) | (Encode(n.Y)<<10) | (Encode(n.Z)<<20));
            }
            Vector2 UV(int i) => mesh.Vertices[(int)mesh.Indices[i]].UV;
            var m = draw.Material ?? new SurfaceMaterial(.5f,0);
            for (int i=0; i<mesh.Indices.Length; i+=3)
            {
                int source = cursor++;
                triangles[refit ? permutation[source] : source] = new(World(i),World(i+1),World(i+2),
                    tint,draw.Visibility,m.Metallic*(1-m.Roughness),m.Roughness,source,m.Emission,UV(i),UV(i+1),UV(i+2),instance,
                    draw.PathMaterial?.Transmission>0 ? new(Normal(i),Normal(i+1),Normal(i+2)) : default);
            }
        }

        // Preorder layout. Each node points just past its subtree, so the shader needs no stack.
        private static int BuildTree(Vector4[] data, RayTriangle[] triangles, int start, int count, int offset, bool refit)
        {
            int node = HeaderWords+offset;
            Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
            var span = triangles.AsSpan(start,count);
            if (!refit || count <= LeafSize)
            {
                foreach (ref readonly var t in span)
                {
                    lo = Vector3.Min(lo,Vector3.Min(t.A,Vector3.Min(t.B,t.C)));
                    hi = Vector3.Max(hi,Vector3.Max(t.A,Vector3.Max(t.B,t.C)));
                }
            }
            int next = offset+2;
            if (count > LeafSize)
            {
                if (!refit)
                {
                    var size = hi-lo;
                    int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
                    span.Sort(AxisOrder[axis]);
                }
                int half = count/2;
                int left = HeaderWords+next;
                next = BuildTree(data,triangles,start,half,next,refit);
                int right = HeaderWords+next;
                next = BuildTree(data,triangles,start+half,count-half,next,refit);
                if (refit)
                {
                    static Vector3 XYZ(Vector4 v) => new(v.X,v.Y,v.Z);
                    lo = Vector3.Min(XYZ(data[left]),XYZ(data[right]));
                    hi = Vector3.Max(XYZ(data[left+1]),XYZ(data[right+1]));
                }
            }
            else
            {
                foreach (ref readonly var t in span)
                {
                    data[HeaderWords+next++] = new(t.A,(int)t.Flags);
                    data[HeaderWords+next++] = new(t.B,t.Mirror);
                    data[HeaderWords+next++] = new(t.C,t.Roughness);
                    data[HeaderWords+next++] = new(t.Tint,t.Emission);
                    data[HeaderWords+next++] = new(t.U.X,t.U.Y,t.V.X,t.V.Y);
                    data[HeaderWords+next++] = new(t.W,t.Instance,0);
                    data[HeaderWords+next++] = new(t.Normals,0);
                }
            }
            data[node] = new(lo,BitConverter.Int32BitsToSingle(next));
            data[node+1] = new(hi,count <= LeafSize ? count : 0);
            return next;
        }

        // Only replace descriptors for a slot whose fence has completed.
        private void EnsureCapacity(Slot slot, uint bytes)
        {
            var old = lightBuffers[slot.Index];
            if (old.Size >= bytes) return;
            var size = Math.Min(MaxRayBufferBytes,Math.Max(old.Size*2,bytes));
            var current = CreateBuffer(size,VK_BUFFER_USAGE_STORAGE_BUFFER_BIT);
            lightBuffers[slot.Index] = current;
            DestroyBuffer(old);
            VkDescriptorBufferInfo info = new() { buffer=current.Buffer,range=current.Size };
            VkWriteDescriptorSet write = new() { sType=VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
                dstBinding=1, descriptorCount=1, descriptorType=VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,
                pBufferInfo=&info };
            for (int i=0; i<views.Length; i++)
            {
                write.dstSet = descriptorSets[slot.Index*views.Length+i];
                D<vkUpdateDescriptorSets>()(device,1,&write,0,null);
            }
        }

        // The caller has waited for this slot. Other slots can still sample their previous maps.
        private void BindEnvironment(Slot slot, int environment)
        {
            if (slot.Environment == environment) return;
            VkDescriptorImageInfo image = new() { sampler=sampler, imageView=views[environment],
                imageLayout=VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL };
            VkWriteDescriptorSet write = new() { sType=VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
                dstBinding=2, descriptorCount=1, descriptorType=VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,
                pImageInfo=&image };
            for (int i=0; i<views.Length; i++)
            {
                write.dstSet = descriptorSets[slot.Index*views.Length+i];
                D<vkUpdateDescriptorSets>()(device,1,&write,0,null);
            }
            slot.Environment = environment;
        }
    }
}
