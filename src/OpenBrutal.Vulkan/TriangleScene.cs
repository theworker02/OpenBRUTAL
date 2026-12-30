using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

public static unsafe partial class VulkanRuntime
{
    public sealed unsafe partial class SceneRenderer
    {
        // std140 groups and triangle triples fit the Vulkan 1.0 minimum 16 KiB uniform range.
        public const int MaxRayMeshes = 32, MaxRayTriangles = 288;
        private const int TriangleStart = SceneLighting.Words + 3 * MaxRayMeshes;
        private const int FrameWords = TriangleStart + 3 * MaxRayTriangles;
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

        private void PackTriangles(Vector4[] data, MeshDraw draw, ref int first)
        {
            var mesh = geometrySources[draw.Mesh];
            int group = (int)data[2].Y, count = mesh.Indices.Length/3;
            if (group >= MaxRayMeshes || count > MaxRayTriangles-first)
                throw new ArgumentException("Ray geometry exceeds 32 meshes or 288 triangles.");
            var tint = draw.ReflectionColor;
            if (!(tint.LengthSquared() <= 1e10f) || Vector3.Min(tint,Vector3.Zero) != Vector3.Zero)
                throw new ArgumentException("Invalid linear reflection color.");
            Vector3 min = new(float.MaxValue), max = new(float.MinValue);
            int cursor = TriangleStart + first*3;
            foreach (var index in mesh.Indices)
            {
                var v = Vector3.Transform(mesh.Vertices[(int)index].Position,draw.Model);
                if (!float.IsFinite(v.LengthSquared())) throw new ArgumentException("Ray transform overflow.");
                min = Vector3.Min(min,v);
                max = Vector3.Max(max,v);
                data[cursor++] = new(v,0);
            }
            int header = SceneLighting.Words + 3*group;
            data[header] = new(min,first);
            data[header+1] = new(max,count);
            data[header+2] = new(tint,(int)draw.Visibility);
            data[2].Y++;
            first += count;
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
