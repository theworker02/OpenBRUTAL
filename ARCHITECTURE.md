# Architecture

## Design principles

1. Explicit ownership, bounded resource use, and checked arithmetic.
2. A small independently usable core; opt in to higher-level services.
3. Capability-oriented native interop, not global pointers.
4. Correctness and reproducibility before benchmark-driven optimization.
5. Public design reviews and tests before compatibility promises.

```mermaid
flowchart TB
  Game[Game / engine / tools] --> ECS
  Game --> Graphics
  Game --> Concurrency
  Game --> Mathematics
  Graphics --> Core
  ECS --> Core
  Concurrency --> Core
  Collections --> Memory --> Core
  Game --> Vulkan --> Interop --> Core
  Vulkan --> Graphics
  Game --> Collections
```

## Ownership and thread model

The native buffer is a disposable owner. Spans are scoped borrows without runtime lifetime enforcement. Arena allocation is linear time in cleared bytes, amortized constant time in metadata. Pool handles carry an owner, a slot, and a generation; a generation is retired rather than wrapped. The arena, pool, vector, ring queue and ECS are single-threaded unless the caller supplies synchronization. Opt-in GuardedNativeBuffer provides canary checks and an allocation ledger without changing baseline allocator performance. Job graph execution is bounded and thread-safe only if job bodies follow their own data-access contracts. The scheduler queues ready jobs as their prerequisite counters reach zero, with a bounded worker count. It keeps the original wave executor as a baseline; it does not implement work stealing.

## Graphics

Render graph compilation is backend independent. Imported resources have no writer in the graph; each non-imported version has exactly one producer. Read/write feedback requires explicit versions. The compiler produces a stable topological order and logical lifetime intervals. The typed synchronization planner emits conservative logical stage/access scopes and image-layout transitions. The backend translates its supported non-presentation scopes into Vulkan 1.0 masks and uses the transfer-to-host translation in native commands. Full resource-handle execution, subresource tracking, allocation and aliasing are future work.

The Vulkan module uses the pinned Khronos registry to generate 63 core and WSI structures/unions and 70 commands with C layout fixtures. It supports real offscreen rasterization and per-pixel readback, plus an optional GLFW surface and FIFO swapchain path. The reference WSI backend creates a scoped device and swapchain per frame and drains queues before destroying resources; a persistent frame context is intentionally deferred. The serial-based deferred disposal queue is available to future persistent GPU resource owners; it is not yet a device fence manager.

## Data layout

Native collections use contiguous backing storage. The sparse ECS remains the baseline. The experimental fixed two-component ChunkWorld uses dense structure-of-arrays chunks, generation-checked entity IDs, swap-removal, and scoped span visitors. Generalized archetype migration is not yet implemented. Mathematics relies on System.Numerics rather than claiming bespoke SIMD kernels.

## Cross-platform policy

Windows and Linux x64 are the first CI targets. Additional architectures require layout/ABI checks. Loader availability is an optional capability, not a guarantee of suitable GPU support.
