using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

public static unsafe partial class VulkanRuntime
{
    public sealed unsafe partial class SceneRenderer
    {
        private ulong swapchain;
        private ulong[] swapImages=[],presentSemaphores=[];
        private SurfaceExtent swapExtent;
        private (int Width,int Height) observedSize;
        private bool swapDirty=true;
        public double? LastPresentedGpuMilliseconds {get;private set;}

        /// <summary>Draw and present through a persistent surface and FIFO swapchain.
        /// The fixed-resolution scene image is blitted to the current window extent.
        /// Acquired-image semaphores are frame-local; render-finished semaphores are image-local
        /// so reacquisition proves the previous presentation wait completed before reuse.</summary>
        public VulkanPresentResult PresentFrame(SceneFrame frame)
        {
            CheckUsable();if(window is null)throw new InvalidOperationException("Renderer has no desktop window.");
            var draws=Prepare(frame);var size=window.FramebufferSize;
            if(size.Width<=0||size.Height<=0)return new(VulkanPresentStatus.RecreateRequired,DeviceName,default,"Framebuffer minimized.");
            try
            {
                if(swapDirty||size!=observedSize||swapchain==0)
                {
                    RebuildSwapchain(size);
                    if(swapchain==0)return new(VulkanPresentStatus.RecreateRequired,DeviceName,default,"Surface extent is zero.");
                }
                var slot=slots[(int)(serial%(ulong)slots.Length)];
                if(slot.Pending){Wait(slot.Fence);slot.Pending=false;LastPresentedGpuMilliseconds=GpuTime(slot);}
                uint index=0;ulong acquireFence=slot.AcquireFence;
                Check(D<vkResetFences>()(device,1,&acquireFence),"vkResetFences(acquire)");
                int result=D<vkAcquireNextImageKHR>()(device,swapchain,1_000_000_000,slot.Acquire,acquireFence,&index);
                if(result==VK_ERROR_OUT_OF_DATE_KHR){swapDirty=true;return new(VulkanPresentStatus.RecreateRequired,DeviceName,swapExtent,"Surface out of date.");}
                if(result==VK_TIMEOUT||result==VK_NOT_READY)return new(VulkanPresentStatus.RecreateRequired,DeviceName,swapExtent,"Image acquisition timed out.");
                bool suboptimal=result==VK_SUBOPTIMAL_KHR;
                if(!suboptimal)Check(result,"vkAcquireNextImageKHR(scene)");
                // Ensure the acquire operation is complete even if recording fails later.
                Wait(acquireFence);
                if(index>=swapImages.Length)throw new InvalidOperationException("Invalid swapchain image index.");
                ulong next=checked(serial+1);
                RecordDraw(slot,draws,false);
                ulong target=swapImages[index];
                Transition(slot.Command,target,VK_IMAGE_LAYOUT_UNDEFINED,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT,VK_PIPELINE_STAGE_TRANSFER_BIT,0,VK_ACCESS_TRANSFER_WRITE_BIT);
                VkImageBlit region=new(){srcSubresource=new(){aspectMask=VK_IMAGE_ASPECT_COLOR_BIT,layerCount=1},dstSubresource=new(){aspectMask=VK_IMAGE_ASPECT_COLOR_BIT,layerCount=1}};
                region.srcOffsets[1]=new(){x=Width,y=Height,z=1};region.dstOffsets[1]=new(){x=(int)swapExtent.Width,y=(int)swapExtent.Height,z=1};
                D<vkCmdBlitImage>()(slot.Command,slot.Color.Image,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL,target,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,1,&region,VK_FILTER_NEAREST);
                Transition(slot.Command,target,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,VK_IMAGE_LAYOUT_PRESENT_SRC_KHR,VK_PIPELINE_STAGE_TRANSFER_BIT,VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT,VK_ACCESS_TRANSFER_WRITE_BIT,0);
                EndRecord(slot);
                // The wait stage is transfer: the independent offscreen rasterization can execute
                // before the window image becomes available, but the blit cannot.
                ulong finished=presentSemaphores[index];
                Submit(slot.Command,slot.Fence,slot.Acquire,finished);slot.Pending=true;slot.Serial=serial=next;
                ulong chain=swapchain;
                VkPresentInfoKHR info=new(){sType=VK_STRUCTURE_TYPE_PRESENT_INFO_KHR,waitSemaphoreCount=1,pWaitSemaphores=&finished,swapchainCount=1,pSwapchains=&chain,pImageIndices=&index};
                result=D<vkQueuePresentKHR>()(queue,&info);
                if(result!=VK_ERROR_OUT_OF_DATE_KHR&&result!=VK_SUBOPTIMAL_KHR)Check(result,"vkQueuePresentKHR(scene)");
                if(suboptimal||result==VK_ERROR_OUT_OF_DATE_KHR||result==VK_SUBOPTIMAL_KHR)
                {swapDirty=true;return new(VulkanPresentStatus.RecreateRequired,DeviceName,swapExtent,"Swapchain will be rebuilt.");}
                return new(VulkanPresentStatus.Presented,DeviceName,swapExtent,null);
            }
            catch(VulkanUnavailableException ex){return new(VulkanPresentStatus.Unavailable,DeviceName,swapExtent,ex.Message);}
            catch(Exception ex) when(ex is InvalidOperationException or EntryPointNotFoundException){faulted=true;return new(VulkanPresentStatus.Failed,DeviceName,swapExtent,ex.Message);}
        }
        private void RebuildSwapchain((int Width,int Height) size)
        {
            // Recreation drains device queue work rather than idling every frame. This is conventional
            // Vulkan 1.0 teardown; a formal present-completion fence requires swapchain maintenance.
            Check(D<vkDeviceWaitIdle>()(device),"vkDeviceWaitIdle(recreate)");
            foreach(var slot in slots){if(slot.Pending)LastPresentedGpuMilliseconds=GpuTime(slot);slot.Pending=false;}
            DestroySwapchain();
            VkSurfaceCapabilitiesKHR caps=new();Check(I<vkGetPhysicalDeviceSurfaceCapabilitiesKHR>()(physical,surface,&caps),"vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
            if((caps.supportedUsageFlags&VK_IMAGE_USAGE_TRANSFER_DST_BIT)==0)throw new VulkanUnavailableException("Surface cannot receive transfer blits.");
            var choice=SwapchainPolicy.Choose(new(caps.minImageCount,caps.maxImageCount,new(caps.currentExtent.width,caps.currentExtent.height),new(caps.minImageExtent.width,caps.minImageExtent.height),new(caps.maxImageExtent.width,caps.maxImageExtent.height),caps.supportedCompositeAlpha),new((uint)size.Width,(uint)size.Height));
            if(choice is null)return;
            var formats=GetArray<VkSurfaceFormatKHR>((count,data)=>I<vkGetPhysicalDeviceSurfaceFormatsKHR>()(physical,surface,count,data),"vkGetPhysicalDeviceSurfaceFormatsKHR");
            if(formats.Length==1&&formats[0].format==VK_FORMAT_UNDEFINED)formats=[new(){format=VK_FORMAT_B8G8R8A8_UNORM,colorSpace=formats[0].colorSpace}];
            var supported=formats.Where(f=>
            {
                if(f.colorSpace!=VK_COLOR_SPACE_SRGB_NONLINEAR_KHR||f.format is not (VK_FORMAT_B8G8R8A8_UNORM or VK_FORMAT_R8G8B8A8_UNORM or VK_FORMAT_B8G8R8A8_SRGB or VK_FORMAT_R8G8B8A8_SRGB))return false;
                VkFormatProperties p=new();I<vkGetPhysicalDeviceFormatProperties>()(physical,f.format,&p);return (p.optimalTilingFeatures&VK_FORMAT_FEATURE_BLIT_DST_BIT)!=0;
            }).OrderBy(f=>f.format is VK_FORMAT_B8G8R8A8_UNORM or VK_FORMAT_R8G8B8A8_UNORM?0:1).ToArray();
            if(supported.Length==0)throw new VulkanUnavailableException("No compatible blit destination surface format.");
            var format=supported[0];var selected=choice.Value;
            VkSwapchainCreateInfoKHR info=new(){sType=VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR,surface=surface,minImageCount=selected.ImageCount,imageFormat=format.format,imageColorSpace=format.colorSpace,
                imageExtent=new(){width=selected.Extent.Width,height=selected.Extent.Height},imageArrayLayers=1,imageUsage=VK_IMAGE_USAGE_TRANSFER_DST_BIT,imageSharingMode=VK_SHARING_MODE_EXCLUSIVE,
                preTransform=caps.currentTransform,compositeAlpha=(int)selected.CompositeAlpha,presentMode=VK_PRESENT_MODE_FIFO_KHR,clipped=1};
            ulong handle=0;int result=D<vkCreateSwapchainKHR>()(device,&info,null,&handle);
            if(result==VK_ERROR_OUT_OF_DATE_KHR)return;Check(result,"vkCreateSwapchainKHR(scene)");swapchain=handle;
            try
            {
                swapImages=GetArray<ulong>((count,data)=>D<vkGetSwapchainImagesKHR>()(device,swapchain,count,data),"vkGetSwapchainImagesKHR");
                if(swapImages.Length==0)throw new InvalidOperationException("Swapchain returned no images.");
                presentSemaphores=new ulong[swapImages.Length];for(int i=0;i<presentSemaphores.Length;i++)presentSemaphores[i]=CreateSemaphore();
                swapExtent=selected.Extent;observedSize=size;swapDirty=false;swapchainBuilds++;
            }
            catch{DestroySwapchain();throw;}
        }
        private void DestroySwapchain()
        {
            foreach(ulong semaphore in presentSemaphores)if(semaphore!=0)D<vkDestroySemaphore>()(device,semaphore,null);
            presentSemaphores=[];swapImages=[];
            if(swapchain!=0){D<vkDestroySwapchainKHR>()(device,swapchain,null);swapchain=0;}
            swapDirty=true;
        }
    }
}
