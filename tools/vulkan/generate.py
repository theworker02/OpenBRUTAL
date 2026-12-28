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
VkBufferMemoryBarrier
""".split()
COMMANDS = """
vkGetInstanceProcAddr vkGetDeviceProcAddr vkEnumerateInstanceVersion vkEnumerateInstanceExtensionProperties
vkEnumerateInstanceLayerProperties vkCreateInstance vkDestroyInstance vkEnumeratePhysicalDevices
vkGetPhysicalDeviceProperties vkGetPhysicalDeviceQueueFamilyProperties vkGetPhysicalDeviceMemoryProperties
vkCreateDevice vkDestroyDevice vkGetDeviceQueue vkDeviceWaitIdle vkCreateBuffer vkDestroyBuffer
vkGetBufferMemoryRequirements vkAllocateMemory vkFreeMemory vkBindBufferMemory vkMapMemory vkUnmapMemory
vkCreateCommandPool vkDestroyCommandPool vkAllocateCommandBuffers vkBeginCommandBuffer vkEndCommandBuffer
vkCmdFillBuffer vkCmdPipelineBarrier vkCreateFence vkDestroyFence vkQueueSubmit vkWaitForFences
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
""".split()
PRIMITIVES = {
    "void": "void", "char": "byte", "uint8_t": "byte", "int8_t": "sbyte",
    "uint16_t": "ushort", "int16_t": "short", "uint32_t": "uint", "int32_t": "int",
    "uint64_t": "ulong", "int64_t": "long", "float": "float", "double": "double", "size_t": "nuint"
}
FIXED_TYPES = set(PRIMITIVES.values()) - {"void", "nuint"}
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
            elif cat == "struct" and name in selected:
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
        c.append(f'    printf("{name} size %zu\\n", sizeof({name}));')
        for member in t.findall("member"):
            if not api_supported(member):
                continue
            mapped, field, length = declarator(member)
            c.append(f'    printf("{name}.{field} offset %zu\\n", offsetof({name}, {field}));')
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
        output += arrays + ["[StructLayout(LayoutKind.Sequential)]", f"internal unsafe struct {name}", "{"] + lines + ["}", ""]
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
