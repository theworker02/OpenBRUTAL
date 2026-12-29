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
  Game --> Scripting
  Game --> Text --> Interop
  Game --> Platform --> Interop
  Game --> Physics
  Game --> Audio
  Game --> Networking
  Game --> Diagnostics
```

## Runtime composition

The [simulation demo](samples/OpenBrutal.Playground/ImpactDemo.cs) maps contact impulses to script inputs and writes resulting health into an ECS column. Its host mixes audio, samples timings and sends the final position. Each service can run independently. See [runtime contracts](docs/runtime.md) for ownership, numerical limits and transport details.

## Continuous disk motion

The optional 2D sweep stage runs before discrete broad-phase sorting. A swept bounding rectangle rejects distant obstacles. For a fixed box, the query transforms the disk path into local coordinates and checks bounded face strips and circular corner arcs. The nearest hit feeds the existing impulse solver. The next straight segment skips the convex obstacle just resolved to prevent duplicate zero-time impacts during sliding. A different impact makes that obstacle eligible again. See [runtime limits](docs/runtime.md#continuous-disk-motion).

## Distance constraints

Each 2D world owns its joints. The solver rotates local anchors into world space once for the velocity passes and reuses the contact solver's effective mass calculation. Equal and opposite impulses cancel relative velocity along the rod. After contact correction, each position pass recomputes the anchor geometry because neighboring links can move a shared body. The solver caps each angular correction at 0.2 radians.

## Scripting and host services

OpenBrutal.Scripting depends only on .NET. Graphics and scripting compile the same internal sRGB conversion source from `src/Shared/Srgb.cs` to keep color calculations consistent. Parsing resolves declarations in source order and produces reusable expression delegates. Script calls bind positional and named arguments to parameter slots at parse time. The evaluator copies literal defaults into optional slots and evaluates supplied expressions in source order. The opt-in debug parser wraps executable statements with source locations. Only sites on the selected line retain binding metadata. Each run owns its variables, function frames and call budget. Arrays occupy contiguous slots and block functions can mutate only their local slots. The host supplies positional or named numeric inputs and receives a single number. Scripts can call only built-ins, declared script functions and host callbacks explicitly supplied at parse time. The host owns callback lifetime and thread safety. The Playground handles file loading and diagnostics.

Core provides immutable message catalogs, synchronous event sinks and strict conversion of caller-owned UTF-8 buffers. Hosts choose the culture, logging destination and synchronization policy.

## Simulation and window ownership

A script session retains explicitly declared state between steps and commits only after a successful return. OpenBrutal.Platform provides optional SDL2 video, software rendering and event polling. A single main-thread owner routes the global event queue to multiple windows by ID. The steering host combines the two libraries while the preview uses the same simulation without native window creation.

## Scalable text

OpenBrutal.Text depends on Interop. It loads FreeType only when rasterization is requested. The face and library exist for one load operation. Returned glyph masks are managed and immutable, so later measurement and drawing need no native state. The sample supplies a glyph width callback to a script and passes the completed RGBA surface to Graphics for PNG export.

## Snapshot transport and plots

The optional OBA1 receipt tracks a sliding window of 64 UDP ticks. The OBC1 checkpoint persists script state independently of transport lifetime. Networking uses the OBS1 pose codec for UDP datagrams and length-prefixed stream frames. The stream wrapper leaves connection ownership to its caller. The route example evaluates a script for each tick, verifies the received positions, then draws the measured heights with the CPU plot and bitmap text routines. The graphics library remains independent of networking and scripting.

## Ownership and thread model

The native buffer is a disposable owner. Spans are scoped borrows without runtime lifetime enforcement. Arena allocation is linear time in cleared bytes, amortized constant time in metadata. Pool handles carry an owner, a slot, and a generation; a generation is retired rather than wrapped. The arena, pool, vector, ring queue and ECS are single-threaded unless the caller supplies synchronization. Opt-in GuardedNativeBuffer provides canary checks and an allocation ledger without changing baseline allocator performance. Job graph execution is bounded and thread-safe only if job bodies follow their own data-access contracts. The scheduler queues ready jobs as their prerequisite counters reach zero, with a bounded worker count. It keeps the original wave executor as a baseline; it does not implement work stealing.

## Graphics

Render graph compilation is backend independent. Imported resources have no writer in the graph; each non-imported version has exactly one producer. Read/write feedback requires explicit versions. The compiler produces a stable topological order and logical lifetime intervals. The typed synchronization planner emits conservative logical stage/access scopes and image-layout transitions. The backend translates its supported non-presentation scopes into Vulkan 1.0 masks and uses the transfer-to-host translation in native commands. Full resource-handle execution, subresource tracking, allocation and aliasing are future work.

The Vulkan module uses the pinned Khronos registry to generate 78 core and WSI structures/unions, 92 commands and 146 constants with C layout fixtures. The legacy triangle path remains a scoped reference. The persistent SceneRenderer owns a device, graphics pipeline, packed vertex/index buffer, sampled images, compatible texture memory allocation blocks and descriptor sets. Each frame slot has its own command pool, fence, color/depth attachments, readback buffer and optional timestamps. Offscreen tickets impose backpressure and prevent stale or foreign collection. The optional GLFW path retains these resources across frames and rebuilds only swapchain-dependent resources on resize. See the [persistent renderer contract](docs/specifications/persistent-renderer.md) for synchronization and limits. The serial-based disposal queue is still a separate abstraction rather than a unified device resource manager.

## Data layout

Native collections use contiguous backing storage. The sparse ECS remains the baseline. The experimental fixed two-component ChunkWorld uses dense structure-of-arrays chunks, generation-checked entity IDs, swap-removal, and scoped span visitors. ArchetypeWorld adds generalized component-set archetypes with typed SoA chunks, migration preserving other components, generational handles and scoped single/two-component visitors. Immutable filters select archetypes before visiting chunks. World-owned command buffers queue changes during visits and validate entity generations before playback. Ordered visits follow live entity slots across chunks. Parallel transforms stage one result per matching slot and commit after every worker finishes. See [iteration and updates](docs/runtime.md#ordered-visits-and-parallel-updates) for concurrency limits. Mathematics relies on System.Numerics rather than claiming bespoke SIMD kernels.

## Cross-platform policy

Windows and Linux x64 are the first CI targets. Additional architectures require layout/ABI checks. Loader availability is an optional capability, not a guarantee of suitable GPU support.
