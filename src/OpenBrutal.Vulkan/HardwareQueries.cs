using System.Numerics;
using System.Runtime.InteropServices;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

public static unsafe partial class VulkanRuntime
{
    public sealed unsafe partial class SceneRenderer
    {
        private const uint Vulkan12 = (1u<<22) | (2u<<12);
        private const uint BuildInput = VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT |
            VK_BUFFER_USAGE_ACCELERATION_STRUCTURE_BUILD_INPUT_READ_ONLY_BIT_KHR;
        private static readonly string[] QueryExtensions =
            ["VK_KHR_acceleration_structure","VK_KHR_ray_query","VK_KHR_deferred_host_operations"];

        public bool HardwareQueries { get; private init; }
        public int BottomLevelBuilds => bottoms.Count;
        public int TopLevelBuilds { get; private set; }
        private VkPhysicalDeviceAccelerationStructurePropertiesKHR queryLimits;
        private ulong geometryAddress;
        private readonly Dictionary<int,Acceleration> bottoms = [];
        private QuerySlot[] querySlots = [];

        // Vulkan packs a row-major 3x4 transform followed by two 24:8 bitfields and an address.
        [StructLayout(LayoutKind.Sequential)]
        private struct InstanceRecord
        {
            public Vector4 X,Y,Z;
            public uint IndexMask,OffsetFlags;
            public ulong Address;
        }

        private sealed class QuerySlot
        {
            public ulong Revision = ulong.MaxValue;
            public Acceleration Top;
            public InstanceRecord[] Records = [];
            public BufferResource Inputs,Scratch;
            public readonly List<BufferResource> Temporary = [];
        }

        private readonly record struct Acceleration(ulong Handle,BufferResource Storage,ulong Address);

        private void CheckQuerySupport(VkPhysicalDeviceProperties properties,VkQueueFamilyProperties queueInfo)
        {
            if (properties.limits.maxPerStageDescriptorStorageBuffers<5 || properties.limits.maxDescriptorSetStorageBuffers<5)
                throw new VulkanUnavailableException("Hardware camera paths require five storage buffers.");
            if (properties.apiVersion < Vulkan12 || (queueInfo.queueFlags & VK_QUEUE_COMPUTE_BIT)==0)
                throw new VulkanUnavailableException("Ray queries require Vulkan 1.2 and a compute-capable graphics queue.");
            VkFormatProperties positionFormat = default;
            I<vkGetPhysicalDeviceFormatProperties>()(physical,VK_FORMAT_R32G32B32_SFLOAT,&positionFormat);
            if ((positionFormat.bufferFeatures & VK_FORMAT_FEATURE_ACCELERATION_STRUCTURE_VERTEX_BUFFER_BIT_KHR)==0)
                throw new VulkanUnavailableException("Triangle positions are unsupported by the device acceleration builder.");
            var names = GetArray<VkExtensionProperties>((count,data) =>
                I<vkEnumerateDeviceExtensionProperties>()(physical,null,count,data),"vkEnumerateDeviceExtensionProperties")
                .Select(p => ReadExtension(p)).ToHashSet();
            foreach (string name in QueryExtensions)
                if (!names.Contains(name)) throw new VulkanUnavailableException($"Missing {name}.");
            VkPhysicalDeviceRayQueryFeaturesKHR ray = new(){sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_QUERY_FEATURES_KHR};
            VkPhysicalDeviceAccelerationStructureFeaturesKHR accel = new()
                {sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ACCELERATION_STRUCTURE_FEATURES_KHR,pNext=&ray};
            VkPhysicalDeviceBufferDeviceAddressFeatures address = new()
                {sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES,pNext=&accel};
            VkPhysicalDeviceFeatures2 features = new(){sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2,pNext=&address};
            I<vkGetPhysicalDeviceFeatures2>()(physical,&features);
            if (ray.rayQuery==0 || accel.accelerationStructure==0 || address.bufferDeviceAddress==0)
                throw new VulkanUnavailableException("Ray queries, acceleration structures or buffer device addresses unavailable.");
            VkPhysicalDeviceAccelerationStructurePropertiesKHR limits = new()
                {sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ACCELERATION_STRUCTURE_PROPERTIES_KHR};
            VkPhysicalDeviceProperties2 info = new(){sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2,pNext=&limits};
            I<vkGetPhysicalDeviceProperties2>()(physical,&info);
            queryLimits=limits;
        }

        private nint CreateSceneDevice(VkDeviceCreateInfo info)
        {
            VkPhysicalDeviceRayQueryFeaturesKHR ray = new(){sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_QUERY_FEATURES_KHR,rayQuery=1};
            VkPhysicalDeviceAccelerationStructureFeaturesKHR accel = new()
                {sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ACCELERATION_STRUCTURE_FEATURES_KHR,pNext=&ray,accelerationStructure=1};
            VkPhysicalDeviceBufferDeviceAddressFeatures address = new()
                {sType=VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES,pNext=&accel,bufferDeviceAddress=1};
            var names = new List<string>();
            if (window != null) names.Add("VK_KHR_swapchain");
            if (HardwareQueries)
            {
                names.AddRange(QueryExtensions);
                info.pNext=&address;
            }
            byte** pointers = stackalloc byte*[names.Count];
            try
            {
                foreach (var name in names)
                {
                    pointers[info.enabledExtensionCount] = (byte*)Marshal.StringToCoTaskMemUTF8(name);
                    info.enabledExtensionCount++;
                }
                info.ppEnabledExtensionNames=pointers;
                nint dev=0;
                Check(I<vkCreateDevice>()(physical,&info,null,&dev),"vkCreateDevice(scene)");
                return dev;
            }
            finally
            {
                for (int i=0; i<info.enabledExtensionCount; i++) Marshal.FreeCoTaskMem((nint)pointers[i]);
            }
        }

        private ulong Address(BufferResource buffer)
        {
            VkBufferDeviceAddressInfo info = new(){sType=VK_STRUCTURE_TYPE_BUFFER_DEVICE_ADDRESS_INFO,buffer=buffer.Buffer};
            return D<vkGetBufferDeviceAddress>()(device,&info);
        }

        private void InitializeQueries()
        {
            querySlots = slots.Select(_ => new QuerySlot()).ToArray();
            cleanup.Push(() =>
            {
                foreach (var slot in querySlots)
                {
                    ReleaseAcceleration(slot.Top);
                    if (slot.Inputs.Buffer!=0) DestroyBuffer(slot.Inputs);
                    if (slot.Scratch.Buffer!=0) DestroyBuffer(slot.Scratch);
                    foreach (var temp in slot.Temporary) DestroyBuffer(temp);
                }
                foreach (var bottom in bottoms.Values) ReleaseAcceleration(bottom);
            });
        }

        private void ReleaseAcceleration(Acceleration accel)
        {
            if (accel.Handle==0) return;
            D<vkDestroyAccelerationStructureKHR>()(device,accel.Handle,null);
            DestroyBuffer(accel.Storage);
        }

        private Vector4[] UpdateInstances(ReadOnlySpan<MeshDraw> rays)
        {
            if (tree.Length!=0 && rays.SequenceEqual(previous)) { TreeReuses++; return tree; }
            if ((ulong)rays.Length > queryLimits.maxInstanceCount)
                throw new ArgumentException("Ray instance count exceeds the device limit.");
            foreach (var draw in rays)
            {
                if (!(draw.ReflectionColor.LengthSquared()<=1e10f) || Vector3.Min(draw.ReflectionColor,Vector3.Zero)!=Vector3.Zero)
                    throw new ArgumentException("Invalid linear reflection color.");
                if (ranges[draw.Mesh].IndexCount/3 > queryLimits.maxPrimitiveCount)
                    throw new ArgumentException("Mesh exceeds hardware primitive limit.");
            }
            if (HeaderWords+(2L+InstanceWords)*rays.Length>MaxRayBufferBytes/16)
                throw new ArgumentException("Ray instance data exceeds device storage range.");
            if (tree.Length!=HeaderWords+(2+InstanceWords)*rays.Length)
            {
                tree=new Vector4[HeaderWords+(2+InstanceWords)*rays.Length];
                previous=new MeshDraw[rays.Length];
            }
            bool changed = revision==0 || rays.Length!=instanceCount;
            for (int i=0;i<rays.Length;i++)
            {
                var draw=rays[i];
                var old=previous[i];
                changed |= old.Mesh!=draw.Mesh || old.Visibility!=draw.Visibility || old.Model!=draw.Model;
                var m=draw.Material ?? new SurfaceMaterial(.5f,0);
                var range=ranges[draw.Mesh];
                tree[HeaderWords+2*i]=new(draw.ReflectionColor,m.Emission);
                tree[HeaderWords+2*i+1]=new(BitConverter.Int32BitsToSingle((int)(range.VertexOffset/4)),
                    BitConverter.Int32BitsToSingle((int)(range.IndexOffset/4)),m.Metallic*(1-m.Roughness),m.Roughness);
            }
            if (changed) instanceRevision++;
            instanceCount=rays.Length;
            rays.CopyTo(previous);
            revision++;
            return tree;
        }

        private int instanceCount;
        private ulong instanceRevision;

        private void Grow(ref BufferResource buffer,ulong bytes,uint usage,bool local)
        {
            if (buffer.Size >= bytes && buffer.Buffer!=0) return;
            var next=CreateBuffer(Math.Max(bytes,64ul),usage,local);
            if (buffer.Buffer!=0) DestroyBuffer(buffer);
            buffer=next;
        }

        private void BuildAcceleration(nint cmd,QuerySlot slot,ref Acceleration target,
            VkAccelerationStructureGeometryKHR input,uint count,bool top)
        {
            int type=top ? VK_ACCELERATION_STRUCTURE_TYPE_TOP_LEVEL_KHR : VK_ACCELERATION_STRUCTURE_TYPE_BOTTOM_LEVEL_KHR;
            VkAccelerationStructureBuildGeometryInfoKHR build=new()
            {
                sType=VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_BUILD_GEOMETRY_INFO_KHR,type=type,
                flags=top ? 0 : VK_BUILD_ACCELERATION_STRUCTURE_PREFER_FAST_TRACE_BIT_KHR,
                mode=VK_BUILD_ACCELERATION_STRUCTURE_MODE_BUILD_KHR,geometryCount=1,pGeometries=&input
            };
            VkAccelerationStructureBuildSizesInfoKHR sizes=new(){sType=VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_BUILD_SIZES_INFO_KHR};
            D<vkGetAccelerationStructureBuildSizesKHR>()(device,VK_ACCELERATION_STRUCTURE_BUILD_TYPE_DEVICE_KHR,&build,&count,&sizes);
            if (target.Handle==0 || target.Storage.Size<sizes.accelerationStructureSize)
            {
                var storage=CreateBuffer(sizes.accelerationStructureSize,
                    VK_BUFFER_USAGE_ACCELERATION_STRUCTURE_STORAGE_BIT_KHR|VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT,true);
                VkAccelerationStructureCreateInfoKHR create=new(){sType=VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_CREATE_INFO_KHR,
                    buffer=storage.Buffer,size=storage.Size,type=type};
                ulong handle=0;
                try { Check(D<vkCreateAccelerationStructureKHR>()(device,&create,null,&handle),"vkCreateAccelerationStructureKHR"); }
                catch { DestroyBuffer(storage); throw; }
                ReleaseAcceleration(target);
                target=new(handle,storage,0);
            }
            ulong mask=queryLimits.minAccelerationStructureScratchOffsetAlignment-1;
            ulong bytes=sizes.buildScratchSize+mask;
            const uint scratchUsage=VK_BUFFER_USAGE_STORAGE_BUFFER_BIT|VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT;
            BufferResource scratch;
            if (top)
            {
                Grow(ref slot.Scratch,bytes,scratchUsage,true);
                scratch=slot.Scratch;
            }
            else
            {
                scratch=CreateBuffer(Math.Max(64ul,bytes),scratchUsage,true);
                slot.Temporary.Add(scratch);
            }
            build.scratchData.deviceAddress=(Address(scratch)+mask)&~mask;
            build.dstAccelerationStructure=target.Handle;
            VkAccelerationStructureBuildRangeInfoKHR range=new(){primitiveCount=count};
            var rangesPtr=&range;
            D<vkCmdBuildAccelerationStructuresKHR>()(cmd,1,&build,&rangesPtr);
            if (!top)
            {
                VkAccelerationStructureDeviceAddressInfoKHR address=new()
                    {sType=VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_DEVICE_ADDRESS_INFO_KHR,accelerationStructure=target.Handle};
                target=target with {Address=D<vkGetAccelerationStructureDeviceAddressKHR>()(device,&address)};
            }
        }

        private ulong Bottom(nint cmd,QuerySlot slot,int mesh)
        {
            if (bottoms.TryGetValue(mesh,out var existing)) return existing.Address;
            var range=ranges[mesh];
            VkAccelerationStructureGeometryKHR geo=new(){sType=VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_KHR,
                geometryType=VK_GEOMETRY_TYPE_TRIANGLES_KHR,flags=VK_GEOMETRY_OPAQUE_BIT_KHR};
            geo.geometry.triangles=new(){sType=VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_TRIANGLES_DATA_KHR,
                vertexFormat=VK_FORMAT_R32G32B32_SFLOAT,vertexStride=32,maxVertex=(uint)geometrySources[mesh].Vertices.Length-1,
                indexType=VK_INDEX_TYPE_UINT32};
            geo.geometry.triangles.vertexData.deviceAddress=geometryAddress+range.VertexOffset;
            geo.geometry.triangles.indexData.deviceAddress=geometryAddress+range.IndexOffset;
            Acceleration result=default;
            try { BuildAcceleration(cmd,slot,ref result,geo,range.IndexCount/3,false); }
            catch { ReleaseAcceleration(result); throw; }
            bottoms.Add(mesh,result);
            return result.Address;
        }

        private void AccelerationBarrier(nint cmd,uint destination)
        {
            VkMemoryBarrier barrier=new(){sType=VK_STRUCTURE_TYPE_MEMORY_BARRIER,
                srcAccessMask=VK_ACCESS_ACCELERATION_STRUCTURE_WRITE_BIT_KHR,dstAccessMask=VK_ACCESS_ACCELERATION_STRUCTURE_READ_BIT_KHR};
            D<vkCmdPipelineBarrier>()(cmd,VK_PIPELINE_STAGE_ACCELERATION_STRUCTURE_BUILD_BIT_KHR,destination,
                0,1,&barrier,0,null,0,null);
        }

        private void RecordAcceleration(nint cmd,int index)
        {
            var slot=querySlots[index];
            foreach (var temp in slot.Temporary) DestroyBuffer(temp);
            slot.Temporary.Clear();
            if (slot.Revision==instanceRevision) return;
            if (slot.Records.Length!=previous.Length) slot.Records=new InstanceRecord[previous.Length];
            var records=slot.Records;
            for (int i=0;i<records.Length;i++)
            {
                var draw=previous[i];
                var m=draw.Model;
                records[i]=new()
                {
                    X=new(m.M11,m.M21,m.M31,m.M41),Y=new(m.M12,m.M22,m.M32,m.M42),Z=new(m.M13,m.M23,m.M33,m.M43),
                    IndexMask=(uint)i|((uint)draw.Visibility<<24),Address=Bottom(cmd,slot,draw.Mesh)
                };
            }
            Grow(ref slot.Inputs,(ulong)records.Length*64,BuildInput,false);
            if (records.Length!=0) WriteBuffer(slot.Inputs,MemoryMarshal.AsBytes(records.AsSpan()));
            VkAccelerationStructureGeometryKHR geo=new(){sType=VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_KHR,
                geometryType=VK_GEOMETRY_TYPE_INSTANCES_KHR};
            geo.geometry.instances.sType=VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_INSTANCES_DATA_KHR;
            geo.geometry.instances.data.deviceAddress=Address(slot.Inputs);
            AccelerationBarrier(cmd,VK_PIPELINE_STAGE_ACCELERATION_STRUCTURE_BUILD_BIT_KHR);
            ulong old=slot.Top.Handle;
            BuildAcceleration(cmd,slot,ref slot.Top,geo,(uint)records.Length,true);
            TopLevelBuilds++;
            AccelerationBarrier(cmd,VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT|VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT);
            slot.Revision=instanceRevision;
            ulong handle=slot.Top.Handle;
            if (handle==old) return;
            VkWriteDescriptorSetAccelerationStructureKHR accel=new()
                {sType=VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET_ACCELERATION_STRUCTURE_KHR,accelerationStructureCount=1,pAccelerationStructures=&handle};
            VkWriteDescriptorSet write=new(){sType=VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,pNext=&accel,dstBinding=3,
                descriptorCount=1,descriptorType=VK_DESCRIPTOR_TYPE_ACCELERATION_STRUCTURE_KHR};
            for (int i=0;i<views.Length;i++)
            {
                write.dstSet=descriptorSets[index*views.Length+i];
                D<vkUpdateDescriptorSets>()(device,1,&write,0,null);
            }
        }
    }
}
