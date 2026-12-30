using System.Numerics;
using OpenBrutal.Graphics;
using System.Runtime.InteropServices;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

/// <summary>Opt in to compute camera rays. History counts frames. A zero filter radius disables denoising.</summary>
public sealed record CameraPathOptions(int Samples=1, int HistoryFrames=16, int DenoiseRadius=2, bool ResetHistory=false);

public static unsafe partial class VulkanRuntime
{
    public sealed unsafe partial class SceneRenderer
    {
        public bool SupportsCameraPaths { get; private set; }
        public ulong CameraFrames { get; private set; }
        private ulong cameraPipeline,resolvePipeline,lastRevision;
        private readonly BufferResource[] historyBuffers = new BufferResource[2];
        private bool historyValid;
        private SceneFrame priorCamera;
        private MeshDraw[] historyGeometry=[];

        /// <summary>Accumulate one static shot. Only the final pass runs the filter and readback.</summary>
        public SceneImage RenderAccumulated(SceneFrame frame,int frames)
        {
            CheckUsable();
            if (window!=null) throw new InvalidOperationException("Use an offscreen renderer.");
            if (frame.CameraPaths==null || frames<1 || frames>frame.CameraPaths.HistoryFrames)
                throw new ArgumentOutOfRangeException(nameof(frames),"Expected camera paths and a count within the history limit.");
            var slot=Array.Find(slots,s=>!s.Busy) ?? throw new InvalidOperationException("No free frame slot.");
            var shot=frame with {CameraPaths=frame.CameraPaths with {ResetHistory=false}};
            var prepared=Prepare(shot);
            historyValid=false;
            try
            {
                for (int i=1;i<frames;i++)
                {
                    RecordDraw(slot,prepared,false,accumulateOnly:true);
                    EndRecord(slot);
                    Submit(slot.Command,slot.Fence);
                    Wait(slot.Fence);
                    serial++;
                }
            }
            catch { faulted=true; throw; }
            return Render(shot);
        }

        private void ValidateCamera(SceneFrame frame)
        {
            var options=frame.CameraPaths!;
            if (!SupportsCameraPaths)
                throw new InvalidOperationException("Camera paths require a compute-capable graphics queue and 48 storage bytes per pixel per buffer.");
            if (options.Samples is <1 or >16 || options.HistoryFrames is <1 or >256 || options.DenoiseRadius is <0 or >3)
                throw new ArgumentOutOfRangeException(nameof(frame),"Expected 1-16 samples, 1-256 history frames and radius 0-3.");
            if (frame.Lighting==null || !Matrix4x4.Invert(frame.ViewProjection,out var inverse) || !Finite(inverse))
                throw new ArgumentException("Camera paths require lighting and an invertible perspective view projection.");
        }

        private void CreateCameraPipeline()
        {
            ulong bytes=(ulong)Width*(ulong)Height*48;
            for (int i=0;i<2;i++)
                historyBuffers[i]=Own(CreateBuffer(bytes,VK_BUFFER_USAGE_STORAGE_BUFFER_BIT,true),DestroyBuffer);
            ulong module=Own(CreateShader(device,D<vkCreateShaderModule>(),HardwareQueries ? MeshShaders.QueryCamera : MeshShaders.Camera),
                h=>D<vkDestroyShaderModule>()(device,h,null));
            byte* main=stackalloc byte[]{109,97,105,110,0};
            VkComputePipelineCreateInfo info=new(){sType=VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO,
                stage=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO,
                    stage=(int)VK_SHADER_STAGE_COMPUTE_BIT,module=module,pName=main},
                layout=pipelineLayout,basePipelineIndex=-1};
            ulong pipe=0;
            int result=D<vkCreateComputePipelines>()(device,0,1,&info,null,&pipe);
            if (pipe!=0) cameraPipeline=Own(pipe,h=>D<vkDestroyPipeline>()(device,h,null));
            Check(result,"vkCreateComputePipelines(camera)");
        }

        private ulong CameraSet(Slot slot) => descriptorSets[slot.Index*views.Length];

        private const int InstanceWords=6;
        private TextureData[] mapSources=[];
        private BufferResource mapBuffer;

        private void ValidateMaps(ReadOnlySpan<MeshDraw> rays)
        {
            foreach (var draw in rays)
            {
                if (draw.PathMaterial is not { } m) continue;
                if (!(m.Repeat.X>0 && m.Repeat.Y>0 && float.IsFinite(m.Repeat.LengthSquared()) &&
                    m.Clearcoat is >=0 and <=1 && m.LodBias is >=-16 and <=16 &&
                    m.Transmission is >=0 and <=1 && m.Ior is >=1 and <=4 && m.NormalStrength is >=0 and <=8))
                    throw new ArgumentException("Invalid path material.");
                if (m.NormalTexture is int id && ((uint)id>=mapSources.Length || mapSources[id].IsSrgb))
                    throw new ArgumentException("A normal map must reference a linear texture.");
            }
        }

        // One immutable table for both traversal backends. Offsets count 32-bit words.
        // Mips follow each other in descending resolution, with no row padding.
        private void BindMaps(Slot slot)
        {
            if (mapBuffer.Buffer==0)
            {
                int words=mapSources.Sum(t=>4+t.ByteLength/4);
                if (words>MaxRayBufferBytes/4)
                    throw new ArgumentException("Camera texture table exceeds device storage range.");
                var data=new uint[words];
                int cursor=4*mapSources.Length;
                for (int i=0;i<mapSources.Length;i++)
                {
                    var t=mapSources[i];
                    data[i*4]=(uint)cursor;
                    data[i*4+1]=(uint)t.Width;
                    data[i*4+2]=(uint)t.Height;
                    data[i*4+3]=(uint)(t.MipCount | (t.IsSrgb ? 256 : 0) | ((int)Filter<<16));
                    for (int level=0;level<t.MipCount;level++)
                    {
                        var pixels=MemoryMarshal.Cast<byte,uint>(t.GetMipLevel(level).Rgba);
                        pixels.CopyTo(data.AsSpan(cursor));
                        cursor+=pixels.Length;
                    }
                }
                var buffer=Own(CreateBuffer((ulong)words*4,VK_BUFFER_USAGE_STORAGE_BUFFER_BIT),DestroyBuffer);
                WriteBuffer(buffer,MemoryMarshal.AsBytes(data.AsSpan()));
                mapBuffer=buffer;
            }
            VkDescriptorBufferInfo info=new(){buffer=mapBuffer.Buffer,range=mapBuffer.Size};
            VkWriteDescriptorSet write=new(){sType=VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
                dstSet=CameraSet(slot),dstBinding=7,descriptorCount=1,
                descriptorType=VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,pBufferInfo=&info};
            D<vkUpdateDescriptorSets>()(device,1,&write,0,null);
        }

        private void PrepareCamera(Slot slot,SceneFrame frame,Vector4[] data)
        {
            if (cameraPipeline==0) CreateCameraPipeline();
            var options=frame.CameraPaths!;
            var lighting=frame.Lighting!;
            bool reuse=historyValid && !options.ResetHistory && priorCamera.EnvironmentTexture==frame.EnvironmentTexture &&
                priorCamera.EnvironmentRotation==frame.EnvironmentRotation && priorCamera.PathDepth==frame.PathDepth &&
                priorCamera.IndirectStrength==frame.IndirectStrength && priorCamera.Lighting!.ProxyCount==lighting.ProxyCount;
            bool moving=lastRevision!=revision || priorCamera.ViewProjection!=frame.ViewProjection;
            if (reuse)
            {
                var old=priorCamera.Lighting!.Data;
                // Light movement limits persistence. A change in power, color or emitter count invalidates it.
                if (old[1]!=data[1]) reuse=false;
                for (int i=3;i<SceneLighting.Words;i+=2)
                {
                    if (old[i+1]!=data[i+1] || old[i].W!=data[i].W) reuse=false;
                    if (old[i]!=data[i]) moving=true;
                }
            }
            if (historyGeometry.Length!=previous.Length)
            {
                historyGeometry=new MeshDraw[previous.Length];
                reuse=false;
            }
            BindMaps(slot);
            if (lastRevision!=revision)
            {
                for (int i=0;i<previous.Length;i++)
                {
                    var current=previous[i];
                    if ((historyGeometry[i] with {Model=current.Model})!=current) reuse=false;
                    int offset=data.Length-(previous.Length-i)*InstanceWords;
                    var m=current.PathMaterial;
                    int map=m==null ? -1 : current.Texture;
                    data[offset]=new(m?.Repeat ?? Vector2.One,map,m?.Clearcoat ?? 0);
                    data[offset+1]=new(m?.RoughnessFromAlpha==true ? 1 : 0,m?.LodBias ?? 0,current.Material?.Metallic ?? 0,0);
                    data[offset+5]=new(m?.NormalTexture ?? -1,m?.NormalStrength ?? 0,m?.Transmission ?? 0,m?.Ior ?? 1);
                    Matrix4x4.Invert(current.Model,out var inverseModel);
                    var motion=Matrix4x4.Transpose(inverseModel*historyGeometry[i].Model);
                    data[offset+2]=new(motion.M11,motion.M12,motion.M13,motion.M14);
                    data[offset+3]=new(motion.M21,motion.M22,motion.M23,motion.M24);
                    data[offset+4]=new(motion.M31,motion.M32,motion.M33,motion.M34);
                    historyGeometry[i]=current;
                }
            }
            if (reuse && (!priorCamera.Lighting!.Roughness.AsSpan().SequenceEqual(lighting.Roughness) ||
                priorCamera.ShadowSamples!=frame.ShadowSamples)) reuse=false;
            int start=SceneLighting.Words+2;
            Matrix4x4.Invert(frame.ViewProjection,out var inverse);
            var matrices=MemoryMarshal.Cast<Vector4,Matrix4x4>(data.AsSpan(start,8));
            matrices[0]=inverse;
            matrices[1]=reuse ? priorCamera.ViewProjection : frame.ViewProjection;
            data[start-1].Z=Width;
            data[start-1].W=Height;
            int cap=moving ? Math.Min(options.HistoryFrames,5) : options.HistoryFrames;
            data[start+8]=new((uint)(CameraFrames%16777216),reuse ? cap : 1,options.Samples,lastRevision!=revision ? 2 : moving ? 1 : 0);
            for(int i=0;i<lighting.ProxyCount;i++)
            {
                var previousCenter=(reuse ? priorCamera.Lighting! : lighting).Data[3+2*SceneLighting.MaxLights+2*i];
                previousCenter.W=lighting.Roughness[i];
                data[start+9+i]=previousCenter;
            }
            int writeIndex=(int)(CameraFrames&1);
            for (int i=0;i<2;i++)
            {
                var buffer=historyBuffers[writeIndex^(1-i)];
                VkDescriptorBufferInfo info=new(){buffer=buffer.Buffer,range=buffer.Size};
                VkWriteDescriptorSet write=new(){sType=VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
                    dstSet=CameraSet(slot),dstBinding=(uint)(5+i),descriptorCount=1,
                    descriptorType=VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,pBufferInfo=&info};
                D<vkUpdateDescriptorSets>()(device,1,&write,0,null);
            }
            CameraFrames++;
            historyValid=true;
            priorCamera=frame with { Draws=default };
            lastRevision=revision;
        }

        private void TraceCamera(nint cmd,Slot slot)
        {
            // History is shared across slots on one queue. Order both prior reads and prior writes.
            const uint compute=VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, fragment=VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT;
            VkMemoryBarrier barrier=new(){sType=VK_STRUCTURE_TYPE_MEMORY_BARRIER,
                srcAccessMask=VK_ACCESS_SHADER_WRITE_BIT,dstAccessMask=VK_ACCESS_SHADER_READ_BIT|VK_ACCESS_SHADER_WRITE_BIT};
            D<vkCmdPipelineBarrier>()(cmd,compute|fragment,compute,0,1,&barrier,0,null,0,null);
            ulong set=CameraSet(slot);
            D<vkCmdBindPipeline>()(cmd,VK_PIPELINE_BIND_POINT_COMPUTE,cameraPipeline);
            D<vkCmdBindDescriptorSets>()(cmd,VK_PIPELINE_BIND_POINT_COMPUTE,pipelineLayout,0,1,&set,0,null);
            D<vkCmdDispatch>()(cmd,(uint)(Width+7)/8,(uint)(Height+7)/8,1);
            barrier.dstAccessMask=VK_ACCESS_SHADER_READ_BIT;
            D<vkCmdPipelineBarrier>()(cmd,compute,fragment,0,1,&barrier,0,null,0,null);
        }

        private void ResolveCamera(nint cmd,Slot slot,SceneFrame frame)
        {
            ulong set=CameraSet(slot);
            Vector4 settings=new(Width,Height,frame.Lighting!.Data[0].W,frame.CameraPaths!.DenoiseRadius);
            D<vkCmdBindPipeline>()(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,resolvePipeline);
            D<vkCmdBindDescriptorSets>()(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,pipelineLayout,0,1,&set,0,null);
            D<vkCmdPushConstants>()(cmd,pipelineLayout,ShaderStages,0,16,&settings);
            D<vkCmdDraw>()(cmd,3,1,0,0);
        }
    }
}
