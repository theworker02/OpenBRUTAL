# OpenBRUTAL

**An independent, research-driven C# foundation for games and custom engines.**

OpenBRUTAL explores low-level native interoperability, explicit memory ownership, data-oriented computation and modular engine services. It is inspired by [Ahwoo's BRUTAL framework](https://github.com/ahwootech/BRUTAL), but is not a fork, an official project, or a drop-in replacement. This repository contains original implementations; no upstream BRUTAL source, assets, or packages are included.

> **Status: experimental alpha (0.1.0-alpha.4).** Public APIs may change. Native memory APIs require careful lifetime management. Do not use this build in production without auditing it.

## What works now

| Module | Implementation |
|---|---|
| Core | Checked alignment, bounded fixed-step timekeeping |
| Memory | Aligned native buffers, fixed-capacity bump arena, generation-checked slab pool, opt-in guarded allocations and live/peak/reserved-byte accounting |
| Collections | Growable unmanaged vector, fixed-capacity FIFO ring queue, open-addressed hash map |
| Interop | Dynamic native library loading, symbol resolution and scoped native calls |
| Mathematics | SRT transforms, quaternion rotation and axis-aligned bounding boxes/ray tests |
| Concurrency | Validated dependency DAG, dependency-driven ready queue, bounded workers, failure/cancellation propagation; wave baseline |
| ECS | Generational entities, sparse sets, fixed SoA chunks and generalized archetype migration |
| Graphics | Versioned graph validation, typed synchronization, deferred destruction, immutable mesh/texture data, OBJ and PNG import |
| Vulkan | Generated ABI, persistent indexed 3D renderer, sampled textures, directional lighting, depth, frame tickets, GPU timestamps and GLFW presentation |

The Vulkan backend runs a real Vulkan 1.0 graphics pipeline using original GLSL compiled to SPIR-V. In addition to the scoped triangle reference, a persistent scene renderer retains the device, pipeline, geometry, texture descriptors and frame resources across submissions. It supports indexed 3D meshes, per-draw transforms, depth testing, sampled RGBA textures, directional diffuse lighting, fence-backed frame tickets, optional GPU timestamps and an optional GLFW FIFO swapchain. Linux software Vulkan and synchronization validation exercise both rendering paths. This is an experimental renderer, not a full engine or a compatibility implementation of BRUTAL.

## Quick start

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
dotnet build OpenBrutal.sln -c Release
dotnet run --project tests/OpenBrutal.Tests -c Release --no-build
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build
dotnet run --project benchmarks/OpenBrutal.Benchmarks -c Release --no-build -- 100000
# Isolate the two-component ECS comparison at one million entities
dotnet run --project benchmarks/OpenBrutal.Benchmarks -c Release --no-build -- 1000000 --ecs-only
```

The solution contains no external NuGet package references. The test runner is a dependency-free executable (not `dotnet test`); it returns nonzero for failures. Vulkan integration is optional by default, and a missing loader/device is reported rather than treated as successful rendering. Set `OPENBRUTAL_REQUIRE_VULKAN=1` to require successful native transfer and graphics readback on a configured Vulkan driver.

### Render a triangle

```sh
# Headless render and write a verified PPM screenshot
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --triangle-output triangle.ppm

# Optional desktop demo; requires GLFW 3 and a Vulkan loader/driver
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --present
```

The desktop demo polls the window, recreates the scoped renderer after resize and exits on Escape or close. On Linux install `libglfw3` and a Vulkan ICD; on Windows provide a trusted `glfw3.dll` available to the process. GLFW and driver binaries are not bundled. Set `OPENBRUTAL_REQUIRE_WSI=1` to require the opt-in native window test on a desktop or Xvfb. For strict validation, see [Vulkan rendering specification](docs/specifications/vulkan-rendering.md).

### Render a textured 3D scene

```sh
# Render rotating textured cubes and a ground plane; write a verified image
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --scene-output scene.ppm

# Persistent interactive desktop scene (Escape to close)
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --scene
```

The renderer accepts immutable mesh and texture collections at initialization, including triangulated OBJ and supported RGB/RGBA PNG files. For example:

```csharp
using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan;

var status = VulkanRuntime.SceneRenderer.TryCreate(640, 480,
    [MeshData.Cube()], [TextureData.Checker(128, 16)],
    out var renderer, out var error);
if (renderer is null)
    throw new InvalidOperationException(error ?? status.ToString());

using (renderer)
{
    var camera = SceneCamera.Perspective(new(2, 2, 3), Vector3.Zero,
        MathF.PI / 3, 640f / 480);
    var frame = new SceneFrame(camera, Vector3.Normalize(new(1, 2, 3)),
        .15f, new MeshDraw[] { new(0, 0, Matrix4x4.Identity) });
    var image = renderer.Render(frame);
    using var output = File.Create("cube.ppm");
    image.WritePpm(output);
}
```

For asynchronous offscreen rendering, submit up to the configured frame-slot count and collect their tickets. Desktop rendering retains the device when rebuilding a resized swapchain. See the [persistent renderer contract](docs/specifications/persistent-renderer.md) for supported features, synchronization and limitations.

### Explicit lifetimes

```csharp
using OpenBrutal.Memory;
using OpenBrutal.Collections;
using OpenBrutal.Concurrency;

using var arena = new NativeArena(4096);
var numbers = arena.Allocate<int>(64);
numbers.Fill(7);

using var queue = new NativeRingQueue<int>(16);
queue.TryEnqueue(numbers[0]);
queue.TryDequeue(out int value);

var graph = new JobGraph([
    new Job("prepare", _ => ValueTask.CompletedTask),
    new Job("simulate", _ => ValueTask.CompletedTask, "prepare")
]);
await graph.RunAsync(maxConcurrency: 4);
```

Never retain an arena or buffer span beyond its owner's lifetime, reset or growth; do not share mutation across threads without synchronization. See [memory contract](docs/specifications/memory.md).

## Development

- [Architecture](ARCHITECTURE.md)
- [Current validation evidence](docs/VALIDATION.md)
- [Reproducible Vulkan binding generation and ABI checks](tools/vulkan/README.md)
- [Roadmap and acceptance criteria](ROADMAP.md)
- [Research agenda](docs/research/agenda.md)
- [Compatibility policy](COMPATIBILITY.md)
- [Contributing](CONTRIBUTING.md)
- [Governance](GOVERNANCE.md)
- [Security](SECURITY.md)
- [License](LICENSE)

OpenBRUTAL's independent source is released under Apache License 2.0. References to BRUTAL are descriptive and do not imply affiliation or endorsement.
