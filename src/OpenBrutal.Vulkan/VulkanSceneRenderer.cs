using System.Numerics;
using System.Runtime.InteropServices;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

public enum RayBackend { Portable, PreferHardware, RequireHardware }

public enum TextureFilter { Nearest, Bilinear, Trilinear }

[Flags]
public enum MeshVisibility { None = 0, Camera = 1, Shadow = 2, Reflection = 4, All = 7 }

/// <summary>Camera-path material. RGB modulates ReflectionColor. Optional alpha replaces roughness.</summary>
public sealed record PathSurface(Vector2 Repeat, float Clearcoat=0, bool RoughnessFromAlpha=false, float LodBias=0,
    int? NormalTexture=null, float NormalStrength=1, float Transmission=0, float Ior=1.5f);

public readonly record struct MeshDraw(int Mesh, int Texture, Matrix4x4 Model)
{
    public MeshVisibility Visibility { get; init; } = MeshVisibility.Camera;
    public Vector3 ReflectionColor { get; init; } = Vector3.One;
    public PathSurface? PathMaterial { get; init; }
    public bool Sky { get; init; }
    public SurfaceMaterial? Material { get; init; }
}
public readonly record struct SceneFrame(Matrix4x4 ViewProjection, Vector3 LightDirection, float Ambient, ReadOnlyMemory<MeshDraw> Draws)
{
    public CameraPathOptions? CameraPaths { get; init; }
    public int ReflectionBounces { get; init; } = 1;
    public int PathDepth { get; init; } = 1;
    public int SampleSeed { get; init; }
    public int IndirectSamples { get; init; }
    public float IndirectStrength { get; init; } = 1;
    public int ShadowSamples { get; init; } = 1;
    public int? EnvironmentTexture { get; init; }
    public float EnvironmentRotation { get; init; }
    public SceneLighting? Lighting { get; init; }
}
public readonly record struct FrameTicket(long Renderer, ulong Serial, int Slot);
public sealed record SceneImage(int Width,int Height,ReadOnlyMemory<byte> Rgba,double? GpuMilliseconds)
{
    public void WritePpm(Stream destination)=>new VulkanTriangleResult(VulkanSmokeStatus.Succeeded,null,Width,Height,Rgba,0,null).WritePpm(destination);
}
public readonly record struct SceneRendererStats(ulong SubmittedFrames, int FrameSlots, long GeometryBytes, int Meshes, int Textures, ulong SwapchainBuilds, int TextureMemoryBlocks, ulong TextureReservedBytes);

public static unsafe partial class VulkanRuntime
{
    /// <summary>Persistent, single-thread-affine Vulkan 1.0 scene renderer. Immutable mesh and texture
    /// assets are uploaded once. Independent frame slots own their command pools, color/depth images,
    /// readback buffers and fences. Dispose before the optional caller-owned window.</summary>
    public sealed unsafe partial class SceneRenderer : IDisposable
    {
        private const uint ShaderStages=VK_SHADER_STAGE_VERTEX_BIT|VK_SHADER_STAGE_FRAGMENT_BIT;
        private const int ColorFormat=VK_FORMAT_R8G8B8A8_UNORM;
        private static int TextureFormat(TextureData texture) =>
            texture.IsSrgb ? VK_FORMAT_R8G8B8A8_SRGB : ColorFormat;
        private static long nextOwner;
        private readonly long owner=Interlocked.Increment(ref nextOwner);
        private readonly int thread=Environment.CurrentManagedThreadId;
        private readonly Stack<Action> cleanup=new();
        private readonly Dictionary<Type,Delegate> dispatch=new();
        private readonly GlfwWindow? window;
        private nint library,instance,physical,device,queue;
        private vkGetInstanceProcAddr get=null!;
        private vkGetDeviceProcAddr deviceGet=null!;
        private uint family,timestampBits;
        private float timestampPeriod;
        private VkPhysicalDeviceMemoryProperties memoryProperties;
        private int depthFormat;
        private ulong geometry,renderPass,pipelineLayout,pipeline,descriptorLayout,descriptorPool,sampler;
        private ulong surface,serial,swapchainBuilds;
        private GeometryRange[] ranges=[];
        private ulong[] descriptorSets=[];
        private BufferResource[] lightBuffers=[];
        private Slot[] slots=[];
        private bool disposed,faulted;
        private long geometryBytes;
        private int textureMemoryBlocks;private ulong textureReservedBytes;
        public string DeviceName {get;private set;}="";
        public int Width {get;}
        public int Height {get;}
        public SceneRendererStats Stats=>new(serial,slots.Length,geometryBytes,ranges.Length,descriptorSets.Length/slots.Length,swapchainBuilds,textureMemoryBlocks,textureReservedBytes);
        private readonly record struct GeometryRange(ulong VertexOffset,ulong IndexOffset,uint IndexCount);
        private readonly record struct BufferResource(ulong Buffer,ulong Memory,ulong Size);
        private readonly record struct ImageResource(ulong Image,ulong Memory,ulong View);
        private sealed class Slot
        {
            internal int Index, Environment;
            internal ulong TreeRevision;
            internal ulong Pool,Fence,Framebuffer,QueryPool,Acquire,AcquireFence;
            internal nint Command;
            internal ImageResource Color,Depth;
            internal BufferResource Readback;
            internal ulong Serial;
            internal bool Busy,Pending;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct Push
        {
            public Matrix4x4 Mvp;
            public Vector4 N0,N1,N2,Light;
        }
        public TextureFilter Filter { get; private init; }
        private SceneRenderer(int width,int height,GlfwWindow? window)
        { Width=width;Height=height;this.window=window; }

        /// <summary>Creates a renderer; unavailable hardware is distinct from actual initialization failure.
        /// The optional GLFW window must be on this thread. Offscreen extent remains fixed across desktop resizes.</summary>
        public static VulkanSmokeStatus TryCreate(int width,int height,IReadOnlyList<MeshData> meshes,IReadOnlyList<TextureData> textures,
            out SceneRenderer? renderer,out string? error,int frameSlots=2,GlfwWindow? window=null)
            => TryCreate(width,height,meshes,textures,TextureFilter.Nearest,out renderer,out error,frameSlots,window);

        public static VulkanSmokeStatus TryCreate(int width,int height,IReadOnlyList<MeshData> meshes,IReadOnlyList<TextureData> textures,
            TextureFilter filter,out SceneRenderer? renderer,out string? error,int frameSlots=2,GlfwWindow? window=null,RayBackend backend=RayBackend.Portable)
        {
            if (!Enum.IsDefined(backend)) throw new ArgumentOutOfRangeException(nameof(backend));
            if (!Enum.IsDefined(filter)) throw new ArgumentOutOfRangeException(nameof(filter));
            ArgumentNullException.ThrowIfNull(meshes);ArgumentNullException.ThrowIfNull(textures);
            if(width is <16 or >4096||height is <16 or >4096)throw new ArgumentOutOfRangeException(nameof(width));
            if(frameSlots is <1 or >3)throw new ArgumentOutOfRangeException(nameof(frameSlots));
            if(meshes.Count is <1 or >1024||textures.Count<1)throw new ArgumentException("Expected bounded mesh/texture sets.");
            var meshSnapshot=meshes.ToArray();var textureSnapshot=textures.ToArray();
            if(meshSnapshot.Any(x=>x is null)||textureSnapshot.Any(x=>x is null))throw new ArgumentException("Null asset.");
            if(meshSnapshot.Sum(x=>(long)x.Vertices.Length*32+x.Indices.Length*4L)>256L*1024*1024 ||
               textureSnapshot.Sum(x=>16L+x.ByteLength)>256L*1024*1024)throw new ArgumentException("Asset upload budget exceeded.");
            renderer=null;error=null;
            var candidate=new SceneRenderer(width,height,window) { Filter = filter, HardwareQueries = backend != RayBackend.Portable };
            try { candidate.Initialize(meshSnapshot,textureSnapshot,frameSlots);renderer=candidate;return VulkanSmokeStatus.Succeeded; }
            catch(VulkanUnavailableException ex)
            {
                candidate.Dispose();
                if (backend == RayBackend.PreferHardware)
                    return TryCreate(width,height,meshSnapshot,textureSnapshot,filter,out renderer,out error,frameSlots,window);
                error=ex.Message;
                return VulkanSmokeStatus.Unavailable;
            }
            catch(Exception ex) when(ex is InvalidOperationException or EntryPointNotFoundException or DllNotFoundException)
            {error=ex.Message;candidate.Dispose();return VulkanSmokeStatus.Failed;}
            catch{candidate.Dispose();throw;}
        }
        private T D<T>() where T:Delegate
        {
            if(dispatch.TryGetValue(typeof(T),out var value))return (T)value;
            var command=ResolveDevice<T>(deviceGet,device,typeof(T).Name);dispatch.Add(typeof(T),command);return command;
        }
        private T I<T>() where T:Delegate=>Resolve<T>(get,instance,typeof(T).Name);
        private T Own<T>(T resource,Action<T> destroy){cleanup.Push(()=>destroy(resource));return resource;}
        private void Initialize(MeshData[] meshes,TextureData[] textures,int frameSlots)
        {
            if(!OperatingSystem.IsWindows()&&!OperatingSystem.IsLinux()||IntPtr.Size!=8)
                throw new VulkanUnavailableException("A supported x64 desktop Vulkan platform is required.");
            if(!NativeLibrary.TryLoad(OperatingSystem.IsWindows()?"vulkan-1.dll":"libvulkan.so.1",out library))
                throw new VulkanUnavailableException("Vulkan loader not found.");
            Own(library,NativeLibrary.Free);
            get=Marshal.GetDelegateForFunctionPointer<vkGetInstanceProcAddr>(NativeLibrary.GetExport(library,"vkGetInstanceProcAddr"));
            VkApplicationInfo app=new(){sType=VK_STRUCTURE_TYPE_APPLICATION_INFO,apiVersion=HardwareQueries ? Vulkan12 : 1u<<22};
            VkInstanceCreateInfo ici=new(){sType=VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO,pApplicationInfo=&app};
            if(window is not null)
            {
                var ext=window.RequiredExtensions();
                if(ext.Names==0||ext.Count==0)throw new VulkanUnavailableException("GLFW Vulkan surface extensions unavailable.");
                ici.enabledExtensionCount=ext.Count;ici.ppEnabledExtensionNames=(byte**)ext.Names;
            }
            nint inst=0;int result=Resolve<vkCreateInstance>(get,0,"vkCreateInstance")(&ici,null,&inst);
            if(result==-9)throw new VulkanUnavailableException("No compatible Vulkan driver.");
            Check(result,"vkCreateInstance(scene)");instance=inst;Own(inst,h=>I<vkDestroyInstance>()(h,null));
            if(window is not null){surface=window.CreateSurface(instance);Own(surface,h=>I<vkDestroySurfaceKHR>()(instance,h,null));}
            var candidates=new List<Device>();
            var formatQuery=I<vkGetPhysicalDeviceFormatProperties>();
            var deviceProps=I<vkGetPhysicalDeviceProperties>();
            foreach(var d in GetDevices(get,instance))
            {
                VkPhysicalDeviceProperties props=new();deviceProps(d.Handle,&props);
                if(props.limits.maxImageDimension2D<(uint)Math.Max(Math.Max(Width,Height),textures.Max(t=>Math.Max(t.Width,t.Height))))continue;
                VkFormatProperties color=new(),depth=new();formatQuery(d.Handle,ColorFormat,&color);
                uint sampled = VK_FORMAT_FEATURE_SAMPLED_IMAGE_BIT;
                if (Filter != TextureFilter.Nearest) sampled |= VK_FORMAT_FEATURE_SAMPLED_IMAGE_FILTER_LINEAR_BIT;
                uint required = VK_FORMAT_FEATURE_COLOR_ATTACHMENT_BIT;
                if (textures.Any(t => !t.IsSrgb)) required |= sampled;
                if(window is not null)required|=VK_FORMAT_FEATURE_BLIT_SRC_BIT;
                if((color.optimalTilingFeatures&required)!=required)continue;
                if (textures.Any(t => t.IsSrgb))
                {
                    VkFormatProperties srgb = new();
                    formatQuery(d.Handle,VK_FORMAT_R8G8B8A8_SRGB,&srgb);
                    if ((srgb.optimalTilingFeatures & sampled) != sampled) continue;
                }
                formatQuery(d.Handle,VK_FORMAT_D32_SFLOAT,&depth);
                if((depth.optimalTilingFeatures&VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT)==0)
                {formatQuery(d.Handle,VK_FORMAT_D16_UNORM,&depth);if((depth.optimalTilingFeatures&VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT)==0)continue;}
                if(window is null){candidates.Add(d);continue;}
                if(!GetArray<VkExtensionProperties>((count,data)=>I<vkEnumerateDeviceExtensionProperties>()(d.Handle,null,count,data),"vkEnumerateDeviceExtensionProperties")
                    .Any(p=>ReadExtension(p)=="VK_KHR_swapchain"))continue;
                var families=d.Info.QueueFamilies.Where(q=>{uint supported=0;Check(I<vkGetPhysicalDeviceSurfaceSupportKHR>()(d.Handle,q.Index,surface,&supported),"vkGetPhysicalDeviceSurfaceSupportKHR");return supported!=0;}).ToArray();
                candidates.Add(d with {Info=d.Info with{QueueFamilies=families}});
            }
            var requiredQueues=HardwareQueries ? VulkanQueueCapabilities.Graphics|VulkanQueueCapabilities.Compute
                : VulkanQueueCapabilities.Graphics;
            var selected=VulkanDeviceSelector.Select(candidates.Select(c=>c.Info),requiredQueues);
            if(selected is null)throw new VulkanUnavailableException("No suitable graphics queue/color/depth formats.");
            var chosen=candidates.Single(c=>c.Info.Index==selected.Value.DeviceIndex);physical=chosen.Handle;family=selected.Value.QueueFamilyIndex;DeviceName=chosen.Info.Name;
            VkFormatProperties dp=new();formatQuery(physical,VK_FORMAT_D32_SFLOAT,&dp);
            depthFormat=(dp.optimalTilingFeatures&VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT)!=0?VK_FORMAT_D32_SFLOAT:VK_FORMAT_D16_UNORM;
            VkPhysicalDeviceProperties physicalProps=new();deviceProps(physical,&physicalProps);timestampPeriod=physicalProps.limits.timestampPeriod;
            MaxRayBufferBytes = Math.Min(physicalProps.limits.maxStorageBufferRange, (uint)int.MaxValue);
            var qprops=I<vkGetPhysicalDeviceQueueFamilyProperties>();uint qcount=0;qprops(physical,&qcount,null);
            if(qcount>MaxEnumeration||family>=qcount)throw new InvalidOperationException("Invalid queue family count.");
            var qarray=new VkQueueFamilyProperties[qcount];fixed(VkQueueFamilyProperties* ptr=qarray)qprops(physical,&qcount,ptr);
            if(family>=qcount)throw new InvalidOperationException("Queue family disappeared.");
            SupportsCameraPaths=(qarray[family].queueFlags & VK_QUEUE_COMPUTE_BIT)!=0 &&
                (ulong)Width*(ulong)Height*48 <= MaxRayBufferBytes;
            timestampBits=qarray[family].timestampValidBits;
            float priority=1;VkDeviceQueueCreateInfo q=new(){sType=VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO,queueFamilyIndex=family,queueCount=1,pQueuePriorities=&priority};
            VkDeviceCreateInfo dci=new(){sType=VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO,queueCreateInfoCount=1,pQueueCreateInfos=&q};
            if (HardwareQueries) CheckQuerySupport(physicalProps,qarray[family]);
            nint dev=CreateSceneDevice(dci);
            device=dev;deviceGet=I<vkGetDeviceProcAddr>();Own(dev,h=>I<vkDestroyDevice>()(h,null));
            nint qu=0;D<vkGetDeviceQueue>()(device,family,0,&qu);queue=qu;
            if(queue==0)throw new InvalidOperationException("Null graphics queue.");
            VkPhysicalDeviceMemoryProperties memory=new();I<vkGetPhysicalDeviceMemoryProperties>()(physical,&memory);memoryProperties=memory;
            slots=new Slot[frameSlots];
            CreateGeometry(meshes);
            if (HardwareQueries) InitializeQueries();
            CreateMaterials(textures);CreateRenderPassAndPipeline();
            for(int i=0;i<slots.Length;i++){slots[i]=CreateSlot();slots[i].Index=i;}
        }
        private BufferResource CreateBuffer(ulong size,uint usage,bool local=false)
        {
            ulong buffer=0,memory=0;
            try
            {
                VkBufferCreateInfo info=new(){sType=VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO,size=size,usage=usage,sharingMode=VK_SHARING_MODE_EXCLUSIVE};
                Check(D<vkCreateBuffer>()(device,&info,null,&buffer),"vkCreateBuffer(scene)");
                VkMemoryRequirements requirements=new();D<vkGetBufferMemoryRequirements>()(device,buffer,&requirements);
                VkMemoryAllocateInfo ai=new(){sType=VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,allocationSize=requirements.size,memoryTypeIndex=local ? SelectImageMemory(memoryProperties,requirements.memoryTypeBits) : SelectMemoryType(memoryProperties,requirements.memoryTypeBits)};
                VkMemoryAllocateFlagsInfo flags=new(){sType=VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_FLAGS_INFO,flags=VK_MEMORY_ALLOCATE_DEVICE_ADDRESS_BIT};
                if ((usage & VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT)!=0) ai.pNext=&flags;
                Check(D<vkAllocateMemory>()(device,&ai,null,&memory),"vkAllocateMemory(buffer)");
                Check(D<vkBindBufferMemory>()(device,buffer,memory,0),"vkBindBufferMemory(scene)");
                return new(buffer,memory,size);
            }
            catch{if(buffer!=0)D<vkDestroyBuffer>()(device,buffer,null);if(memory!=0)D<vkFreeMemory>()(device,memory,null);throw;}
        }
        private void DestroyBuffer(BufferResource b){D<vkDestroyBuffer>()(device,b.Buffer,null);D<vkFreeMemory>()(device,b.Memory,null);}
        private ImageResource CreateImage(int width,int height,int format,uint usage,uint aspect,uint levels=1)
        {
            ulong image=0,memory=0,view=0;
            try
            {
                VkImageCreateInfo info=new(){sType=VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,imageType=VK_IMAGE_TYPE_2D,format=format,extent=new(){width=(uint)width,height=(uint)height,depth=1},mipLevels=levels,arrayLayers=1,samples=(int)VK_SAMPLE_COUNT_1_BIT,tiling=VK_IMAGE_TILING_OPTIMAL,usage=usage,sharingMode=VK_SHARING_MODE_EXCLUSIVE,initialLayout=VK_IMAGE_LAYOUT_UNDEFINED};
                Check(D<vkCreateImage>()(device,&info,null,&image),"vkCreateImage(scene)");
                VkMemoryRequirements req=new();D<vkGetImageMemoryRequirements>()(device,image,&req);
                VkMemoryAllocateInfo ai=new(){sType=VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,allocationSize=req.size,memoryTypeIndex=SelectImageMemory(memoryProperties,req.memoryTypeBits)};
                Check(D<vkAllocateMemory>()(device,&ai,null,&memory),"vkAllocateMemory(image)");
                Check(D<vkBindImageMemory>()(device,image,memory,0),"vkBindImageMemory");
                VkImageViewCreateInfo vi=new(){sType=VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,image=image,viewType=VK_IMAGE_VIEW_TYPE_2D,format=format,subresourceRange=new(){aspectMask=aspect,levelCount=levels,layerCount=1}};
                Check(D<vkCreateImageView>()(device,&vi,null,&view),"vkCreateImageView");
                return new(image,memory,view);
            }
            catch{if(view!=0)D<vkDestroyImageView>()(device,view,null);if(image!=0)D<vkDestroyImage>()(device,image,null);if(memory!=0)D<vkFreeMemory>()(device,memory,null);throw;}
        }
        private void DestroyImage(ImageResource i){D<vkDestroyImageView>()(device,i.View,null);D<vkDestroyImage>()(device,i.Image,null);D<vkFreeMemory>()(device,i.Memory,null);}
        private void WriteBuffer(BufferResource b,ReadOnlySpan<byte> bytes,ulong offset=0)
        {
            if((ulong)bytes.Length>b.Size||offset>b.Size-(ulong)bytes.Length)throw new ArgumentOutOfRangeException(nameof(offset));
            void* mapped=null;Check(D<vkMapMemory>()(device,b.Memory,0,b.Size,0,&mapped),"vkMapMemory(write)");
            try{bytes.CopyTo(new Span<byte>((byte*)mapped+(nint)offset,bytes.Length));}finally{D<vkUnmapMemory>()(device,b.Memory);}
        }
        private void CreateGeometry(MeshData[] meshes)
        {
            geometrySources = meshes.ToArray();
            bounds = meshes.Select(Bounds).ToArray();
            if(sizeof(MeshVertex)!=32||sizeof(Push)!=128)throw new InvalidOperationException("Unexpected GPU data layout.");
            ranges=new GeometryRange[meshes.Length];ulong total=0;
            for(int i=0;i<meshes.Length;i++)
            {ulong vb=total;total+=checked((ulong)meshes[i].Vertices.Length*32);ulong ib=total;total+=checked((ulong)meshes[i].Indices.Length*4);ranges[i]=new(vb,ib,(uint)meshes[i].Indices.Length);}
            if (HardwareQueries && total>MaxRayBufferBytes)
                throw new VulkanUnavailableException("The packed mesh buffer exceeds the ray query storage range.");
            var buffer=Own(CreateBuffer(total,VK_BUFFER_USAGE_VERTEX_BUFFER_BIT|VK_BUFFER_USAGE_INDEX_BUFFER_BIT|(HardwareQueries ? BuildInput|VK_BUFFER_USAGE_STORAGE_BUFFER_BIT : 0)),DestroyBuffer);geometry=buffer.Buffer;geometryBytes=(long)total;
            if (HardwareQueries) geometryAddress=Address(buffer);
            for(int i=0;i<meshes.Length;i++){WriteBuffer(buffer,MemoryMarshal.AsBytes(meshes[i].Vertices),ranges[i].VertexOffset);WriteBuffer(buffer,MemoryMarshal.AsBytes(meshes[i].Indices),ranges[i].IndexOffset);}
        }
        private (ulong Pool,nint Command) CreateCommand()
        {
            ulong pool=0;
            VkCommandPoolCreateInfo pi=new(){sType=VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,queueFamilyIndex=family};
            Check(D<vkCreateCommandPool>()(device,&pi,null,&pool),"vkCreateCommandPool");
            try{VkCommandBufferAllocateInfo ai=new(){sType=VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,commandPool=pool,level=VK_COMMAND_BUFFER_LEVEL_PRIMARY,commandBufferCount=1};
                nint cmd=0;Check(D<vkAllocateCommandBuffers>()(device,&ai,&cmd),"vkAllocateCommandBuffers");return(pool,cmd);}
            catch{D<vkDestroyCommandPool>()(device,pool,null);throw;}
        }
        private ulong CreateFence()
        {ulong fence=0;VkFenceCreateInfo info=new(){sType=VK_STRUCTURE_TYPE_FENCE_CREATE_INFO};Check(D<vkCreateFence>()(device,&info,null,&fence),"vkCreateFence");return fence;}
        private ulong CreateSemaphore()
        {ulong s=0;VkSemaphoreCreateInfo info=new(){sType=VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO};Check(D<vkCreateSemaphore>()(device,&info,null,&s),"vkCreateSemaphore");return s;}
        private void Begin(nint cmd)
        {VkCommandBufferBeginInfo bi=new(){sType=VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,flags=VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT};Check(D<vkBeginCommandBuffer>()(cmd,&bi),"vkBeginCommandBuffer");}
        private void Wait(ulong fence)=>Check(D<vkWaitForFences>()(device,1,&fence,1,ulong.MaxValue),"vkWaitForFences");
        private void Submit(nint cmd,ulong fence,ulong wait=0,ulong signal=0)
        {
            uint stage=VK_PIPELINE_STAGE_TRANSFER_BIT;
            VkSubmitInfo si=new(){sType=VK_STRUCTURE_TYPE_SUBMIT_INFO,commandBufferCount=1,pCommandBuffers=&cmd,
                waitSemaphoreCount=wait==0?0u:1u,pWaitSemaphores=wait==0?null:&wait,pWaitDstStageMask=wait==0?null:&stage,
                signalSemaphoreCount=signal==0?0u:1u,pSignalSemaphores=signal==0?null:&signal};
            Check(D<vkQueueSubmit>()(queue,1,&si,fence),"vkQueueSubmit(scene)");
        }
        private void Transition(nint cmd,ulong image,int oldLayout,int newLayout,uint srcStage,uint dstStage,uint srcAccess,uint dstAccess,uint levels=1)
        {
            VkImageMemoryBarrier b=new(){sType=VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER,srcAccessMask=srcAccess,dstAccessMask=dstAccess,oldLayout=oldLayout,newLayout=newLayout,
                srcQueueFamilyIndex=uint.MaxValue,dstQueueFamilyIndex=uint.MaxValue,image=image,subresourceRange=new(){aspectMask=VK_IMAGE_ASPECT_COLOR_BIT,levelCount=levels,layerCount=1}};
            D<vkCmdPipelineBarrier>()(cmd,srcStage,dstStage,0,0,null,0,null,1,&b);
        }
        private void CreateMaterials(TextureData[] textures)
        {
            VkDescriptorSetLayoutBinding b=new(){binding=0,descriptorCount=1,descriptorType=VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,stageFlags=VK_SHADER_STAGE_FRAGMENT_BIT};
            VkDescriptorSetLayoutBinding* bindings=stackalloc VkDescriptorSetLayoutBinding[8];
            bindings[0]=b;
            bindings[2]=b; bindings[2].binding=2;
            bindings[1]=new(){binding=1,descriptorCount=1,descriptorType=VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,stageFlags=VK_SHADER_STAGE_FRAGMENT_BIT};
            bindings[3]=new(){binding=3,descriptorCount=1,descriptorType=VK_DESCRIPTOR_TYPE_ACCELERATION_STRUCTURE_KHR,stageFlags=VK_SHADER_STAGE_FRAGMENT_BIT};
            bindings[4]=bindings[1]; bindings[4].binding=4;
            int bindingCount = HardwareQueries ? 5 : 3;
            if (SupportsCameraPaths)
            {
                for (int i=1;i<bindingCount;i++) bindings[i].stageFlags |= VK_SHADER_STAGE_COMPUTE_BIT;
                bindings[bindingCount] = bindings[1]; bindings[bindingCount++].binding=5;
                bindings[bindingCount] = bindings[1]; bindings[bindingCount++].binding=6;
                bindings[bindingCount++]=new(){binding=7,descriptorCount=1,
                    descriptorType=VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,stageFlags=VK_SHADER_STAGE_COMPUTE_BIT};
            }
            VkDescriptorSetLayoutCreateInfo li=new(){sType=VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO,bindingCount=(uint)bindingCount,pBindings=bindings};
            ulong dl=0;Check(D<vkCreateDescriptorSetLayout>()(device,&li,null,&dl),"vkCreateDescriptorSetLayout");descriptorLayout=Own(dl,h=>D<vkDestroyDescriptorSetLayout>()(device,h,null));
            int texel = Filter == TextureFilter.Nearest ? VK_FILTER_NEAREST : VK_FILTER_LINEAR;
            int mip = Filter == TextureFilter.Trilinear ? VK_SAMPLER_MIPMAP_MODE_LINEAR : VK_SAMPLER_MIPMAP_MODE_NEAREST;
            VkSamplerCreateInfo si=new(){sType=VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,magFilter=texel,minFilter=texel,mipmapMode=mip,
                addressModeU=VK_SAMPLER_ADDRESS_MODE_REPEAT,addressModeV=VK_SAMPLER_ADDRESS_MODE_REPEAT,addressModeW=VK_SAMPLER_ADDRESS_MODE_REPEAT,maxAnisotropy=1,maxLod=textures.Max(t=>t.MipCount)-1};
            ulong s=0;Check(D<vkCreateSampler>()(device,&si,null,&s),"vkCreateSampler");sampler=Own(s,h=>D<vkDestroySampler>()(device,h,null));
            mapSources=textures;
            var images=CreateTextureImages(textures);
            views = images.Select(i => i.View).ToArray();
            mipCounts = textures.Select(t => t.MipCount).ToArray();
            for(int i=0;i<textures.Length;i++)UploadTexture(images[i],textures[i]);
            int count = textures.Length * slots.Length;
            lightBuffers = new BufferResource[slots.Length];
            for (int i=0; i<slots.Length; i++)
            {
                int index = i;
                lightBuffers[i] = CreateBuffer(HeaderWords*16, VK_BUFFER_USAGE_STORAGE_BUFFER_BIT);
                cleanup.Push(() => DestroyBuffer(lightBuffers[index]));
            }
            VkDescriptorPoolSize* sizes = stackalloc VkDescriptorPoolSize[3];
            sizes[0]=new(){type=VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,descriptorCount=2u*(uint)count};
            sizes[1]=new(){type=VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,descriptorCount=((HardwareQueries ? 2u : 1u)+(SupportsCameraPaths ? 3u : 0u))*(uint)count};
            sizes[2]=new(){type=VK_DESCRIPTOR_TYPE_ACCELERATION_STRUCTURE_KHR,descriptorCount=(uint)count};
            VkDescriptorPoolCreateInfo pi=new(){sType=VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO,maxSets=(uint)count,poolSizeCount=HardwareQueries ? 3u : 2u,pPoolSizes=sizes};
            ulong p=0;Check(D<vkCreateDescriptorPool>()(device,&pi,null,&p),"vkCreateDescriptorPool");descriptorPool=Own(p,h=>D<vkDestroyDescriptorPool>()(device,h,null));
            descriptorSets=new ulong[count];ulong[] layouts=Enumerable.Repeat(descriptorLayout,count).ToArray();
            fixed(ulong* l=layouts,sets=descriptorSets)
            {
                VkDescriptorSetAllocateInfo ai=new(){sType=VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO,descriptorPool=descriptorPool,descriptorSetCount=(uint)count,pSetLayouts=l};
                Check(D<vkAllocateDescriptorSets>()(device,&ai,sets),"vkAllocateDescriptorSets");
            }
            VkWriteDescriptorSet* writes = stackalloc VkWriteDescriptorSet[2];
            for(int i=0;i<count;i++)
            {
                var lighting=lightBuffers[i/textures.Length];
                VkDescriptorBufferInfo info=new(){buffer=lighting.Buffer,range=lighting.Size};
                VkDescriptorImageInfo image=new(){sampler=sampler,imageView=images[i%textures.Length].View,imageLayout=VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL};
                writes[0]=new(){sType=VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,dstSet=descriptorSets[i],descriptorCount=1,descriptorType=VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,pImageInfo=&image};
                writes[1]=new(){sType=VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,dstSet=descriptorSets[i],dstBinding=1,descriptorCount=1,descriptorType=VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,pBufferInfo=&info};
                D<vkUpdateDescriptorSets>()(device,2,writes,0,null);
                if (HardwareQueries)
                {
                    info.buffer=geometry;
                    info.range=(ulong)geometryBytes;
                    writes[1].dstBinding=4;
                    D<vkUpdateDescriptorSets>()(device,1,writes+1,0,null);
                }
                image.imageView=views[0];
                writes[0].dstBinding=2;
                D<vkUpdateDescriptorSets>()(device,1,writes,0,null);
            }
        }
        // Pack only optimal-tiled, sampled RGBA images together. No mixed buffer/image
        // granularity classes, aliasing, sparse or external resources are supported.
        private ImageResource[] CreateTextureImages(TextureData[] textures)
        {
            var handles=new ulong[textures.Length];var views=new ulong[textures.Length];
            var requirements=new MemoryBindingRequirement[textures.Length];ulong memory=0;bool owned=false;
            void Release()
            {
                foreach(ulong v in views)if(v!=0)D<vkDestroyImageView>()(device,v,null);
                foreach(ulong i in handles)if(i!=0)D<vkDestroyImage>()(device,i,null);
                if(memory!=0)D<vkFreeMemory>()(device,memory,null);
            }
            try
            {
                for(int i=0;i<textures.Length;i++)
                {
                    var texture=textures[i];ulong image=0;
                    VkImageCreateInfo info=new(){sType=VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,imageType=VK_IMAGE_TYPE_2D,format=TextureFormat(texture),
                        extent=new(){width=(uint)texture.Width,height=(uint)texture.Height,depth=1},mipLevels=(uint)texture.MipCount,arrayLayers=1,samples=(int)VK_SAMPLE_COUNT_1_BIT,
                        tiling=VK_IMAGE_TILING_OPTIMAL,usage=VK_IMAGE_USAGE_TRANSFER_DST_BIT|VK_IMAGE_USAGE_SAMPLED_BIT,sharingMode=VK_SHARING_MODE_EXCLUSIVE,initialLayout=VK_IMAGE_LAYOUT_UNDEFINED};
                    Check(D<vkCreateImage>()(device,&info,null,&image),"vkCreateImage(texture)");handles[i]=image;
                    VkMemoryRequirements req=new();D<vkGetImageMemoryRequirements>()(device,image,&req);requirements[i]=new(req.size,req.alignment,req.memoryTypeBits);
                }
                var plan=VulkanMemoryPacking.Plan(requirements);
                if(plan.CommonMemoryTypeBits==0)
                {
                    // Compatible common memory is not guaranteed. Fall back to separate allocations.
                    Release();Array.Clear(handles);var isolated=new ImageResource[textures.Length];
                    for(int i=0;i<textures.Length;i++)
                    {
                        var t=textures[i];isolated[i]=Own(CreateImage(t.Width,t.Height,TextureFormat(t),VK_IMAGE_USAGE_TRANSFER_DST_BIT|VK_IMAGE_USAGE_SAMPLED_BIT,VK_IMAGE_ASPECT_COLOR_BIT,(uint)t.MipCount),DestroyImage);
                        textureMemoryBlocks++;textureReservedBytes=checked(textureReservedBytes+requirements[i].Size);
                    }
                    owned=true;return isolated;
                }
                VkMemoryAllocateInfo allocation=new(){sType=VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,allocationSize=plan.TotalBytes,memoryTypeIndex=SelectImageMemory(memoryProperties,plan.CommonMemoryTypeBits)};
                ulong allocated=0;Check(D<vkAllocateMemory>()(device,&allocation,null,&allocated),"vkAllocateMemory(texture block)");memory=allocated;
                var images=new ImageResource[textures.Length];
                for(int i=0;i<textures.Length;i++)
                {
                    Check(D<vkBindImageMemory>()(device,handles[i],memory,plan.Offsets[i]),"vkBindImageMemory(texture range)");
                    VkImageViewCreateInfo vi=new(){sType=VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,image=handles[i],viewType=VK_IMAGE_VIEW_TYPE_2D,format=TextureFormat(textures[i]),subresourceRange=new(){aspectMask=VK_IMAGE_ASPECT_COLOR_BIT,levelCount=(uint)textures[i].MipCount,layerCount=1}};
                    ulong view=0;Check(D<vkCreateImageView>()(device,&vi,null,&view),"vkCreateImageView(texture)");views[i]=view;
                    images[i]=new(handles[i],memory,view);
                }
                cleanup.Push(Release);owned=true;textureMemoryBlocks=1;textureReservedBytes=plan.TotalBytes;return images;
            }
            finally{if(!owned)Release();}
        }
        private void UploadTexture(ImageResource image,TextureData texture)
        {
            var staging=CreateBuffer((ulong)texture.ByteLength,VK_BUFFER_USAGE_TRANSFER_SRC_BIT);
            ulong pool=0,fence=0;bool pending=false;
            try
            {
                uint levels=(uint)texture.MipCount;
                VkBufferImageCopy* regions=stackalloc VkBufferImageCopy[texture.MipCount];
                ulong offset=0;
                for(int i=0;i<texture.MipCount;i++)
                {
                    var mip=texture.GetMipLevel(i);
                    WriteBuffer(staging,mip.Rgba,offset);
                    regions[i]=new(){bufferOffset=offset,
                        imageSubresource=new(){aspectMask=VK_IMAGE_ASPECT_COLOR_BIT,mipLevel=(uint)i,layerCount=1},
                        imageExtent=new(){width=(uint)mip.Width,height=(uint)mip.Height,depth=1}};
                    offset+=(ulong)mip.Rgba.Length;
                }
                var cmd=CreateCommand();pool=cmd.Pool;fence=CreateFence();Begin(cmd.Command);
                Transition(cmd.Command,image.Image,VK_IMAGE_LAYOUT_UNDEFINED,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT,VK_PIPELINE_STAGE_TRANSFER_BIT,0,VK_ACCESS_TRANSFER_WRITE_BIT,levels);
                D<vkCmdCopyBufferToImage>()(cmd.Command,staging.Buffer,image.Image,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,levels,regions);
                Transition(cmd.Command,image.Image,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,VK_PIPELINE_STAGE_TRANSFER_BIT,VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT|(SupportsCameraPaths ? VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT : 0),VK_ACCESS_TRANSFER_WRITE_BIT,VK_ACCESS_SHADER_READ_BIT,levels);
                Check(D<vkEndCommandBuffer>()(cmd.Command),"vkEndCommandBuffer(upload)");Submit(cmd.Command,fence);pending=true;Wait(fence);pending=false;
            }
            finally{if(pending)_=D<vkDeviceWaitIdle>()(device);if(fence!=0)D<vkDestroyFence>()(device,fence,null);if(pool!=0)D<vkDestroyCommandPool>()(device,pool,null);DestroyBuffer(staging);}
        }
        private void CreateRenderPassAndPipeline()
        {
            VkAttachmentDescription* attachments=stackalloc VkAttachmentDescription[2];
            attachments[0]=new(){format=ColorFormat,samples=(int)VK_SAMPLE_COUNT_1_BIT,loadOp=VK_ATTACHMENT_LOAD_OP_CLEAR,storeOp=VK_ATTACHMENT_STORE_OP_STORE,stencilLoadOp=VK_ATTACHMENT_LOAD_OP_DONT_CARE,stencilStoreOp=VK_ATTACHMENT_STORE_OP_DONT_CARE,initialLayout=VK_IMAGE_LAYOUT_UNDEFINED,finalLayout=VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL};
            attachments[1]=new(){format=depthFormat,samples=(int)VK_SAMPLE_COUNT_1_BIT,loadOp=VK_ATTACHMENT_LOAD_OP_CLEAR,storeOp=VK_ATTACHMENT_STORE_OP_DONT_CARE,stencilLoadOp=VK_ATTACHMENT_LOAD_OP_DONT_CARE,stencilStoreOp=VK_ATTACHMENT_STORE_OP_DONT_CARE,initialLayout=VK_IMAGE_LAYOUT_UNDEFINED,finalLayout=VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL};
            VkAttachmentReference c=new(){attachment=0,layout=VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL},d=new(){attachment=1,layout=VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL};
            VkSubpassDescription sub=new(){pipelineBindPoint=VK_PIPELINE_BIND_POINT_GRAPHICS,colorAttachmentCount=1,pColorAttachments=&c,pDepthStencilAttachment=&d};
            // Slot reuse must order the next implicit UNDEFINED-to-attachment layout transition
            // after the preceding copy/blit read and preceding depth/color attachment accesses.
            // A fence protects host-side reuse; this explicit dependency describes the GPU hazard.
            const uint attachmentStages=VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT|
                VK_PIPELINE_STAGE_EARLY_FRAGMENT_TESTS_BIT|VK_PIPELINE_STAGE_LATE_FRAGMENT_TESTS_BIT;
            const uint attachmentWrites=VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT|VK_ACCESS_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT;
            VkSubpassDependency* deps=stackalloc VkSubpassDependency[2];
            deps[0]=new(){srcSubpass=uint.MaxValue,dstSubpass=0,
                srcStageMask=VK_PIPELINE_STAGE_TRANSFER_BIT|attachmentStages,dstStageMask=attachmentStages,
                srcAccessMask=VK_ACCESS_TRANSFER_READ_BIT|attachmentWrites,dstAccessMask=attachmentWrites};
            deps[1]=new(){srcSubpass=0,dstSubpass=uint.MaxValue,
                srcStageMask=VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,dstStageMask=VK_PIPELINE_STAGE_TRANSFER_BIT,
                srcAccessMask=VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT,dstAccessMask=VK_ACCESS_TRANSFER_READ_BIT};
            VkRenderPassCreateInfo ri=new(){sType=VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO,attachmentCount=2,pAttachments=attachments,subpassCount=1,pSubpasses=&sub,dependencyCount=2,pDependencies=deps};
            ulong rp=0;Check(D<vkCreateRenderPass>()(device,&ri,null,&rp),"vkCreateRenderPass(scene)");renderPass=Own(rp,h=>D<vkDestroyRenderPass>()(device,h,null));
            VkPushConstantRange range=new(){stageFlags=ShaderStages,size=128};ulong descriptor=descriptorLayout;
            VkPipelineLayoutCreateInfo li=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,setLayoutCount=1,pSetLayouts=&descriptor,pushConstantRangeCount=1,pPushConstantRanges=&range};
            ulong pl=0;Check(D<vkCreatePipelineLayout>()(device,&li,null,&pl),"vkCreatePipelineLayout");pipelineLayout=Own(pl,h=>D<vkDestroyPipelineLayout>()(device,h,null));
            ulong vert=Own(CreateShader(device,D<vkCreateShaderModule>(),MeshShaders.Vertex),h=>D<vkDestroyShaderModule>()(device,h,null));
            ulong frag=Own(CreateShader(device,D<vkCreateShaderModule>(),HardwareQueries ? MeshShaders.QueryFragment : MeshShaders.Fragment),h=>D<vkDestroyShaderModule>()(device,h,null));
            byte* main=stackalloc byte[]{(byte)'m',(byte)'a',(byte)'i',(byte)'n',0};
            VkPipelineShaderStageCreateInfo* stages=stackalloc VkPipelineShaderStageCreateInfo[2];
            stages[0]=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,stage=(int)VK_SHADER_STAGE_VERTEX_BIT,module=vert,pName=main};
            stages[1]=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,stage=(int)VK_SHADER_STAGE_FRAGMENT_BIT,module=frag,pName=main};
            VkVertexInputBindingDescription binding=new(){binding=0,stride=32,inputRate=VK_VERTEX_INPUT_RATE_VERTEX};
            VkVertexInputAttributeDescription* attrs=stackalloc VkVertexInputAttributeDescription[3];
            attrs[0]=new(){location=0,format=VK_FORMAT_R32G32B32_SFLOAT,offset=0};attrs[1]=new(){location=1,format=VK_FORMAT_R32G32B32_SFLOAT,offset=12};attrs[2]=new(){location=2,format=VK_FORMAT_R32G32_SFLOAT,offset=24};
            VkPipelineVertexInputStateCreateInfo vi=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO,vertexBindingDescriptionCount=1,pVertexBindingDescriptions=&binding,vertexAttributeDescriptionCount=3,pVertexAttributeDescriptions=attrs};
            VkPipelineInputAssemblyStateCreateInfo ia=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,topology=VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST};
            VkViewport viewport=new(){width=Width,height=Height,minDepth=0,maxDepth=1};VkRect2D scissor=new(){extent=new(){width=(uint)Width,height=(uint)Height}};
            VkPipelineViewportStateCreateInfo vs=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,viewportCount=1,pViewports=&viewport,scissorCount=1,pScissors=&scissor};
            VkPipelineRasterizationStateCreateInfo rs=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,polygonMode=VK_POLYGON_MODE_FILL,cullMode=VK_CULL_MODE_NONE,frontFace=VK_FRONT_FACE_COUNTER_CLOCKWISE,lineWidth=1};
            VkPipelineMultisampleStateCreateInfo ms=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,rasterizationSamples=(int)VK_SAMPLE_COUNT_1_BIT};
            VkPipelineDepthStencilStateCreateInfo ds=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO,depthTestEnable=1,depthWriteEnable=1,depthCompareOp=VK_COMPARE_OP_LESS,maxDepthBounds=1};
            VkPipelineColorBlendAttachmentState cb=new(){colorWriteMask=VK_COLOR_COMPONENT_R_BIT|VK_COLOR_COMPONENT_G_BIT|VK_COLOR_COMPONENT_B_BIT|VK_COLOR_COMPONENT_A_BIT};
            VkPipelineColorBlendStateCreateInfo blend=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,attachmentCount=1,pAttachments=&cb};
            VkGraphicsPipelineCreateInfo info=new(){sType=VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,stageCount=2,pStages=stages,pVertexInputState=&vi,pInputAssemblyState=&ia,pViewportState=&vs,pRasterizationState=&rs,pMultisampleState=&ms,pDepthStencilState=&ds,pColorBlendState=&blend,layout=pipelineLayout,renderPass=renderPass,basePipelineIndex=-1};
            ulong pipe=0;int result=D<vkCreateGraphicsPipelines>()(device,0,1,&info,null,&pipe);
            if(pipe!=0)pipeline=Own(pipe,h=>D<vkDestroyPipeline>()(device,h,null));Check(result,"vkCreateGraphicsPipelines(scene)");
            if (SupportsCameraPaths)
            {
                vi.vertexBindingDescriptionCount=vi.vertexAttributeDescriptionCount=0;
                ds.depthTestEnable=ds.depthWriteEnable=0;
                stages[0].module=Own(CreateShader(device,D<vkCreateShaderModule>(),MeshShaders.ResolveVertex),h=>D<vkDestroyShaderModule>()(device,h,null));
                stages[1].module=Own(CreateShader(device,D<vkCreateShaderModule>(),MeshShaders.ResolveFragment),h=>D<vkDestroyShaderModule>()(device,h,null));
                pipe=0;
                result=D<vkCreateGraphicsPipelines>()(device,0,1,&info,null,&pipe);
                if (pipe!=0) resolvePipeline=Own(pipe,h=>D<vkDestroyPipeline>()(device,h,null));
                Check(result,"vkCreateGraphicsPipelines(resolve)");
            }
        }
        private Slot CreateSlot()
        {
            var slot=new Slot();var c=CreateCommand();slot.Pool=Own(c.Pool,h=>D<vkDestroyCommandPool>()(device,h,null));slot.Command=c.Command;
            slot.Fence=Own(CreateFence(),h=>D<vkDestroyFence>()(device,h,null));
            slot.Color=Own(CreateImage(Width,Height,ColorFormat,VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT|VK_IMAGE_USAGE_TRANSFER_SRC_BIT,VK_IMAGE_ASPECT_COLOR_BIT),DestroyImage);
            slot.Depth=Own(CreateImage(Width,Height,depthFormat,VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT,VK_IMAGE_ASPECT_DEPTH_BIT),DestroyImage);
            slot.Readback=Own(CreateBuffer((ulong)Width*(ulong)Height*4,VK_BUFFER_USAGE_TRANSFER_DST_BIT),DestroyBuffer);
            ulong* views=stackalloc ulong[]{slot.Color.View,slot.Depth.View};
            VkFramebufferCreateInfo fi=new(){sType=VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO,renderPass=renderPass,attachmentCount=2,pAttachments=views,width=(uint)Width,height=(uint)Height,layers=1};
            ulong fb=0;Check(D<vkCreateFramebuffer>()(device,&fi,null,&fb),"vkCreateFramebuffer(scene)");slot.Framebuffer=Own(fb,h=>D<vkDestroyFramebuffer>()(device,h,null));
            if(timestampBits>0&&timestampPeriod>0)
            {VkQueryPoolCreateInfo qi=new(){sType=VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO,queryType=VK_QUERY_TYPE_TIMESTAMP,queryCount=2};ulong qp=0;Check(D<vkCreateQueryPool>()(device,&qi,null,&qp),"vkCreateQueryPool");slot.QueryPool=Own(qp,h=>D<vkDestroyQueryPool>()(device,h,null));}
            if(window is not null){slot.Acquire=Own(CreateSemaphore(),h=>D<vkDestroySemaphore>()(device,h,null));slot.AcquireFence=Own(CreateFence(),h=>D<vkDestroyFence>()(device,h,null));}
            return slot;
        }
        private static bool Finite(Matrix4x4 m)=>float.IsFinite(m.M11)&&float.IsFinite(m.M12)&&float.IsFinite(m.M13)&&float.IsFinite(m.M14)&&
            float.IsFinite(m.M21)&&float.IsFinite(m.M22)&&float.IsFinite(m.M23)&&float.IsFinite(m.M24)&&
            float.IsFinite(m.M31)&&float.IsFinite(m.M32)&&float.IsFinite(m.M33)&&float.IsFinite(m.M34)&&
            float.IsFinite(m.M41)&&float.IsFinite(m.M42)&&float.IsFinite(m.M43)&&float.IsFinite(m.M44);
        private readonly record struct Prepared((MeshDraw Draw,Push Constants)[] Draws, Vector4[]? Data, int Environment, SceneFrame Frame);
        private Prepared Prepare(SceneFrame frame)
        {
            if(!Finite(frame.ViewProjection) || frame.Draws.Length>16384) throw new ArgumentException("Invalid scene frame.");
            Vector4 light = default;
            if (frame.Lighting == null)
            {
                if (!float.IsFinite(frame.LightDirection.LengthSquared()) || frame.LightDirection.LengthSquared()<1e-12f ||
                    !(frame.Ambient is >= 0 and <= 1)) throw new ArgumentException("Invalid directional lighting.");
                light = new(Vector3.Normalize(frame.LightDirection),frame.Ambient);
            }
            int env = frame.EnvironmentTexture ?? 0;
            if ((uint)env >= views.Length || !float.IsFinite(frame.EnvironmentRotation) ||
                (frame.EnvironmentTexture.HasValue && frame.Lighting == null))
                throw new ArgumentException("Invalid environment or missing scene lighting.");
            if (frame.ReflectionBounces is < 1 or > 8 || frame.ShadowSamples is < 1 or > 16)
                throw new ArgumentException("Expected 1-8 reflection bounces and 1-16 shadow samples.");
            if (frame.PathDepth is < 1 or > 8)
                throw new ArgumentException("Expected a path depth between one and eight.");
            if (frame.IndirectSamples != 0 && frame.Lighting == null)
                throw new ArgumentException("Indirect light requires SceneLighting.");
            if (frame.IndirectSamples is < 0 or > 16 || !(frame.IndirectStrength is >= 0 and <= 8))
                throw new ArgumentException("Expected 0-16 indirect samples and strength in [0,8].");
            if (frame.CameraPaths!=null) ValidateCamera(frame);
            var rays = frame.Lighting == null ? Array.Empty<MeshDraw>() : new MeshDraw[frame.Draws.Length];
            int visible = 0, cursor = 0;
            var draws=new (MeshDraw,Push)[frame.Draws.Length];
            for(int i=0;i<draws.Length;i++)
            {
                var draw=frame.Draws.Span[i];var m=draw.Model;
                if((uint)draw.Mesh>=(uint)ranges.Length||(uint)draw.Texture>=(uint)(descriptorSets.Length/slots.Length)||!Finite(m)||
                   m.M14!=0||m.M24!=0||m.M34!=0||m.M44!=1||!Matrix4x4.Invert(m,out var inverse)||!Finite(inverse))throw new ArgumentException("Invalid mesh, material or affine transform.");
                Matrix4x4 normal=Matrix4x4.Transpose(inverse),mvp=m*frame.ViewProjection;
                if(!Finite(mvp))throw new ArgumentException("Nonfinite MVP.");
                if (frame.Lighting == null && draw.Material != null)
                    throw new ArgumentException("Surface materials require SceneLighting.");
                var packed = frame.Lighting?.Pack(draw.Material) ?? light;
                if ((draw.Visibility & ~MeshVisibility.All) != 0)
                    throw new ArgumentException("Invalid mesh visibility.");
                if (draw.Sky)
                {
                    if (!frame.EnvironmentTexture.HasValue || draw.Visibility != MeshVisibility.Camera)
                        throw new ArgumentException("Sky requires a panorama and camera-only visibility.");
                    packed.W = -100;
                }
                bool primary = frame.CameraPaths != null && !draw.Sky && draw.Material.GetValueOrDefault().Proxy == 0 &&
                    (draw.Visibility & MeshVisibility.Camera)!=0;
                if (primary || (draw.Visibility & (MeshVisibility.Shadow | MeshVisibility.Reflection)) != 0)
                {
                    if (frame.Lighting == null) throw new ArgumentException("Ray visibility requires SceneLighting.");
                    rays[cursor++] = draw;
                }
                if (frame.CameraPaths!=null || (draw.Visibility & MeshVisibility.Camera) == 0 || Outside(draw.Mesh,mvp)) continue;
                draws[visible++]=(draw,new Push{Mvp=mvp,N0=new(normal.M11,normal.M12,normal.M13,m.M41),
                    N1=new(normal.M21,normal.M22,normal.M23,m.M42),N2=new(normal.M31,normal.M32,normal.M33,m.M43),
                    Light=packed});
            }
            Vector4[]? data = null;
            if (frame.Lighting != null)
            {
                if (frame.CameraPaths!=null) ValidateMaps(rays.AsSpan(0,cursor));
                data = HardwareQueries ? UpdateInstances(rays.AsSpan(0,cursor)) : UpdateTree(rays.AsSpan(0,cursor));
                frame.Lighting.Data.CopyTo(data,0);
                data[2].Y = BitConverter.Int32BitsToSingle(data.Length-HeaderWords-InstanceWords*cursor);
                data[2].Z = frame.EnvironmentTexture.HasValue ? mipCounts[env] : 0;
                data[2].W = frame.EnvironmentRotation;
                data[SceneLighting.Words+1] = new(frame.PathDepth,BitConverter.Int32BitsToSingle(frame.SampleSeed),0,0);
                data[SceneLighting.Words] = new(frame.ReflectionBounces,frame.ShadowSamples,
                    frame.IndirectSamples,frame.IndirectStrength);
            }
            Array.Resize(ref draws,visible);
            return new(draws,data,env,frame);
        }
        private void RecordDraw(Slot s,Prepared prepared,bool readback,bool accumulateOnly=false)
        {
            bool camera = prepared.Frame.CameraPaths != null;
            if (camera) PrepareCamera(s,prepared.Frame,prepared.Data!);
            else historyValid=false;
            if (prepared.Data is { } data)
            {
                EnsureCapacity(s,(uint)data.Length*16);
                BindEnvironment(s,prepared.Environment);
                int words = s.TreeRevision == revision ? HeaderWords : data.Length;
                WriteBuffer(lightBuffers[s.Index],MemoryMarshal.AsBytes(data.AsSpan(0,words)));
                s.TreeRevision = camera || lastRevision==revision ? revision : 0;
            }
            var draws = prepared.Draws;
            nint cmd=s.Command;
            Check(D<vkResetCommandPool>()(device,s.Pool,0),"vkResetCommandPool");ulong fence=s.Fence;Check(D<vkResetFences>()(device,1,&fence),"vkResetFences");
            Begin(cmd);
            if (HardwareQueries) RecordAcceleration(cmd,s.Index);
            if(s.QueryPool!=0){D<vkCmdResetQueryPool>()(cmd,s.QueryPool,0,2);D<vkCmdWriteTimestamp>()(cmd,(int)VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT,s.QueryPool,0);}
            if (camera) TraceCamera(cmd,s);
            if (accumulateOnly) return;
            VkClearValue* clear=stackalloc VkClearValue[2];clear[0]=new();clear[0].color.float32[0]=.025f;clear[0].color.float32[1]=.04f;clear[0].color.float32[2]=.07f;clear[0].color.float32[3]=1;
            clear[1]=new();clear[1].depthStencil.depth=1;
            VkRenderPassBeginInfo ri=new(){sType=VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO,renderPass=renderPass,framebuffer=s.Framebuffer,renderArea=new(){extent=new(){width=(uint)Width,height=(uint)Height}},clearValueCount=2,pClearValues=clear};
            D<vkCmdBeginRenderPass>()(cmd,&ri,VK_SUBPASS_CONTENTS_INLINE);if (camera) ResolveCamera(cmd,s,prepared.Frame);
            else D<vkCmdBindPipeline>()(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,pipeline);
            foreach(var draw in draws)
            {
                var range=ranges[draw.Draw.Mesh];ulong buffer=geometry,offset=range.VertexOffset,set=descriptorSets[s.Index*(descriptorSets.Length/slots.Length)+draw.Draw.Texture];Push push=draw.Constants;
                D<vkCmdBindVertexBuffers>()(cmd,0,1,&buffer,&offset);D<vkCmdBindIndexBuffer>()(cmd,geometry,range.IndexOffset,VK_INDEX_TYPE_UINT32);
                D<vkCmdBindDescriptorSets>()(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,pipelineLayout,0,1,&set,0,null);
                D<vkCmdPushConstants>()(cmd,pipelineLayout,ShaderStages,0,128,&push);
                D<vkCmdDrawIndexed>()(cmd,range.IndexCount,1,0,0,0);
            }
            D<vkCmdEndRenderPass>()(cmd);
            if(readback)
            {
                VkBufferImageCopy region=new(){imageSubresource=new(){aspectMask=VK_IMAGE_ASPECT_COLOR_BIT,layerCount=1},imageExtent=new(){width=(uint)Width,height=(uint)Height,depth=1}};
                D<vkCmdCopyImageToBuffer>()(cmd,s.Color.Image,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL,s.Readback.Buffer,1,&region);
                var (masks,b)=VulkanSynchronization.TransferToHost(s.Readback.Buffer,s.Readback.Size);
                D<vkCmdPipelineBarrier>()(cmd,masks.SourceStages,masks.DestinationStages,0,0,null,1,&b,0,null);
            }
        }
        private void EndRecord(Slot s)
        {if(s.QueryPool!=0)D<vkCmdWriteTimestamp>()(s.Command,(int)VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT,s.QueryPool,1);Check(D<vkEndCommandBuffer>()(s.Command),"vkEndCommandBuffer");}
        private double? GpuTime(Slot s)
        {
            if(s.QueryPool==0)return null;
            ulong* times=stackalloc ulong[2];Check(D<vkGetQueryPoolResults>()(device,s.QueryPool,0,2,16,times,8,VK_QUERY_RESULT_64_BIT),"vkGetQueryPoolResults");
            ulong mask=timestampBits>=64?ulong.MaxValue:(1ul<<(int)timestampBits)-1;
            return ((times[1]-times[0])&mask)*(double)timestampPeriod/1e6;
        }
        /// <summary>Submit an offscreen frame without waiting. Every ticket must be collected before its slot can be reused.</summary>
        public FrameTicket SubmitFrame(SceneFrame frame)
        {
            CheckUsable();if(window is not null)throw new InvalidOperationException("Use PresentFrame with a window renderer.");
            var draws=Prepare(frame);int i=Array.FindIndex(slots,s=>!s.Busy);
            if(i<0)throw new InvalidOperationException("All frame slots are occupied; collect a ticket first.");
            var s=slots[i];ulong next=checked(serial+1);
            try{RecordDraw(s,draws,true);EndRecord(s);Submit(s.Command,s.Fence);s.Serial=serial=next;s.Busy=s.Pending=true;return new(owner,next,i);}
            catch{faulted=true;throw;}
        }
        public SceneImage Collect(FrameTicket ticket)
        {
            var pixels = new byte[checked(Width*Height*4)];
            var gpu = CollectInto(ticket,pixels);
            return new(Width,Height,pixels,gpu);
        }

        /// <summary>Wait for a frame and reuse caller-owned RGBA storage. Returns GPU milliseconds when available.</summary>
        public double? CollectInto(FrameTicket ticket, Span<byte> destination)
        {
            int length = checked(Width*Height*4);
            if (destination.Length < length) throw new ArgumentException("RGBA destination too small.",nameof(destination));
            CheckUsable();if(ticket.Renderer!=owner||(uint)ticket.Slot>=(uint)slots.Length)throw new ArgumentException("Foreign frame ticket.",nameof(ticket));
            var s=slots[ticket.Slot];if(!s.Busy||s.Serial!=ticket.Serial)throw new InvalidOperationException("Stale or already collected frame ticket.");
            try
            {
                Wait(s.Fence);s.Pending=false;
                double? gpu=GpuTime(s);void* p=null;Check(D<vkMapMemory>()(device,s.Readback.Memory,0,s.Readback.Size,0,&p),"vkMapMemory(scene readback)");
                try{new ReadOnlySpan<byte>(p,length).CopyTo(destination);}finally{D<vkUnmapMemory>()(device,s.Readback.Memory);}
                s.Busy=false;return gpu;
            }
            catch{faulted=true;throw;}
        }
        public SceneImage Render(SceneFrame frame)=>Collect(SubmitFrame(frame));
        private void CheckUsable()
        {ObjectDisposedException.ThrowIf(disposed,this);if(Environment.CurrentManagedThreadId!=thread)throw new InvalidOperationException("Renderer accessed from a foreign thread.");if(faulted)throw new InvalidOperationException("Renderer is faulted; dispose it.");}
        public void Dispose()
        {
            if(disposed)return;
            if(Environment.CurrentManagedThreadId!=thread)throw new InvalidOperationException("Renderer must be disposed on its owning thread.");
            disposed=true;
            if(device!=0)_=D<vkDeviceWaitIdle>()(device);
            DestroySwapchain();
            while(cleanup.TryPop(out var destroy))destroy();
            dispatch.Clear();
        }
    }
}
