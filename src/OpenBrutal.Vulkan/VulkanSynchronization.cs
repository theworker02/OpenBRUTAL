using OpenBrutal.Graphics;
using static OpenBrutal.Vulkan.Generated.VkConstants;
using OpenBrutal.Vulkan.Generated;

namespace OpenBrutal.Vulkan;

public readonly record struct VulkanBarrierMasks(uint SourceStages, uint SourceAccess, uint DestinationStages,
    uint DestinationAccess, int? OldImageLayout, int? NewImageLayout);

/// <summary>Maps the graph's conservative single-queue synchronization model to legacy Vulkan 1.0 scopes.
/// Presentation, queue ownership, host cache management, and subresource ranges are separate concerns.</summary>
public static class VulkanSynchronization
{
    public static VulkanBarrierMasks Translate(ResourceBarrier barrier)
    {
        ArgumentNullException.ThrowIfNull(barrier);
        if (barrier.DestinationStages == PipelineStages.None || (barrier.SourceStages == PipelineStages.None && barrier.SourceAccess != ResourceAccess.None))
            throw new ArgumentException("Invalid execution scope.", nameof(barrier));
        int? oldLayout=Layout(barrier.OldLayout),newLayout=Layout(barrier.NewLayout);
        if(oldLayout.HasValue!=newLayout.HasValue || newLayout==VK_IMAGE_LAYOUT_UNDEFINED)
            throw new ArgumentException("Invalid resource layout transition.",nameof(barrier));
        return new(Stages(barrier.SourceStages),Access(barrier.SourceAccess),Stages(barrier.DestinationStages),Access(barrier.DestinationAccess),oldLayout,newLayout);
    }
    private static uint Stages(PipelineStages value)
    {
        const PipelineStages known=PipelineStages.Transfer|PipelineStages.VertexInput|PipelineStages.VertexShader|PipelineStages.FragmentShader|
            PipelineStages.ComputeShader|PipelineStages.ColorOutput|PipelineStages.DepthTests|PipelineStages.Host;
        if ((value & ~known)!=0) throw new NotSupportedException("Presentation requires WSI synchronization, not a graph barrier alone.");
        if(value==PipelineStages.None)return VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT;
        uint result=0;
        if(value.HasFlag(PipelineStages.Transfer))result|=VK_PIPELINE_STAGE_TRANSFER_BIT;
        if(value.HasFlag(PipelineStages.VertexInput))result|=VK_PIPELINE_STAGE_VERTEX_INPUT_BIT;
        if(value.HasFlag(PipelineStages.VertexShader))result|=VK_PIPELINE_STAGE_VERTEX_SHADER_BIT;
        if(value.HasFlag(PipelineStages.FragmentShader))result|=VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT;
        if(value.HasFlag(PipelineStages.ComputeShader))result|=VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT;
        if(value.HasFlag(PipelineStages.ColorOutput))result|=VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT;
        if(value.HasFlag(PipelineStages.DepthTests))result|=VK_PIPELINE_STAGE_EARLY_FRAGMENT_TESTS_BIT|VK_PIPELINE_STAGE_LATE_FRAGMENT_TESTS_BIT;
        if(value.HasFlag(PipelineStages.Host))result|=VK_PIPELINE_STAGE_HOST_BIT;
        return result;
    }
    private static uint Access(ResourceAccess value)
    {
        const ResourceAccess known=ResourceAccess.TransferRead|ResourceAccess.TransferWrite|ResourceAccess.VertexRead|ResourceAccess.IndexRead|
            ResourceAccess.UniformRead|ResourceAccess.SampledRead|ResourceAccess.StorageRead|ResourceAccess.StorageWrite|
            ResourceAccess.ColorWrite|ResourceAccess.DepthWrite|ResourceAccess.HostRead|ResourceAccess.HostWrite;
        if((value&~known)!=0)throw new ArgumentOutOfRangeException(nameof(value));
        uint result=0;
        if(value.HasFlag(ResourceAccess.TransferRead))result|=VK_ACCESS_TRANSFER_READ_BIT;
        if(value.HasFlag(ResourceAccess.TransferWrite))result|=VK_ACCESS_TRANSFER_WRITE_BIT;
        if(value.HasFlag(ResourceAccess.VertexRead))result|=VK_ACCESS_VERTEX_ATTRIBUTE_READ_BIT;
        if(value.HasFlag(ResourceAccess.IndexRead))result|=VK_ACCESS_INDEX_READ_BIT;
        if(value.HasFlag(ResourceAccess.UniformRead))result|=VK_ACCESS_UNIFORM_READ_BIT;
        if((value&(ResourceAccess.SampledRead|ResourceAccess.StorageRead))!=0)result|=VK_ACCESS_SHADER_READ_BIT;
        if(value.HasFlag(ResourceAccess.StorageWrite))result|=VK_ACCESS_SHADER_WRITE_BIT;
        if(value.HasFlag(ResourceAccess.ColorWrite))result|=VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT;
        if(value.HasFlag(ResourceAccess.DepthWrite))result|=VK_ACCESS_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT;
        if(value.HasFlag(ResourceAccess.HostRead))result|=VK_ACCESS_HOST_READ_BIT;
        if(value.HasFlag(ResourceAccess.HostWrite))result|=VK_ACCESS_HOST_WRITE_BIT;
        return result;
    }
    private static int? Layout(ResourceLayout layout)=>layout switch
    {
        ResourceLayout.NotApplicable=>null,ResourceLayout.Undefined=>VK_IMAGE_LAYOUT_UNDEFINED,
        ResourceLayout.General=>VK_IMAGE_LAYOUT_GENERAL,ResourceLayout.TransferSource=>VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL,
        ResourceLayout.TransferDestination=>VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,ResourceLayout.ShaderReadOnly=>VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL,
        ResourceLayout.ColorAttachment=>VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL,ResourceLayout.DepthAttachment=>VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL,
        ResourceLayout.Present=>throw new NotSupportedException("Presentation transitions require WSI synchronization."),
        _=>throw new ArgumentOutOfRangeException(nameof(layout))
    };
    internal static (VulkanBarrierMasks Masks,VkBufferMemoryBarrier Native) TransferToHost(ulong buffer, ulong bytes)
    {
        var logical=new ResourceBarrier("readback","host",PipelineStages.Transfer,ResourceAccess.TransferWrite,
            PipelineStages.Host,ResourceAccess.HostRead,ResourceLayout.NotApplicable,ResourceLayout.NotApplicable,ResourceHazard.ReadAfterWrite);
        var masks=Translate(logical);
        return (masks,new(){sType=VK_STRUCTURE_TYPE_BUFFER_MEMORY_BARRIER,srcAccessMask=masks.SourceAccess,dstAccessMask=masks.DestinationAccess,
            srcQueueFamilyIndex=VK_QUEUE_FAMILY_IGNORED,dstQueueFamilyIndex=VK_QUEUE_FAMILY_IGNORED,buffer=buffer,size=bytes});
    }
}
