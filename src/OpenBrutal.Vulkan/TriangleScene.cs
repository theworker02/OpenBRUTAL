using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

public static unsafe partial class VulkanRuntime
{
    public sealed unsafe partial class SceneRenderer
    {
        private const int HeaderWords = SceneLighting.Words + 1, LeafSize = 6;
        public uint MaxRayBufferBytes { get; private set; }

        private readonly record struct RayTriangle(Vector3 A, Vector3 B, Vector3 C,
            Vector3 Tint, MeshVisibility Flags, float Mirror, float Roughness)
        {
            public Vector3 Center => (A+B+C)/3;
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
            if (count <= LeafSize) return 2 + 4*count;
            int half = count/2;
            return 2 + TreeWords(half) + TreeWords(count-half);
        }

        private (Vector4[],RayTriangle[]) AllocateTree(ReadOnlySpan<MeshDraw> draws)
        {
            long count = 0;
            foreach (var draw in draws)
            {
                if ((uint)draw.Mesh >= geometrySources.Length) throw new ArgumentException("Invalid mesh.");
                if ((draw.Visibility & (MeshVisibility.Shadow|MeshVisibility.Reflection)) != 0)
                    count += geometrySources[draw.Mesh].Indices.Length/3;
            }
            long words = count > MaxRayBufferBytes/64 ? long.MaxValue : HeaderWords+TreeWords((int)count);
            if (words > MaxRayBufferBytes/16)
                throw new ArgumentException($"Ray scene exceeds the {MaxRayBufferBytes} byte storage range.");
            var data = new Vector4[words];
            return (data,new RayTriangle[count]);
        }

        private void PackTriangles(RayTriangle[] triangles, MeshDraw draw, ref int cursor)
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
            var m = draw.Material ?? new SurfaceMaterial(.5f,0);
            for (int i=0; i<mesh.Indices.Length; i+=3)
                triangles[cursor++] = new(World(i),World(i+1),World(i+2),tint,draw.Visibility,
                    m.Metallic*(1-m.Roughness),m.Roughness);
        }

        // Preorder layout. Each node points just past its subtree, so the shader needs no stack.
        private static int BuildTree(Vector4[] data, RayTriangle[] triangles, int start, int count, int offset)
        {
            int node = HeaderWords+offset;
            if (offset == 0) data[2].Y = BitConverter.Int32BitsToSingle(data.Length-HeaderWords);
            Vector3 lo = new(float.MaxValue), hi = new(float.MinValue);
            var span = triangles.AsSpan(start,count);
            foreach (ref readonly var t in span)
            {
                lo = Vector3.Min(lo,Vector3.Min(t.A,Vector3.Min(t.B,t.C)));
                hi = Vector3.Max(hi,Vector3.Max(t.A,Vector3.Max(t.B,t.C)));
            }
            int next = offset+2;
            if (count > LeafSize)
            {
                var size = hi-lo;
                int axis = size.X >= size.Y && size.X >= size.Z ? 0 : size.Y >= size.Z ? 1 : 2;
                span.Sort((a,b) => a.Center[axis].CompareTo(b.Center[axis]));
                int half = count/2;
                next = BuildTree(data,triangles,start,half,next);
                next = BuildTree(data,triangles,start+half,count-half,next);
            }
            else
            {
                foreach (ref readonly var t in span)
                {
                    data[HeaderWords+next++] = new(t.A,(int)t.Flags);
                    data[HeaderWords+next++] = new(t.B,t.Mirror);
                    data[HeaderWords+next++] = new(t.C,t.Roughness);
                    data[HeaderWords+next++] = new(t.Tint,0);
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
