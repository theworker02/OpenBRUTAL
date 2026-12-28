using OpenBrutal.Interop;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

public sealed record VulkanTriangleResult(VulkanSmokeStatus Status, string? DeviceName, int Width, int Height,
    ReadOnlyMemory<byte> Rgba, int TrianglePixels, string? Error)
{
    /// <summary>Writes an RGB PPM screenshot without a platform-specific image library.</summary>
    public void WritePpm(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (Status != VulkanSmokeStatus.Succeeded || Rgba.Length != checked(Width * Height * 4))
            throw new InvalidOperationException("No completed image to write.");
        output.Write(System.Text.Encoding.ASCII.GetBytes($"P6\n{Width} {Height}\n255\n"));
        var row = new byte[Width * 3];
        var data = Rgba.Span;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
                data.Slice((y * Width + x) * 4, 3).CopyTo(row.AsSpan(x * 3));
            output.Write(row);
        }
    }
}

public static unsafe partial class VulkanRuntime
{
    /// <summary>Draw an original shader-generated triangle into an optimal tiled RGBA8 image
    /// with a Vulkan 1.0 graphics pipeline. Read back every pixel after a fenced submission.</summary>
    public static VulkanTriangleResult RenderTriangle(int width = 128, int height = 128)
    {
        if (width is < 16 or > 2048) throw new ArgumentOutOfRangeException(nameof(width));
        if (height is < 16 or > 2048) throw new ArgumentOutOfRangeException(nameof(height));
        string? deviceName = null;
        VulkanTriangleResult Fail(VulkanSmokeStatus status, string? error) => new(status, deviceName, width, height, ReadOnlyMemory<byte>.Empty, 0, error);
        if (!TryLoader(out NativeModule? loader, out string? reason) || loader is null)
            return Fail(VulkanSmokeStatus.Unavailable, reason);
        using (loader)
        {
            try
            {
                return loader.Invoke<vkGetInstanceProcAddr, VulkanTriangleResult>("vkGetInstanceProcAddr", get =>
                    WithInstance(get, instance =>
                    {
                        var devices = GetDevices(get, instance);
                        var formats = Resolve<vkGetPhysicalDeviceFormatProperties>(get, instance, "vkGetPhysicalDeviceFormatProperties");
                        var supported = devices.Where(d =>
                        {
                            VkFormatProperties p = new();
                            formats(d.Handle, VK_FORMAT_R8G8B8A8_UNORM, &p);
                            return (p.optimalTilingFeatures & VK_FORMAT_FEATURE_COLOR_ATTACHMENT_BIT) != 0;
                        }).ToArray();
                        var selection = VulkanDeviceSelector.Select(supported.Select(d => d.Info), VulkanQueueCapabilities.Graphics);
                        if (selection is null) return Fail(VulkanSmokeStatus.Unavailable, "No graphics queue with RGBA8 color attachment support.");
                        var selected = supported.Single(d => d.Info.Index == selection.Value.DeviceIndex);
                        deviceName = selected.Info.Name;
                        var pixels = WithDevice(get, instance, selected.Handle, selection.Value.QueueFamilyIndex,
                            (device, deviceGet) => DrawToImage(get, instance, selected.Handle, device, deviceGet,
                                selection.Value.QueueFamilyIndex, (uint)width, (uint)height));
                        int count = VerifyTrianglePixels(pixels, width, height);
                        return new VulkanTriangleResult(VulkanSmokeStatus.Succeeded, deviceName, width, height, pixels, count, null);
                    }));
            }
            catch (VulkanUnavailableException ex) { return Fail(VulkanSmokeStatus.Unavailable, ex.Message); }
            catch (Exception ex) when (ex is InvalidOperationException or EntryPointNotFoundException)
            { return Fail(VulkanSmokeStatus.Failed, ex.Message); }
        }
    }

    // All pixels must match one of the two colors and pixels away from rasterization
    // edges must match the analytic triangle. A one-pixel edge band tolerates rounding.
    private static int VerifyTrianglePixels(byte[] pixels, int width, int height)
    {
        int count = 0;
        double epsilon = 4.0 / Math.Min(width, height);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int i = (y * width + x) * 4;
            bool triangle = pixels[i] == 255 && Math.Abs(pixels[i + 1] - 64) <= 1 && pixels[i + 2] == 0 && pixels[i + 3] == 255;
            bool background = pixels[i] == 0 && pixels[i + 1] == 0 && pixels[i + 2] == 255 && pixels[i + 3] == 255;
            double nx = 2.0 * (x + 0.5) / width - 1, ny = 2.0 * (y + 0.5) / height - 1;
            double halfWidth = 0.75 * (0.75 - ny) / 1.4;
            double distance = Math.Min(Math.Min(ny + 0.65, 0.75 - ny), halfWidth - Math.Abs(nx));
            if ((!triangle && !background) || (distance > epsilon && !triangle) || (distance < -epsilon && !background))
                throw new InvalidOperationException($"Triangle readback mismatch at ({x}, {y}).");
            if (triangle) count++;
        }
        if (count == 0 || count == width * height) throw new InvalidOperationException("Triangle coverage is empty or full.");
        return count;
    }

    private static byte[] DrawToImage(vkGetInstanceProcAddr get, nint instance, nint physical, nint device,
        vkGetDeviceProcAddr deviceGet, uint family, uint width, uint height)
    {
        T R<T>(string name) where T : Delegate => ResolveDevice<T>(deviceGet, device, name);
        // Resolve the commands needed for both construction and destruction before allocating.
        var createImage = R<vkCreateImage>("vkCreateImage");
        var destroyImage = R<vkDestroyImage>("vkDestroyImage");
        var imageRequirements = R<vkGetImageMemoryRequirements>("vkGetImageMemoryRequirements");
        var bindImage = R<vkBindImageMemory>("vkBindImageMemory");
        var createView = R<vkCreateImageView>("vkCreateImageView");
        var destroyView = R<vkDestroyImageView>("vkDestroyImageView");
        var createBuffer = R<vkCreateBuffer>("vkCreateBuffer");
        var destroyBuffer = R<vkDestroyBuffer>("vkDestroyBuffer");
        var bufferRequirements = R<vkGetBufferMemoryRequirements>("vkGetBufferMemoryRequirements");
        var bindBuffer = R<vkBindBufferMemory>("vkBindBufferMemory");
        var allocate = R<vkAllocateMemory>("vkAllocateMemory");
        var free = R<vkFreeMemory>("vkFreeMemory");
        var createPass = R<vkCreateRenderPass>("vkCreateRenderPass");
        var destroyPass = R<vkDestroyRenderPass>("vkDestroyRenderPass");
        var createFramebuffer = R<vkCreateFramebuffer>("vkCreateFramebuffer");
        var destroyFramebuffer = R<vkDestroyFramebuffer>("vkDestroyFramebuffer");
        var createLayout = R<vkCreatePipelineLayout>("vkCreatePipelineLayout");
        var destroyLayout = R<vkDestroyPipelineLayout>("vkDestroyPipelineLayout");
        var createShader = R<vkCreateShaderModule>("vkCreateShaderModule");
        var destroyShader = R<vkDestroyShaderModule>("vkDestroyShaderModule");
        var createPipeline = R<vkCreateGraphicsPipelines>("vkCreateGraphicsPipelines");
        var destroyPipeline = R<vkDestroyPipeline>("vkDestroyPipeline");
        var createPool = R<vkCreateCommandPool>("vkCreateCommandPool");
        var destroyPool = R<vkDestroyCommandPool>("vkDestroyCommandPool");
        var allocateCommands = R<vkAllocateCommandBuffers>("vkAllocateCommandBuffers");
        var begin = R<vkBeginCommandBuffer>("vkBeginCommandBuffer");
        var end = R<vkEndCommandBuffer>("vkEndCommandBuffer");
        var beginPass = R<vkCmdBeginRenderPass>("vkCmdBeginRenderPass");
        var endPass = R<vkCmdEndRenderPass>("vkCmdEndRenderPass");
        var bindPipeline = R<vkCmdBindPipeline>("vkCmdBindPipeline");
        var draw = R<vkCmdDraw>("vkCmdDraw");
        var copy = R<vkCmdCopyImageToBuffer>("vkCmdCopyImageToBuffer");
        var barrier = R<vkCmdPipelineBarrier>("vkCmdPipelineBarrier");
        var getQueue = R<vkGetDeviceQueue>("vkGetDeviceQueue");
        var createFence = R<vkCreateFence>("vkCreateFence");
        var destroyFence = R<vkDestroyFence>("vkDestroyFence");
        var submit = R<vkQueueSubmit>("vkQueueSubmit");
        var wait = R<vkWaitForFences>("vkWaitForFences");
        var idle = R<vkDeviceWaitIdle>("vkDeviceWaitIdle");
        var map = R<vkMapMemory>("vkMapMemory");
        var unmap = R<vkUnmapMemory>("vkUnmapMemory");
        var properties = Resolve<vkGetPhysicalDeviceMemoryProperties>(get, instance, "vkGetPhysicalDeviceMemoryProperties");

        ulong image = 0, imageMemory = 0, view = 0, buffer = 0, bufferMemory = 0, pass = 0, framebuffer = 0;
        ulong layout = 0, vertex = 0, fragment = 0, pipeline = 0, pool = 0, fence = 0;
        nint command = 0, queue = 0;
        bool pending = false;
        ulong bytes = checked((ulong)width * height * 4);
        try
        {
            VkPhysicalDeviceMemoryProperties props = new();
            properties(physical, &props);
            VkImageCreateInfo imageInfo = new()
            {
                sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO, imageType = VK_IMAGE_TYPE_2D, format = VK_FORMAT_R8G8B8A8_UNORM,
                extent = new() { width = width, height = height, depth = 1 }, mipLevels = 1, arrayLayers = 1,
                samples = (int)VK_SAMPLE_COUNT_1_BIT, tiling = VK_IMAGE_TILING_OPTIMAL, usage = VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT,
                sharingMode = VK_SHARING_MODE_EXCLUSIVE, initialLayout = VK_IMAGE_LAYOUT_UNDEFINED
            };
            Check(createImage(device, &imageInfo, null, &image), "vkCreateImage");
            VkMemoryRequirements req = new();
            imageRequirements(device, image, &req);
            VkMemoryAllocateInfo allocation = new() { sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO, allocationSize = req.size,
                memoryTypeIndex = SelectImageMemory(props, req.memoryTypeBits) };
            Check(allocate(device, &allocation, null, &imageMemory), "vkAllocateMemory(image)");
            Check(bindImage(device, image, imageMemory, 0), "vkBindImageMemory");
            VkImageViewCreateInfo viewInfo = new()
            {
                sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO, image = image, viewType = VK_IMAGE_VIEW_TYPE_2D,
                format = VK_FORMAT_R8G8B8A8_UNORM,
                subresourceRange = new() { aspectMask = VK_IMAGE_ASPECT_COLOR_BIT, levelCount = 1, layerCount = 1 }
            };
            Check(createView(device, &viewInfo, null, &view), "vkCreateImageView");
            VkBufferCreateInfo bufferInfo = new() { sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO, size = bytes,
                usage = VK_BUFFER_USAGE_TRANSFER_DST_BIT, sharingMode = VK_SHARING_MODE_EXCLUSIVE };
            Check(createBuffer(device, &bufferInfo, null, &buffer), "vkCreateBuffer");
            bufferRequirements(device, buffer, &req);
            allocation.allocationSize = req.size;
            allocation.memoryTypeIndex = SelectMemoryType(props, req.memoryTypeBits);
            Check(allocate(device, &allocation, null, &bufferMemory), "vkAllocateMemory(readback)");
            Check(bindBuffer(device, buffer, bufferMemory, 0), "vkBindBufferMemory");

            VkAttachmentDescription color = new()
            {
                format = VK_FORMAT_R8G8B8A8_UNORM, samples = (int)VK_SAMPLE_COUNT_1_BIT,
                loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR, storeOp = VK_ATTACHMENT_STORE_OP_STORE,
                stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE, stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE,
                initialLayout = VK_IMAGE_LAYOUT_UNDEFINED, finalLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL
            };
            VkAttachmentReference reference = new() { attachment = 0, layout = VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL };
            VkSubpassDescription subpass = new() { pipelineBindPoint = VK_PIPELINE_BIND_POINT_GRAPHICS, colorAttachmentCount = 1, pColorAttachments = &reference };
            // Explicit external dependency covers both color writes and the final layout transition before copy.
            VkSubpassDependency dependency = new()
            {
                srcSubpass = 0, dstSubpass = uint.MaxValue, srcStageMask = VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT,
                dstStageMask = VK_PIPELINE_STAGE_TRANSFER_BIT, srcAccessMask = VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT,
                dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT
            };
            VkRenderPassCreateInfo passInfo = new() { sType = VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO,
                attachmentCount = 1, pAttachments = &color, subpassCount = 1, pSubpasses = &subpass,
                dependencyCount = 1, pDependencies = &dependency };
            Check(createPass(device, &passInfo, null, &pass), "vkCreateRenderPass");
            VkFramebufferCreateInfo fbInfo = new() { sType = VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO,
                renderPass = pass, attachmentCount = 1, pAttachments = &view, width = width, height = height, layers = 1 };
            Check(createFramebuffer(device, &fbInfo, null, &framebuffer), "vkCreateFramebuffer");
            VkPipelineLayoutCreateInfo layoutInfo = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO };
            Check(createLayout(device, &layoutInfo, null, &layout), "vkCreatePipelineLayout");
            vertex = CreateShader(device, createShader, TriangleShaders.Vertex);
            fragment = CreateShader(device, createShader, TriangleShaders.Fragment);
            CreateTrianglePipeline(device, createPipeline, pass, layout, vertex, fragment, width, height, &pipeline);

            getQueue(device, family, 0, &queue);
            if (queue == 0) throw new InvalidOperationException("Null graphics queue.");
            VkCommandPoolCreateInfo poolInfo = new() { sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO, queueFamilyIndex = family };
            Check(createPool(device, &poolInfo, null, &pool), "vkCreateCommandPool");
            VkCommandBufferAllocateInfo cmdInfo = new() { sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
                commandPool = pool, level = VK_COMMAND_BUFFER_LEVEL_PRIMARY, commandBufferCount = 1 };
            Check(allocateCommands(device, &cmdInfo, &command), "vkAllocateCommandBuffers");
            VkCommandBufferBeginInfo beginInfo = new() { sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO, flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT };
            Check(begin(command, &beginInfo), "vkBeginCommandBuffer");
            VkClearValue clear = new();
            clear.color.float32[2] = 1; clear.color.float32[3] = 1;
            VkRenderPassBeginInfo render = new() { sType = VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO, renderPass = pass,
                framebuffer = framebuffer, renderArea = new() { extent = new() { width = width, height = height } },
                clearValueCount = 1, pClearValues = &clear };
            beginPass(command, &render, VK_SUBPASS_CONTENTS_INLINE);
            bindPipeline(command, VK_PIPELINE_BIND_POINT_GRAPHICS, pipeline);
            draw(command, 3, 1, 0, 0);
            endPass(command);
            VkBufferImageCopy region = new() { imageSubresource = new() { aspectMask = VK_IMAGE_ASPECT_COLOR_BIT, layerCount = 1 },
                imageExtent = new() { width = width, height = height, depth = 1 } };
            copy(command, image, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, buffer, 1, &region);
            var (masks, host) = VulkanSynchronization.TransferToHost(buffer, bytes);
            barrier(command, masks.SourceStages, masks.DestinationStages, 0, 0, null, 1, &host, 0, null);
            Check(end(command), "vkEndCommandBuffer");
            VkFenceCreateInfo fenceInfo = new() { sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO };
            Check(createFence(device, &fenceInfo, null, &fence), "vkCreateFence");
            VkSubmitInfo submission = new() { sType = VK_STRUCTURE_TYPE_SUBMIT_INFO, commandBufferCount = 1, pCommandBuffers = &command };
            Check(submit(queue, 1, &submission, fence), "vkQueueSubmit");
            pending = true;
            Check(wait(device, 1, &fence, 1, 10_000_000_000), "vkWaitForFences");
            pending = false;
            void* mapped = null;
            Check(map(device, bufferMemory, 0, bytes, 0, &mapped), "vkMapMemory");
            try
            {
                if (mapped == null) throw new InvalidOperationException("Null readback pointer.");
                return new ReadOnlySpan<byte>(mapped, checked((int)bytes)).ToArray();
            }
            finally { unmap(device, bufferMemory); }
        }
        finally
        {
            if (pending) _ = idle(device);
            if (fence != 0) destroyFence(device, fence, null);
            if (pool != 0) destroyPool(device, pool, null);
            if (pipeline != 0) destroyPipeline(device, pipeline, null);
            if (vertex != 0) destroyShader(device, vertex, null);
            if (fragment != 0) destroyShader(device, fragment, null);
            if (layout != 0) destroyLayout(device, layout, null);
            if (framebuffer != 0) destroyFramebuffer(device, framebuffer, null);
            if (pass != 0) destroyPass(device, pass, null);
            if (view != 0) destroyView(device, view, null);
            if (image != 0) destroyImage(device, image, null);
            if (imageMemory != 0) free(device, imageMemory, null);
            if (buffer != 0) destroyBuffer(device, buffer, null);
            if (bufferMemory != 0) free(device, bufferMemory, null);
        }
    }

    private static uint SelectImageMemory(VkPhysicalDeviceMemoryProperties props, uint allowed)
    {
        if (props.memoryTypeCount > 32) throw new InvalidOperationException("Invalid memory type count.");
        for (uint i = 0; i < props.memoryTypeCount; i++)
            if ((allowed & (1u << (int)i)) != 0 && (props.memoryTypes[(int)i].propertyFlags & VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT) != 0)
                return i;
        for (uint i = 0; i < props.memoryTypeCount; i++) if ((allowed & (1u << (int)i)) != 0) return i;
        throw new VulkanUnavailableException("No compatible image memory type.");
    }

    private static ulong CreateShader(nint device, vkCreateShaderModule create, ReadOnlySpan<uint> words)
    {
        fixed (uint* code = words)
        {
            VkShaderModuleCreateInfo info = new() { sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
                codeSize = checked((nuint)words.Length * sizeof(uint)), pCode = code };
            ulong shader = 0;
            Check(create(device, &info, null, &shader), "vkCreateShaderModule");
            return shader;
        }
    }

    private static void CreateTrianglePipeline(nint device, vkCreateGraphicsPipelines create, ulong pass, ulong layout,
        ulong vertex, ulong fragment, uint width, uint height, ulong* pipeline)
    {
        byte* entry = stackalloc byte[] { (byte)'m', (byte)'a', (byte)'i', (byte)'n', 0 };
        VkPipelineShaderStageCreateInfo* stages = stackalloc VkPipelineShaderStageCreateInfo[2];
        stages[0] = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, stage = (int)VK_SHADER_STAGE_VERTEX_BIT, module = vertex, pName = entry };
        stages[1] = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, stage = (int)VK_SHADER_STAGE_FRAGMENT_BIT, module = fragment, pName = entry };
        VkPipelineVertexInputStateCreateInfo input = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO };
        VkPipelineInputAssemblyStateCreateInfo assembly = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO, topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST };
        VkViewport viewport = new() { width = width, height = height, maxDepth = 1 };
        VkRect2D scissor = new() { extent = new() { width = width, height = height } };
        VkPipelineViewportStateCreateInfo viewportState = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
            viewportCount = 1, pViewports = &viewport, scissorCount = 1, pScissors = &scissor };
        VkPipelineRasterizationStateCreateInfo raster = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,
            polygonMode = VK_POLYGON_MODE_FILL, cullMode = VK_CULL_MODE_NONE, frontFace = VK_FRONT_FACE_COUNTER_CLOCKWISE, lineWidth = 1 };
        VkPipelineMultisampleStateCreateInfo multisampling = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO, rasterizationSamples = (int)VK_SAMPLE_COUNT_1_BIT };
        VkPipelineColorBlendAttachmentState color = new() { colorWriteMask = VK_COLOR_COMPONENT_R_BIT | VK_COLOR_COMPONENT_G_BIT | VK_COLOR_COMPONENT_B_BIT | VK_COLOR_COMPONENT_A_BIT };
        VkPipelineColorBlendStateCreateInfo blend = new() { sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO, attachmentCount = 1, pAttachments = &color };
        VkGraphicsPipelineCreateInfo info = new() { sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
            stageCount = 2, pStages = stages, pVertexInputState = &input, pInputAssemblyState = &assembly,
            pViewportState = &viewportState, pRasterizationState = &raster, pMultisampleState = &multisampling,
            pColorBlendState = &blend, layout = layout, renderPass = pass, basePipelineIndex = -1 };
        Check(create(device, 0, 1, &info, null, pipeline), "vkCreateGraphicsPipelines");
    }
}
