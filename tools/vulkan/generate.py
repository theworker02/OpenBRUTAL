#!/usr/bin/env python3
"""Generate the explicitly supported Vulkan core ABI subset from a pinned vk.xml.
No upstream BRUTAL code is consumed. Unsupported registry constructs fail closed.
"""
import argparse
import hashlib
import pathlib
import re
import xml.etree.ElementTree as ET

REGISTRY_TAG = "vulkan-sdk-1.4.309.0"
REGISTRY_SHA256 = "1adbeb17c00be04771aac41bbb33850ff83c3503b42dcb2a25a96b4fd79c7e07"
ROOT = pathlib.Path(__file__).resolve().parents[2]
STRUCTS = """
VkApplicationInfo VkInstanceCreateInfo VkExtensionProperties VkLayerProperties
VkPhysicalDeviceProperties VkPhysicalDeviceLimits VkPhysicalDeviceSparseProperties VkPhysicalDeviceFeatures
VkExtent3D VkQueueFamilyProperties VkPhysicalDeviceMemoryProperties VkMemoryType VkMemoryHeap
VkDeviceQueueCreateInfo VkDeviceCreateInfo VkBufferCreateInfo VkMemoryRequirements VkMemoryAllocateInfo
VkCommandPoolCreateInfo VkCommandBufferAllocateInfo VkCommandBufferBeginInfo VkSubmitInfo VkFenceCreateInfo
VkBufferMemoryBarrier VkFormatProperties VkImageCreateInfo VkImageViewCreateInfo VkImageSubresourceRange
VkImageSubresourceLayers VkComponentMapping VkExtent2D VkOffset2D VkOffset3D VkRect2D
VkAttachmentDescription VkAttachmentReference VkSubpassDescription VkSubpassDependency VkRenderPassCreateInfo
VkFramebufferCreateInfo VkShaderModuleCreateInfo VkPipelineShaderStageCreateInfo VkPipelineVertexInputStateCreateInfo
VkPipelineInputAssemblyStateCreateInfo VkViewport VkPipelineViewportStateCreateInfo VkPipelineRasterizationStateCreateInfo
VkPipelineMultisampleStateCreateInfo VkPipelineColorBlendAttachmentState VkPipelineColorBlendStateCreateInfo
VkPipelineLayoutCreateInfo VkGraphicsPipelineCreateInfo VkRenderPassBeginInfo VkImageMemoryBarrier VkBufferImageCopy
VkClearColorValue VkClearDepthStencilValue VkClearValue
VkSurfaceCapabilitiesKHR VkSurfaceFormatKHR VkSwapchainCreateInfoKHR VkPresentInfoKHR VkSemaphoreCreateInfo
VkVertexInputBindingDescription VkVertexInputAttributeDescription VkPipelineDepthStencilStateCreateInfo VkStencilOpState
VkSamplerCreateInfo VkDescriptorSetLayoutBinding VkDescriptorSetLayoutCreateInfo VkDescriptorPoolSize VkDescriptorPoolCreateInfo
VkDescriptorSetAllocateInfo VkDescriptorImageInfo VkDescriptorBufferInfo VkWriteDescriptorSet VkPushConstantRange VkImageBlit VkQueryPoolCreateInfo
""".split()
COMMANDS = """
vkGetInstanceProcAddr vkGetDeviceProcAddr vkEnumerateInstanceVersion vkEnumerateInstanceExtensionProperties
vkEnumerateInstanceLayerProperties vkCreateInstance vkDestroyInstance vkEnumeratePhysicalDevices
vkGetPhysicalDeviceProperties vkGetPhysicalDeviceQueueFamilyProperties vkGetPhysicalDeviceMemoryProperties
vkCreateDevice vkDestroyDevice vkGetDeviceQueue vkDeviceWaitIdle vkCreateBuffer vkDestroyBuffer
vkGetBufferMemoryRequirements vkAllocateMemory vkFreeMemory vkBindBufferMemory vkMapMemory vkUnmapMemory
vkCreateCommandPool vkDestroyCommandPool vkAllocateCommandBuffers vkBeginCommandBuffer vkEndCommandBuffer
vkCmdFillBuffer vkCmdPipelineBarrier vkCreateFence vkDestroyFence vkQueueSubmit vkWaitForFences
vkGetPhysicalDeviceFormatProperties vkCreateImage vkDestroyImage vkGetImageMemoryRequirements vkBindImageMemory
vkCreateImageView vkDestroyImageView vkCreateRenderPass vkDestroyRenderPass vkCreateFramebuffer vkDestroyFramebuffer
vkCreateShaderModule vkDestroyShaderModule vkCreatePipelineLayout vkDestroyPipelineLayout vkCreateGraphicsPipelines
vkDestroyPipeline vkCmdBeginRenderPass vkCmdEndRenderPass vkCmdBindPipeline vkCmdDraw vkCmdCopyImageToBuffer
vkDestroySurfaceKHR vkGetPhysicalDeviceSurfaceSupportKHR vkGetPhysicalDeviceSurfaceCapabilitiesKHR
vkGetPhysicalDeviceSurfaceFormatsKHR vkGetPhysicalDeviceSurfacePresentModesKHR vkEnumerateDeviceExtensionProperties
vkCreateSwapchainKHR vkDestroySwapchainKHR vkGetSwapchainImagesKHR vkAcquireNextImageKHR vkQueuePresentKHR
vkCreateSemaphore vkDestroySemaphore vkQueueWaitIdle vkResetCommandPool vkResetFences
vkCmdBindVertexBuffers vkCmdBindIndexBuffer vkCmdDrawIndexed vkCmdCopyBufferToImage vkCmdBlitImage
vkCreateSampler vkDestroySampler vkCreateDescriptorSetLayout vkDestroyDescriptorSetLayout vkCreateDescriptorPool
vkDestroyDescriptorPool vkAllocateDescriptorSets vkUpdateDescriptorSets vkCmdBindDescriptorSets vkCmdPushConstants
vkCreateQueryPool vkDestroyQueryPool vkCmdResetQueryPool vkCmdWriteTimestamp vkGetQueryPoolResults
""".split()
CONSTANTS = """
VK_SUCCESS VK_INCOMPLETE VK_STRUCTURE_TYPE_APPLICATION_INFO VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO
VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO
VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO
VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO
VK_STRUCTURE_TYPE_SUBMIT_INFO VK_STRUCTURE_TYPE_FENCE_CREATE_INFO VK_STRUCTURE_TYPE_BUFFER_MEMORY_BARRIER
VK_QUEUE_GRAPHICS_BIT VK_QUEUE_COMPUTE_BIT VK_QUEUE_TRANSFER_BIT
VK_PHYSICAL_DEVICE_TYPE_OTHER VK_PHYSICAL_DEVICE_TYPE_INTEGRATED_GPU VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU
VK_PHYSICAL_DEVICE_TYPE_VIRTUAL_GPU VK_PHYSICAL_DEVICE_TYPE_CPU
VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT VK_MEMORY_PROPERTY_HOST_COHERENT_BIT VK_BUFFER_USAGE_TRANSFER_DST_BIT
VK_SHARING_MODE_EXCLUSIVE VK_COMMAND_BUFFER_LEVEL_PRIMARY VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT
VK_ACCESS_TRANSFER_WRITE_BIT VK_ACCESS_HOST_READ_BIT VK_PIPELINE_STAGE_TRANSFER_BIT VK_PIPELINE_STAGE_HOST_BIT
VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO
VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO
VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO
VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO
VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO
VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO
VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER VK_IMAGE_TYPE_2D VK_IMAGE_VIEW_TYPE_2D VK_FORMAT_R8G8B8A8_UNORM
VK_IMAGE_TILING_OPTIMAL VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT VK_IMAGE_USAGE_TRANSFER_SRC_BIT VK_SAMPLE_COUNT_1_BIT
VK_IMAGE_LAYOUT_UNDEFINED VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL
VK_ATTACHMENT_LOAD_OP_CLEAR VK_ATTACHMENT_LOAD_OP_DONT_CARE VK_ATTACHMENT_STORE_OP_STORE VK_ATTACHMENT_STORE_OP_DONT_CARE
VK_PIPELINE_BIND_POINT_GRAPHICS VK_IMAGE_ASPECT_COLOR_BIT VK_SHADER_STAGE_VERTEX_BIT VK_SHADER_STAGE_FRAGMENT_BIT
VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST VK_POLYGON_MODE_FILL VK_CULL_MODE_NONE VK_FRONT_FACE_COUNTER_CLOCKWISE
VK_COLOR_COMPONENT_R_BIT VK_COLOR_COMPONENT_G_BIT VK_COLOR_COMPONENT_B_BIT VK_COLOR_COMPONENT_A_BIT
VK_SUBPASS_CONTENTS_INLINE VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT VK_ACCESS_TRANSFER_READ_BIT
VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT VK_FORMAT_FEATURE_COLOR_ATTACHMENT_BIT
VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR VK_STRUCTURE_TYPE_PRESENT_INFO_KHR VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO
VK_IMAGE_LAYOUT_PRESENT_SRC_KHR VK_SUBOPTIMAL_KHR VK_ERROR_OUT_OF_DATE_KHR VK_PRESENT_MODE_FIFO_KHR
VK_COLOR_SPACE_SRGB_NONLINEAR_KHR VK_FORMAT_B8G8R8A8_UNORM VK_FORMAT_B8G8R8A8_SRGB VK_FORMAT_R8G8B8A8_SRGB
VK_FORMAT_UNDEFINED VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR
VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT VK_PIPELINE_STAGE_VERTEX_INPUT_BIT VK_PIPELINE_STAGE_VERTEX_SHADER_BIT
VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT VK_PIPELINE_STAGE_EARLY_FRAGMENT_TESTS_BIT
VK_PIPELINE_STAGE_LATE_FRAGMENT_TESTS_BIT VK_ACCESS_VERTEX_ATTRIBUTE_READ_BIT VK_ACCESS_INDEX_READ_BIT
VK_ACCESS_UNIFORM_READ_BIT VK_ACCESS_SHADER_READ_BIT VK_ACCESS_SHADER_WRITE_BIT VK_ACCESS_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT
VK_ACCESS_HOST_WRITE_BIT VK_IMAGE_LAYOUT_GENERAL VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL
VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL
VK_FORMAT_R32G32B32_SFLOAT VK_FORMAT_R32G32_SFLOAT VK_FORMAT_D32_SFLOAT VK_FORMAT_D16_UNORM
VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT VK_FORMAT_FEATURE_SAMPLED_IMAGE_BIT VK_FORMAT_FEATURE_SAMPLED_IMAGE_FILTER_LINEAR_BIT VK_FORMAT_FEATURE_BLIT_SRC_BIT VK_FORMAT_FEATURE_BLIT_DST_BIT
VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT VK_IMAGE_USAGE_SAMPLED_BIT VK_IMAGE_USAGE_TRANSFER_DST_BIT VK_IMAGE_ASPECT_DEPTH_BIT
VK_BUFFER_USAGE_VERTEX_BUFFER_BIT VK_BUFFER_USAGE_STORAGE_BUFFER_BIT VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT VK_BUFFER_USAGE_INDEX_BUFFER_BIT VK_BUFFER_USAGE_TRANSFER_SRC_BIT
VK_VERTEX_INPUT_RATE_VERTEX VK_INDEX_TYPE_UINT32 VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO VK_COMPARE_OP_LESS
VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO VK_FILTER_NEAREST VK_FILTER_LINEAR VK_SAMPLER_MIPMAP_MODE_NEAREST VK_SAMPLER_MIPMAP_MODE_LINEAR VK_SAMPLER_ADDRESS_MODE_REPEAT
VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO
VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER VK_DESCRIPTOR_TYPE_STORAGE_BUFFER VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER
VK_PIPELINE_STAGE_BOTTOM_OF_PIPE_BIT VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO VK_QUERY_TYPE_TIMESTAMP VK_QUERY_RESULT_64_BIT
VK_TIMEOUT VK_NOT_READY
""".split()
PRIMITIVES = {
    "void": "void", "char": "byte", "uint8_t": "byte", "int8_t": "sbyte",
    "uint16_t": "ushort", "int16_t": "short", "uint32_t": "uint", "int32_t": "int",
    "uint64_t": "ulong", "int64_t": "long", "float": "float", "double": "double", "size_t": "nuint"
}
FIXED_TYPES = set(PRIMITIVES.values()) - {"void", "nuint"}
STRUCTS += """
VkComputePipelineCreateInfo VkPhysicalDeviceFeatures2 VkPhysicalDeviceProperties2 VkPhysicalDeviceAccelerationStructurePropertiesKHR
VkPhysicalDeviceAccelerationStructureFeaturesKHR VkPhysicalDeviceRayQueryFeaturesKHR
VkPhysicalDeviceBufferDeviceAddressFeatures VkMemoryAllocateFlagsInfo VkBufferDeviceAddressInfo
VkDeviceOrHostAddressKHR VkDeviceOrHostAddressConstKHR VkAccelerationStructureGeometryTrianglesDataKHR
VkAccelerationStructureGeometryAabbsDataKHR VkAccelerationStructureGeometryInstancesDataKHR
VkAccelerationStructureGeometryDataKHR VkAccelerationStructureGeometryKHR VkAccelerationStructureBuildGeometryInfoKHR
VkAccelerationStructureBuildSizesInfoKHR VkAccelerationStructureCreateInfoKHR VkAccelerationStructureBuildRangeInfoKHR
VkAccelerationStructureDeviceAddressInfoKHR VkWriteDescriptorSetAccelerationStructureKHR VkMemoryBarrier
""".split()

COMMANDS += """
vkCmdDispatch vkCreateComputePipelines vkGetPhysicalDeviceFeatures2 vkGetPhysicalDeviceProperties2 vkGetBufferDeviceAddress
vkGetAccelerationStructureBuildSizesKHR vkCreateAccelerationStructureKHR vkDestroyAccelerationStructureKHR
vkCmdBuildAccelerationStructuresKHR vkGetAccelerationStructureDeviceAddressKHR
""".split()

CONSTANTS += """
VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO VK_SHADER_STAGE_COMPUTE_BIT VK_PIPELINE_BIND_POINT_COMPUTE
VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2 VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROPERTIES_2
VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ACCELERATION_STRUCTURE_PROPERTIES_KHR
VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_ACCELERATION_STRUCTURE_FEATURES_KHR VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_RAY_QUERY_FEATURES_KHR
VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_BUFFER_DEVICE_ADDRESS_FEATURES VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_FLAGS_INFO
VK_STRUCTURE_TYPE_BUFFER_DEVICE_ADDRESS_INFO VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_TRIANGLES_DATA_KHR
VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_INSTANCES_DATA_KHR VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_GEOMETRY_KHR
VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_BUILD_GEOMETRY_INFO_KHR VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_BUILD_SIZES_INFO_KHR
VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_CREATE_INFO_KHR VK_STRUCTURE_TYPE_ACCELERATION_STRUCTURE_DEVICE_ADDRESS_INFO_KHR
VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET_ACCELERATION_STRUCTURE_KHR VK_STRUCTURE_TYPE_MEMORY_BARRIER
VK_BUFFER_USAGE_SHADER_DEVICE_ADDRESS_BIT VK_BUFFER_USAGE_ACCELERATION_STRUCTURE_BUILD_INPUT_READ_ONLY_BIT_KHR
VK_BUFFER_USAGE_ACCELERATION_STRUCTURE_STORAGE_BIT_KHR VK_MEMORY_ALLOCATE_DEVICE_ADDRESS_BIT
VK_ACCELERATION_STRUCTURE_TYPE_BOTTOM_LEVEL_KHR VK_ACCELERATION_STRUCTURE_TYPE_TOP_LEVEL_KHR
VK_FORMAT_FEATURE_ACCELERATION_STRUCTURE_VERTEX_BUFFER_BIT_KHR
VK_GEOMETRY_TYPE_TRIANGLES_KHR VK_GEOMETRY_TYPE_INSTANCES_KHR VK_GEOMETRY_OPAQUE_BIT_KHR
VK_ACCELERATION_STRUCTURE_BUILD_TYPE_DEVICE_KHR VK_BUILD_ACCELERATION_STRUCTURE_MODE_BUILD_KHR
VK_BUILD_ACCELERATION_STRUCTURE_PREFER_FAST_TRACE_BIT_KHR VK_DESCRIPTOR_TYPE_ACCELERATION_STRUCTURE_KHR
VK_ACCESS_ACCELERATION_STRUCTURE_READ_BIT_KHR VK_ACCESS_ACCELERATION_STRUCTURE_WRITE_BIT_KHR
VK_PIPELINE_STAGE_ACCELERATION_STRUCTURE_BUILD_BIT_KHR VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT
""".split()
CONSTANTS = list(dict.fromkeys(CONSTANTS))

def api_supported(node):
    return not node.get("api") or "vulkan" in node.get("api").split(",")

def main():
    arg = argparse.ArgumentParser(description=__doc__)
    arg.add_argument("registry", type=pathlib.Path)
    arg.add_argument("--verify", action="store_true", help="Compare generated files without writing.")
    args = arg.parse_args()
    raw = args.registry.read_bytes()
    if hashlib.sha256(raw).hexdigest() != REGISTRY_SHA256:
        raise SystemExit(f"Registry SHA-256 mismatch; expected official {REGISTRY_TAG}.")
    tree = ET.fromstring(raw)
    types = {n.get("name") or n.findtext("name"): n for n in tree.findall("./types/type") if api_supported(n)}
    enumerants = {n.get("name"): n for n in tree.findall("./enums/enum") if api_supported(n)}
    # KHR extension enums may use registry offsets rather than literal values.
    for extension in tree.findall("./extensions/extension"):
        if "vulkan" not in extension.get("supported", "").split(","):
            continue
        for enum in extension.findall("./require/enum"):
            if not api_supported(enum) or enum.get("alias"):
                continue
            if enum.get("offset") is not None:
                number = int(enum.get("extnumber", extension.get("number")))
                value = 1000000000 + (number - 1) * 1000 + int(enum.get("offset"))
                enum.set("value", str(-value if enum.get("dir") == "-" else value))
            if enum.get("value") is not None or enum.get("bitpos") is not None:
                enumerants[enum.get("name")] = enum
    for enum in tree.findall("./feature/require/enum"):
        if not api_supported(enum) or enum.get("alias"):
            continue
        if enum.get("offset") and enum.get("extnumber"):
            enum.set("value",str(1000000000 + (int(enum.get("extnumber"))-1)*1000 + int(enum.get("offset"))))
        if enum.get("value") or enum.get("bitpos"):
            enumerants[enum.get("name")] = enum
    commands = {n.findtext("proto/name"): n for n in tree.findall("./commands/command") if api_supported(n)}
    selected = set(STRUCTS)

    def managed_type(name, pointer_depth=0):
        if name in PRIMITIVES:
            result = PRIMITIVES[name]
        else:
            elem = types.get(name)
            if elem is None:
                raise ValueError(f"Unknown Vulkan type {name}")
            cat = elem.get("category")
            if cat == "handle":
                result = "nint" if elem.findtext("type") == "VK_DEFINE_HANDLE" else "ulong"
            elif cat in ("basetype", "bitmask"):
                result = managed_type(elem.findtext("type"))
            elif cat == "enum":
                result = "int"
            elif cat == "funcpointer":
                result = "nint"
            elif cat in ("struct", "union") and name in selected:
                result = name
            elif cat in ("struct", "union") and pointer_depth:
                result = "void"  # opaque pointer to intentionally unsupported type
            else:
                raise ValueError(f"Unsupported by-value type {name} ({cat})")
        return result + "*" * pointer_depth

    def declarator(elem):
        name = elem.findtext("name")
        t = elem.find("type")
        pointer_depth = (t.tail or "").count("*")
        mapped = managed_type(t.text, pointer_depth)
        # Only inspect declaration nodes, not Vulkan explanatory <comment> nodes.
        n = elem.find("name")
        array_text = n.tail or ""
        for child in list(elem)[list(elem).index(n)+1:]:
            if child.tag == "comment":
                break
            array_text += "".join(child.itertext()) + (child.tail or "")
        dims = re.findall(r"\[([^\]]+)\]", array_text)
        if len(dims) > 1:
            raise ValueError(f"Multidimensional array {name}: {dims}")
        length = None
        if dims:
            dimension = dims[0].strip()
            length = int(dimension) if dimension.isdigit() else int(enumerants[dimension].get("value"))
        return mapped, name, length

    output = [
        "// <auto-generated />",
        f"// Input: KhronosGroup/Vulkan-Headers {REGISTRY_TAG}, registry/vk.xml",
        f"// Registry SHA-256: {REGISTRY_SHA256}",
        "// Vulkan registry copyright 2015-2025 The Khronos Group Inc.; SPDX-License-Identifier: Apache-2.0 OR MIT",
        "// Generated declarations are distributed under Apache-2.0; generator implementation is original.",
        "using System.Runtime.CompilerServices;", "using System.Runtime.InteropServices;", "",
        "namespace OpenBrutal.Vulkan.Generated;", "",
        "internal static class VkConstants", "{"
    ]
    for name in CONSTANTS:
        elem = enumerants[name]
        if elem.get("bitpos") is not None:
            value = 1 << int(elem.get("bitpos"))
            t = "uint"
        else:
            value = int(elem.get("value"), 0)
            t = "int"
        output.append(f"    internal const {t} {name} = {value};")
    output += ["    internal const uint VK_QUEUE_FAMILY_IGNORED = uint.MaxValue;", "}", ""]
    c = ["/* Generated ABI fixture. Compile against Vulkan-Headers " + REGISTRY_TAG + ". */",
         "#include <stddef.h>", "#include <stdio.h>", "#include <vulkan/vulkan_core.h>",
         "int main(void) {"]
    for name in STRUCTS:
        t = types[name]
        arrays = []
        lines = []
        union = t.get("category") == "union"
        c.append(f'    printf("{name} size %zu\\n", sizeof({name}));')
        for member in t.findall("member"):
            if not api_supported(member):
                continue
            mapped, field, length = declarator(member)
            c.append(f'    printf("{name}.{field} offset %zu\\n", offsetof({name}, {field}));')
            if union:
                lines.append("    [FieldOffset(0)]")
            if length is None:
                lines.append(f"    public {mapped} @{field};")
            elif mapped in FIXED_TYPES:
                lines.append(f"    public fixed {mapped} @{field}[{length}];")
            elif mapped in selected:
                array_name = f"{name}_{field}_Array"
                arrays += [f"[InlineArray({length})]", f"internal struct {array_name}", "{",
                           f"    private {mapped} _element0;", "}", ""]
                lines.append(f"    public {array_name} @{field};")
            else:
                raise ValueError(f"Unsupported array element {mapped}")
        output += arrays + [f"[StructLayout(LayoutKind.{'Explicit' if union else 'Sequential'})]", f"internal unsafe struct {name}", "{"] + lines + ["}", ""]
    for name in COMMANDS:
        cmd = commands[name]
        ret = managed_type(cmd.findtext("proto/type"))
        params = []
        for param in cmd.findall("param"):
            if not api_supported(param):
                continue
            mapped, pname, length = declarator(param)
            if length is not None:
                raise ValueError(f"Unsupported command array parameter {name}.{pname}")
            params.append(f"{mapped} @{pname}")
        output += ["[UnmanagedFunctionPointer(CallingConvention.Winapi)]",
                   f"internal unsafe delegate {ret} {name}({', '.join(params)});", ""]
    c.extend(["    return 0;", "}"])
    files = {
        ROOT / "src/OpenBrutal.Vulkan/Generated/VkCore.g.cs": "\n".join(output).rstrip() + "\n",
        ROOT / "tools/vulkan/abi-layout.c": "\n".join(c) + "\n",
    }
    for path, content in files.items():
        if args.verify:
            if not path.exists() or path.read_text() != content:
                raise SystemExit(f"Generated file mismatch: {path}")
        else:
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text(content)
        print(f"{'Verified' if args.verify else 'Generated'} {path.relative_to(ROOT)}")
    print(f"{len(STRUCTS)} structs, {len(COMMANDS)} commands, {len(CONSTANTS)+1} constants")

if __name__ == "__main__":
    main()
