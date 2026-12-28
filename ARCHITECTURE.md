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
  Game --> Collections
```

## Ownership and thread model

The native buffer is a disposable owner. Spans are scoped borrows without runtime lifetime enforcement. Arena allocation is linear time in cleared bytes, amortized constant time in metadata. Pool handles carry an owner, a slot, and a generation; a generation is retired rather than wrapped. The arena, pool, vector, ring queue and ECS are single-threaded unless the caller supplies synchronization. Job graph execution is bounded and thread-safe only if job bodies follow their own data-access contracts. The scheduler currently uses wave barriers; it does not implement work stealing.

## Graphics

Render graph compilation is backend independent. Imported resources have no writer in the graph; each non-imported version has exactly one producer. Read/write feedback requires explicit versions. The compiler produces a stable topological order and logical lifetime intervals. It does not infer access masks, pipeline stages, image layouts, resource aliasing, or physical GPU allocation.

The Vulkan module currently exposes a deliberately narrow ABI boundary: dynamic loader initialization, instance version, instance creation, physical device count, and teardown. Native handles do not escape. The renderer will be developed via public specifications and tests.

## Data layout

Native collections use contiguous backing storage. ECS uses dense managed lists and a sparse dictionary, trading memory predictability for simplicity at alpha. A future archetype implementation must be benchmarked against this baseline. Mathematics relies on System.Numerics rather than claiming bespoke SIMD kernels.

## Cross-platform policy

Windows and Linux x64 are the first CI targets. Additional architectures require layout/ABI checks. Loader availability is an optional capability, not a guarantee of suitable GPU support.
