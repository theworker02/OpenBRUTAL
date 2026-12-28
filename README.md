# OpenBRUTAL

**An independent, research-driven C# foundation for games and custom engines.**

OpenBRUTAL explores low-level native interoperability, explicit memory ownership, data-oriented computation and modular engine services. It is inspired by [Ahwoo's BRUTAL framework](https://github.com/ahwootech/BRUTAL), but is not a fork, an official project, or a drop-in replacement. This repository contains original implementations; no upstream BRUTAL source, assets, or packages are included.

> **Status: experimental alpha.** Public APIs may change. Native memory APIs require careful lifetime management. Do not use this build in production without auditing it.

## What works now

| Module | Implementation |
|---|---|
| Core | Checked alignment, bounded fixed-step timekeeping |
| Memory | Aligned native buffers, fixed-capacity bump arena, generation-checked slab pool |
| Collections | Growable unmanaged vector, fixed-capacity FIFO ring queue, open-addressed hash map |
| Interop | Dynamic native library loading, symbol resolution and scoped native calls |
| Mathematics | SRT transforms, quaternion rotation and axis-aligned bounding boxes/ray tests |
| Concurrency | Validated dependency DAG, bounded parallel execution, failure/cancellation propagation |
| ECS | Generational entities and typed sparse-set component storage |
| Graphics | CPU-side render graph validation, ordering and resource lifetime analysis |
| Vulkan | Loader detection, API version query, instance creation and physical-device enumeration |

The Vulkan sample does **not** render a triangle or open a window yet. The optional modular renderer, ABI compatibility layer, physics, audio, assets, scripting, networking and editor remain research milestones.

## Quick start

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
dotnet build OpenBrutal.sln -c Release
dotnet run --project tests/OpenBrutal.Tests -c Release --no-build
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build
dotnet run --project benchmarks/OpenBrutal.Benchmarks -c Release --no-build -- 100000
```

The solution contains no external NuGet package references. The test runner is a dependency-free executable (not `dotnet test`); it returns nonzero for failures. Vulkan integration is optional at runtime, and a missing loader/device is reported rather than treated as successful rendering.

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
- [Roadmap and acceptance criteria](ROADMAP.md)
- [Research agenda](docs/research/agenda.md)
- [Compatibility policy](COMPATIBILITY.md)
- [Contributing](CONTRIBUTING.md)
- [Governance](GOVERNANCE.md)
- [Security](SECURITY.md)
- [License](LICENSE)

OpenBRUTAL's independent source is released under Apache License 2.0. References to BRUTAL are descriptive and do not imply affiliation or endorsement.
