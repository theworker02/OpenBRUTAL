# Vulkan rendering reference implementation

## Scope
Vulkan 1.0, x64 Windows/Linux binding ABI, one graphics queue, original GLSL vertex/fragment shader pair compiled to SPIR-V, single-sampled fixed viewport and triangle list. No upstream BRUTAL code or assets. The offscreen path requires no window system. The optional GLFW 3 adapter owns one desktop window on the creating thread; callers must keep it alive through presentation and dispose it on that thread.

## Headless execution and correctness
1. Load instance/device functions; choose a graphics queue and RGBA8 color-attachment support.
2. Allocate an optimal tiled device image and host-visible coherent readback buffer; bind memory.
3. Create image view, render pass, framebuffer, pipeline layout, shaders and graphics pipeline.
4. Record an RGBA8 clear, bind pipeline, issue vkCmdDraw(3, 1, 0, 0). The render-pass dependency orders color writes and final transfer-source layout before copy.
5. Copy image to the tightly packed buffer. Translate a logical transfer-write to host-read dependency into a Vulkan buffer memory barrier and submit; wait on a fence.
6. Map readback. Verify all pixels against analytical triangle coverage and exact clear/fragment colors (one quantization level of tolerance, edge band for rasterization rounding).
7. Destroy all children before allocation/device/instance; drain pending submitted work on failure.

`VulkanTriangleResult.WritePpm` exports verified bytes to P6 RGB. No screenshot is synthesized by CPU; geometry is assessed against the driver-generated image.

## Window presentation
GLFW provides native required instance extensions and surface creation. Select a queue family with both graphics and surface present support, and require VK_KHR_swapchain. Use FIFO, choose a supported RGBA/BGRA format, clamp extent and image count, choose a supported composite-alpha mode. Acquire a swapchain image with semaphore/fence, record a real render pass and draw, submit waiting on acquire, signal rendering semaphore, present waiting on that semaphore. Queue/device idle completes cleanup. Out-of-date/suboptimal surfaces return RecreateRequired; minimized framebuffers return the same status without allocation.

This first WSI path is deliberately synchronous and scoped: it recreates instance/device/swapchain each call, supports only one GLFW window and common graphics/present family, and prefers known 8-bit surface formats. The GLFW Resize API requests a logical window size; the validated smoke path renders at the actual updated framebuffer size, disposes the window, and opens a new one. The sample loop demonstrates behavior, not maximum FPS. It is not a production frame lifecycle. Next: persistent device and swapchain owner, oldSwapchain recreation, per-image/per-frame synchronization, and independent queue families.

## Validation
- Mesa software Vulkan (Lavapipe) and Khronos validation layer, including synchronization validation.
- Set OPENBRUTAL_REQUIRE_VULKAN=1 to require native transfer and graphics.
- Set OPENBRUTAL_REQUIRE_WSI=1 under desktop/Xvfb to require native presentation.
- Set VK_INSTANCE_LAYERS=VK_LAYER_KHRONOS_validation and OPENBRUTAL_REQUIRE_VALIDATION=1 to require layer presence. CI fails if validation reports an error/VUID.
- Set VK_LAYER_ENABLES=VK_VALIDATION_FEATURE_ENABLE_SYNCHRONIZATION_VALIDATION_EXT for synchronization validation.
- CI validates exact embedded SPIR-V and compiled C ABI, then publishes actual triangle PPM and logs as artifacts.
- Physical GPU, Windows WSI, high-DPI window handling, device loss recovery and portability subset remain unverified.

## Research references
- [Vulkan specification: graphics pipelines](https://docs.vulkan.org/spec/latest/chapters/pipelines.html)
- [Vulkan specification: synchronization](https://docs.vulkan.org/spec/latest/chapters/synchronization.html)
- [Vulkan specification: window system integration](https://docs.vulkan.org/spec/latest/chapters/VK_KHR_surface/wsi.html)
- [GLFW Vulkan guide](https://www.glfw.org/docs/3.4/vulkan_guide.html)
