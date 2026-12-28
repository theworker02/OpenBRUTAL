using OpenBrutal.Interop;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

public enum VulkanPresentStatus { Presented, RecreateRequired, Unavailable, Failed }
public sealed record VulkanPresentResult(VulkanPresentStatus Status, string? DeviceName, SurfaceExtent Extent, string? Error);

public static unsafe partial class VulkanRuntime
{
    /// <summary>Scoped single-frame WSI reference implementation. Recreates the swapchain for each call;
    /// intentionally serializes acquire, draw and presentation. Window is caller-owned and must remain alive.</summary>
    public static VulkanPresentResult PresentTriangle(GlfwWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        string? name = null;
        SurfaceExtent extent = default;
        VulkanPresentResult Result(VulkanPresentStatus status, string? error = null) => new(status, name, extent, error);
        var size = window.FramebufferSize;
        if (size.Width <= 0 || size.Height <= 0) return Result(VulkanPresentStatus.RecreateRequired, "Framebuffer is minimized.");
        var extensions = window.RequiredExtensions();
        if (extensions.Names == 0 || extensions.Count == 0) return Result(VulkanPresentStatus.Unavailable, "GLFW Vulkan surface extensions unavailable.");
        if (!TryLoader(out NativeModule? loader, out string? reason) || loader is null) return Result(VulkanPresentStatus.Unavailable, reason);
        using (loader)
        {
            try
            {
                return loader.Invoke<vkGetInstanceProcAddr, VulkanPresentResult>("vkGetInstanceProcAddr", get =>
                    WithInstance(get, instance =>
                    {
                        var destroySurface = Resolve<vkDestroySurfaceKHR>(get, instance, "vkDestroySurfaceKHR");
                        ulong surface = window.CreateSurface(instance);
                        try
                        {
                            var surfaceSupport = Resolve<vkGetPhysicalDeviceSurfaceSupportKHR>(get, instance, "vkGetPhysicalDeviceSurfaceSupportKHR");
                            var enumExtensions = Resolve<vkEnumerateDeviceExtensionProperties>(get, instance, "vkEnumerateDeviceExtensionProperties");
                            var devices = GetDevices(get, instance).Select(d =>
                            {
                                if (!GetArray<VkExtensionProperties>((count,data) => enumExtensions(d.Handle,null,count,data), "vkEnumerateDeviceExtensionProperties")
                                    .Any(p => ReadExtension(p) == "VK_KHR_swapchain")) return new Device(d.Handle, d.Info with { QueueFamilies = [] });
                                var queues = d.Info.QueueFamilies.Where(q =>
                                {
                                    uint supported = 0;
                                    Check(surfaceSupport(d.Handle,q.Index,surface,&supported), "vkGetPhysicalDeviceSurfaceSupportKHR");
                                    return supported != 0;
                                }).ToArray();
                                return new Device(d.Handle,d.Info with { QueueFamilies = queues });
                            }).ToArray();
                            var selection = VulkanDeviceSelector.Select(devices.Select(d => d.Info), VulkanQueueCapabilities.Graphics);
                            if (selection is null) return Result(VulkanPresentStatus.Unavailable, "No common graphics/presentation queue with VK_KHR_swapchain.");
                            var selected = devices.Single(d => d.Info.Index == selection.Value.DeviceIndex);
                            name = selected.Info.Name;
                            var capsQuery = Resolve<vkGetPhysicalDeviceSurfaceCapabilitiesKHR>(get,instance,"vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
                            var formatsQuery = Resolve<vkGetPhysicalDeviceSurfaceFormatsKHR>(get,instance,"vkGetPhysicalDeviceSurfaceFormatsKHR");
                            VkSurfaceCapabilitiesKHR caps = new();
                            Check(capsQuery(selected.Handle,surface,&caps),"vkGetPhysicalDeviceSurfaceCapabilitiesKHR");
                            if ((caps.supportedUsageFlags & VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT) == 0)
                                return Result(VulkanPresentStatus.Unavailable,"Surface cannot be a color attachment.");
                            var chosen = SwapchainPolicy.Choose(new(caps.minImageCount,caps.maxImageCount,
                                new(caps.currentExtent.width,caps.currentExtent.height),new(caps.minImageExtent.width,caps.minImageExtent.height),
                                new(caps.maxImageExtent.width,caps.maxImageExtent.height),caps.supportedCompositeAlpha),
                                new((uint)size.Width,(uint)size.Height));
                            if (chosen is null) return Result(VulkanPresentStatus.RecreateRequired,"Surface extent is zero.");
                            extent = chosen.Value.Extent;
                            var formats = GetArray<VkSurfaceFormatKHR>((count,data)=>formatsQuery(selected.Handle,surface,count,data),"vkGetPhysicalDeviceSurfaceFormatsKHR");
                            var preferred = formats.Where(f=>f.colorSpace==VK_COLOR_SPACE_SRGB_NONLINEAR_KHR &&
                                f.format is VK_FORMAT_B8G8R8A8_SRGB or VK_FORMAT_R8G8B8A8_SRGB or VK_FORMAT_B8G8R8A8_UNORM or VK_FORMAT_R8G8B8A8_UNORM)
                                .OrderBy(f=>f.format==VK_FORMAT_B8G8R8A8_SRGB?0:f.format==VK_FORMAT_R8G8B8A8_SRGB?1:2).ToArray();
                            VkSurfaceFormatKHR format;
                            if (preferred.Length > 0) format = preferred[0];
                            else if (formats.Length==1 && formats[0].format==VK_FORMAT_UNDEFINED)
                                format = new() { format = VK_FORMAT_B8G8R8A8_UNORM, colorSpace = formats[0].colorSpace };
                            else return Result(VulkanPresentStatus.Unavailable,"No supported RGBA/BGRA surface format.");
                            int transform = caps.currentTransform;
                            byte[] extension = "VK_KHR_swapchain\0"u8.ToArray();
                            fixed (byte* pExtension = extension)
                            {
                                byte** names = stackalloc byte*[1]; names[0] = pExtension;
                                var status = WithDevice(get,instance,selected.Handle,selection.Value.QueueFamilyIndex,
                                    (device, deviceGet) => DrawToSwapchain(device,deviceGet,selection.Value.QueueFamilyIndex,
                                        surface,chosen.Value,format,transform),1,names);
                                return Result(status);
                            }
                        }
                        finally { destroySurface(instance,surface,null); }
                    }, extensions.Count,(byte**)extensions.Names));
            }
            catch (VulkanUnavailableException ex) { return Result(VulkanPresentStatus.Unavailable,ex.Message); }
            catch (Exception ex) when (ex is InvalidOperationException or EntryPointNotFoundException)
            { return Result(VulkanPresentStatus.Failed,ex.Message); }
        }
    }

    private static VulkanPresentStatus DrawToSwapchain(nint device, vkGetDeviceProcAddr get, uint family,
        ulong surface, SwapchainChoice choice, VkSurfaceFormatKHR format, int transform)
    {
        T R<T>(string name) where T:Delegate => ResolveDevice<T>(get,device,name);
        var createSwapchain=R<vkCreateSwapchainKHR>("vkCreateSwapchainKHR");
        var destroySwapchain=R<vkDestroySwapchainKHR>("vkDestroySwapchainKHR");
        var imagesQuery=R<vkGetSwapchainImagesKHR>("vkGetSwapchainImagesKHR");
        var acquire=R<vkAcquireNextImageKHR>("vkAcquireNextImageKHR");
        var present=R<vkQueuePresentKHR>("vkQueuePresentKHR");
        var createView=R<vkCreateImageView>("vkCreateImageView"); var destroyView=R<vkDestroyImageView>("vkDestroyImageView");
        var createPass=R<vkCreateRenderPass>("vkCreateRenderPass"); var destroyPass=R<vkDestroyRenderPass>("vkDestroyRenderPass");
        var createFramebuffer=R<vkCreateFramebuffer>("vkCreateFramebuffer"); var destroyFramebuffer=R<vkDestroyFramebuffer>("vkDestroyFramebuffer");
        var createLayout=R<vkCreatePipelineLayout>("vkCreatePipelineLayout"); var destroyLayout=R<vkDestroyPipelineLayout>("vkDestroyPipelineLayout");
        var createShader=R<vkCreateShaderModule>("vkCreateShaderModule"); var destroyShader=R<vkDestroyShaderModule>("vkDestroyShaderModule");
        var createPipeline=R<vkCreateGraphicsPipelines>("vkCreateGraphicsPipelines"); var destroyPipeline=R<vkDestroyPipeline>("vkDestroyPipeline");
        var createPool=R<vkCreateCommandPool>("vkCreateCommandPool"); var destroyPool=R<vkDestroyCommandPool>("vkDestroyCommandPool");
        var allocateCommands=R<vkAllocateCommandBuffers>("vkAllocateCommandBuffers");
        var begin=R<vkBeginCommandBuffer>("vkBeginCommandBuffer"); var end=R<vkEndCommandBuffer>("vkEndCommandBuffer");
        var beginPass=R<vkCmdBeginRenderPass>("vkCmdBeginRenderPass"); var endPass=R<vkCmdEndRenderPass>("vkCmdEndRenderPass");
        var bindPipeline=R<vkCmdBindPipeline>("vkCmdBindPipeline"); var draw=R<vkCmdDraw>("vkCmdDraw");
        var getQueue=R<vkGetDeviceQueue>("vkGetDeviceQueue");
        var createSemaphore=R<vkCreateSemaphore>("vkCreateSemaphore"); var destroySemaphore=R<vkDestroySemaphore>("vkDestroySemaphore");
        var createFence=R<vkCreateFence>("vkCreateFence"); var destroyFence=R<vkDestroyFence>("vkDestroyFence");
        var wait=R<vkWaitForFences>("vkWaitForFences");
        var submit=R<vkQueueSubmit>("vkQueueSubmit"); var idle=R<vkDeviceWaitIdle>("vkDeviceWaitIdle");
        ulong swapchain=0,view=0,pass=0,fb=0,layout=0,vertex=0,fragment=0,pipeline=0,pool=0,available=0,finished=0,acquired=0;
        nint queue=0, command=0;
        bool workPending=false;
        uint width=choice.Extent.Width,height=choice.Extent.Height;
        try
        {
            VkSwapchainCreateInfoKHR info=new()
            {
                sType=VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR,surface=surface,minImageCount=choice.ImageCount,
                imageFormat=format.format,imageColorSpace=format.colorSpace,imageExtent=new(){width=width,height=height},
                imageArrayLayers=1,imageUsage=VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT,imageSharingMode=VK_SHARING_MODE_EXCLUSIVE,
                preTransform=transform,compositeAlpha=(int)choice.CompositeAlpha,presentMode=VK_PRESENT_MODE_FIFO_KHR,clipped=1
            };
            int result=createSwapchain(device,&info,null,&swapchain);
            if(result==VK_ERROR_OUT_OF_DATE_KHR)return VulkanPresentStatus.RecreateRequired;
            Check(result,"vkCreateSwapchainKHR");
            ulong handle=swapchain;
            ulong[] images=GetArray<ulong>((count,data)=>imagesQuery(device,handle,count,data),"vkGetSwapchainImagesKHR");
            VkSemaphoreCreateInfo sem=new(){sType=VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO};
            Check(createSemaphore(device,&sem,null,&available),"vkCreateSemaphore(acquire)");
            Check(createSemaphore(device,&sem,null,&finished),"vkCreateSemaphore(render)");
            VkFenceCreateInfo fenceInfo=new(){sType=VK_STRUCTURE_TYPE_FENCE_CREATE_INFO};
            Check(createFence(device,&fenceInfo,null,&acquired),"vkCreateFence(acquire)");
            uint imageIndex=0;
            result=acquire(device,swapchain,10_000_000_000,available,acquired,&imageIndex);
            if(result==VK_ERROR_OUT_OF_DATE_KHR)return VulkanPresentStatus.RecreateRequired;
            bool suboptimal=result==VK_SUBOPTIMAL_KHR;
            if(!suboptimal)Check(result,"vkAcquireNextImageKHR");
            // Wait for the acquisition fence as well, so exceptional paths cannot destroy a pending acquire semaphore.
            workPending=true;
            Check(wait(device,1,&acquired,1,ulong.MaxValue),"vkWaitForFences(acquire)");
            if(imageIndex>=images.Length)throw new InvalidOperationException("Invalid acquired image index.");
            VkImageViewCreateInfo viewInfo=new(){sType=VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,image=images[imageIndex],
                viewType=VK_IMAGE_VIEW_TYPE_2D,format=format.format,
                subresourceRange=new(){aspectMask=VK_IMAGE_ASPECT_COLOR_BIT,levelCount=1,layerCount=1}};
            Check(createView(device,&viewInfo,null,&view),"vkCreateImageView(swapchain)");
            VkAttachmentDescription color=new(){format=format.format,samples=(int)VK_SAMPLE_COUNT_1_BIT,
                loadOp=VK_ATTACHMENT_LOAD_OP_CLEAR,storeOp=VK_ATTACHMENT_STORE_OP_STORE,
                stencilLoadOp=VK_ATTACHMENT_LOAD_OP_DONT_CARE,stencilStoreOp=VK_ATTACHMENT_STORE_OP_DONT_CARE,
                initialLayout=VK_IMAGE_LAYOUT_UNDEFINED,finalLayout=VK_IMAGE_LAYOUT_PRESENT_SRC_KHR};
            VkAttachmentReference reference=new(){layout=VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL};
            VkSubpassDescription subpass=new(){pipelineBindPoint=VK_PIPELINE_BIND_POINT_GRAPHICS,colorAttachmentCount=1,pColorAttachments=&reference};
            VkSubpassDependency dependency=new(){srcSubpass=uint.MaxValue,dstSubpass=0,
                srcStageMask=VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,dstStageMask=VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,
                dstAccessMask=VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT};
            VkRenderPassCreateInfo passInfo=new(){sType=VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO,attachmentCount=1,pAttachments=&color,
                subpassCount=1,pSubpasses=&subpass,dependencyCount=1,pDependencies=&dependency};
            Check(createPass(device,&passInfo,null,&pass),"vkCreateRenderPass");
            VkFramebufferCreateInfo fbInfo=new(){sType=VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO,renderPass=pass,
                attachmentCount=1,pAttachments=&view,width=width,height=height,layers=1};
            Check(createFramebuffer(device,&fbInfo,null,&fb),"vkCreateFramebuffer");
            VkPipelineLayoutCreateInfo layoutInfo=new(){sType=VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO};
            Check(createLayout(device,&layoutInfo,null,&layout),"vkCreatePipelineLayout");
            vertex=CreateShader(device,createShader,TriangleShaders.Vertex); fragment=CreateShader(device,createShader,TriangleShaders.Fragment);
            CreateTrianglePipeline(device,createPipeline,pass,layout,vertex,fragment,width,height,&pipeline);
            getQueue(device,family,0,&queue);
            if(queue==0)throw new InvalidOperationException("Null presentation queue.");
            VkCommandPoolCreateInfo poolInfo=new(){sType=VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO,queueFamilyIndex=family};
            Check(createPool(device,&poolInfo,null,&pool),"vkCreateCommandPool");
            VkCommandBufferAllocateInfo alloc=new(){sType=VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,commandPool=pool,
                level=VK_COMMAND_BUFFER_LEVEL_PRIMARY,commandBufferCount=1};
            Check(allocateCommands(device,&alloc,&command),"vkAllocateCommandBuffers");
            VkCommandBufferBeginInfo beginInfo=new(){sType=VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,flags=VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT};
            Check(begin(command,&beginInfo),"vkBeginCommandBuffer");
            VkClearValue clear=new(); clear.color.float32[2]=1;clear.color.float32[3]=1;
            VkRenderPassBeginInfo render=new(){sType=VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO,renderPass=pass,framebuffer=fb,
                renderArea=new(){extent=new(){width=width,height=height}},clearValueCount=1,pClearValues=&clear};
            beginPass(command,&render,VK_SUBPASS_CONTENTS_INLINE);bindPipeline(command,VK_PIPELINE_BIND_POINT_GRAPHICS,pipeline);
            draw(command,3,1,0,0);endPass(command);Check(end(command),"vkEndCommandBuffer");
            uint waitStage=VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT;
            VkSubmitInfo submission=new(){sType=VK_STRUCTURE_TYPE_SUBMIT_INFO,waitSemaphoreCount=1,pWaitSemaphores=&available,pWaitDstStageMask=&waitStage,
                commandBufferCount=1,pCommandBuffers=&command,signalSemaphoreCount=1,pSignalSemaphores=&finished};
            Check(submit(queue,1,&submission,0),"vkQueueSubmit");
            VkPresentInfoKHR presentation=new(){sType=VK_STRUCTURE_TYPE_PRESENT_INFO_KHR,waitSemaphoreCount=1,pWaitSemaphores=&finished,
                swapchainCount=1,pSwapchains=&swapchain,pImageIndices=&imageIndex};
            result=present(queue,&presentation);
            if(result!=VK_ERROR_OUT_OF_DATE_KHR && result!=VK_SUBOPTIMAL_KHR)Check(result,"vkQueuePresentKHR");
            Check(idle(device),"vkDeviceWaitIdle");workPending=false;
            return suboptimal || result!=VK_SUCCESS ? VulkanPresentStatus.RecreateRequired : VulkanPresentStatus.Presented;
        }
        finally
        {
            if(workPending)_=idle(device);
            if(pool!=0)destroyPool(device,pool,null);
            if(pipeline!=0)destroyPipeline(device,pipeline,null);
            if(vertex!=0)destroyShader(device,vertex,null);
            if(fragment!=0)destroyShader(device,fragment,null);
            if(layout!=0)destroyLayout(device,layout,null);
            if(fb!=0)destroyFramebuffer(device,fb,null);
            if(pass!=0)destroyPass(device,pass,null);
            if(view!=0)destroyView(device,view,null);
            if(acquired!=0)destroyFence(device,acquired,null);
            if(finished!=0)destroySemaphore(device,finished,null);
            if(available!=0)destroySemaphore(device,available,null);
            if(swapchain!=0)destroySwapchain(device,swapchain,null);
        }
    }
}
