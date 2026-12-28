# Research agenda

## Scope and provenance

The upstream BRUTAL [public README](https://github.com/ahwootech/BRUTAL) and [project website](https://ahwoo.com/brutal) establish the inspiration: low-level C# engine-building components and native graphics APIs. Its custom attribution license is distinct from Apache-2.0; upstream implementation code was not used. The first architecture is an original design using platform contracts and standard algorithms.

## Research questions and proposed experiments

| Area | Question | Reproducible experiment |
|---|---|---|
| Allocators | How much allocation overhead and fragmentation can be removed? | Compare bump, slab, managed baseline under deterministic size/lifetime traces; measure throughput, peak bytes, fragmentation, failure rate. |
| Jobs | When do wave barriers dominate runtime? | DAGs with chain, fanout/fanin and skewed cost; compare retained wave baseline against implemented ready-queue and future work-stealing designs across core counts. |
| ECS | When do archetype chunks outperform sparse-set storage? | Entity churn and multi-component scans at 10k/100k/1M entities; report time, memory and query selectivity. |
| Graphics | How can resource versions map to valid Vulkan synchronization and aliasing? | Generate synthetic pass graphs with read/write/layout combinations, check barriers against validation-layer output. |
| Interop | Can code generation make ABI verification systematic? | Compile C layout fixtures; verify struct sizes/offsets and calling conventions for each runtime/OS target. |
| Numerics | Which vectorized kernels improve throughput without unacceptable error? | Compare scalar and vectorized operations against reference values, record ULP bounds and CPU features. |

## Primary references reviewed for initial implementation

- Microsoft, [NativeMemory API](https://learn.microsoft.com/en-us/dotnet/api/system.runtime.interopservices.nativememory?view=net-10.0) — aligned allocation/free and clearing primitives.
- Khronos, [Vulkan Specification, instances](https://registry.khronos.org/vulkan/specs/latest/html/vkspec.html#initialization-instances) — version query, instance creation and ownership.
- Ahwoo, [BRUTAL repository](https://github.com/ahwootech/BRUTAL) — public scope, SDK and license summary only.

## Further reading candidates (review pending)
- Blumofe and Leiserson, Scheduling Multithreaded Computations by Work Stealing (1999).
- Wilson et al., Dynamic Storage Allocation: A Survey and Critical Review (1995).
- Khronos Vulkan XML registry and Vulkan Loader documentation.
- .NET runtime memory model, SIMD intrinsics and NativeLibrary API documentation.

## Benchmark policy
Run Release builds, warm up, report all environment metadata and outcome checksums, use repeats, avoid comparing incomparable workloads, and preserve raw data. Record the exact commit and dependencies; publish regressions as well as improvements. The initial harness measures managed allocation counters, not total native memory. It is exploratory, not a claim of superiority over BRUTAL.

## Alpha.2 evidence

The generated Vulkan subset is pinned to Khronos Vulkan-Headers vulkan-sdk-1.4.309.0. Linux x64 C/managed ABI layouts and software-driver buffer submission were verified; see [validation](../VALIDATION.md). The scheduler benchmark now compares dependency-ready scheduling to the wave baseline on a controlled skewed DAG. These early results are not production-scale or BRUTAL comparisons.
