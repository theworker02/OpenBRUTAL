# Vulkan ABI generator

The generator consumes the public Vulkan API registry, not BRUTAL source. The pinned input is KhronosGroup/Vulkan-Headers tag [vulkan-sdk-1.4.309.0](https://github.com/KhronosGroup/Vulkan-Headers/tree/vulkan-sdk-1.4.309.0/registry), registry/vk.xml. SHA-256: 1adbeb17c00be04771aac41bbb33850ff83c3503b42dcb2a25a96b4fd79c7e07. The registry is Apache-2.0 OR MIT, copyright Khronos; see NOTICE.

## Regenerate / verify

From repository root:

```sh
python3 tools/vulkan/generate.py /path/to/Vulkan-Headers/registry/vk.xml
python3 tools/vulkan/generate.py --verify /path/to/Vulkan-Headers/registry/vk.xml
```

No registry download is required to build; generated C# and C fixtures are checked in. The intentionally narrow allowlist generates 102 core/KHR structs and unions, 102 delegates and 190 constants. Primitive aliases, handles, pointer nesting and fixed arrays and overlapping union fields are represented using C# unmanaged types; unneeded pointed-to structs are opaque void pointers. Unsupported by-value types and multi-dimensional arrays fail generation.

## Native layout verification

Compile against the same pinned Vulkan-Headers include directory:

```sh
gcc -I/path/to/Vulkan-Headers/include tools/vulkan/abi-layout.c -o /tmp/vulkan-layout
/tmp/vulkan-layout > /tmp/vulkan-abi.txt
OPENBRUTAL_VULKAN_ABI_FIXTURE=/tmp/vulkan-abi.txt dotnet run --project tests/OpenBrutal.Tests -c Release
```

The committed Linux x64 baseline contains 717 native sizes and offsets. CI generates the extended 853-check fixture including ray-query types from the pinned headers. Tests compare C# marshaling layouts field-by-field. The same C fixture can be compiled on Windows with clang or MSVC and provided via the environment variable. Windows CI additionally compiles a native x64 fixture with Clang and runs the same comparisons; ARM64 verification is still outstanding.

## Software Vulkan

Install a compatible Vulkan loader and Mesa Lavapipe (e.g. mesa-vulkan-drivers in Linux distro repositories). Set VK_DRIVER_FILES to the Lavapipe ICD JSON, then OPENBRUTAL_REQUIRE_VULKAN=1 to turn missing/unavailable Vulkan into failure. The transfer test records a command to fill a buffer, inserts a transfer-to-host memory barrier, submits a fence, maps host-visible coherent memory, and compares every word. The graphics test also draws and verifies every pixel of an offscreen triangle; the optional WSI tests exercise the reference triangle path and twelve persistent native frames including swapchain rebuilding on a desktop/Xvfb. The persistent offscreen test checks indexed meshes, texture sampling, depth, lighting and frame tickets. See the rendering specifications.


## Original shaders

The committed SPIR-V words are generated from the GLSL sources and shared ray functions with glslang 16.6.0. Use `--mesh-only` to limit generation or verification to the mesh, camera and resolve shaders.

```sh
python3 tools/vulkan/compile-shaders.py --compiler glslangValidator
# Using the identical compiler version:
python3 tools/vulkan/compile-shaders.py --compiler glslangValidator --verify
# Validate the exact embedded words independently:
python3 tools/vulkan/validate-shaders.py
```

Runtime compilation and shader compiler deployment are not required. Different compiler versions may produce different valid words; review regenerated shader bytes and verify the native pixel tests. The validator checks seven portable modules against Vulkan 1.0 and the mesh fragment and camera compute variants compiled with `HARDWARE=1` against Vulkan 1.2.
