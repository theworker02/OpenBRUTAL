# Development roadmap

Milestones are targets, not release promises. Proposed changes require benchmarks, correctness tests and an ADR when they introduce new architectural dependencies.

## 0.1.0-alpha.1 — implemented foundation

- [x] Native buffers, arena and slab pool
- [x] Vector, ring queue and native hash map
- [x] Native module lifetime management
- [x] Math/geometry baseline, fixed-step clock
- [x] DAG scheduler, generation-aware ECS, render graph
- [x] Vulkan loader and instance enumeration
- [x] Build, test, benchmark and sample projects
- [x] Windows/Linux CI configuration

## 0.1.0-alpha.2 — generated ABI, ready scheduler and headless Vulkan
- [x] **JOB-01**: dependency counters and ready queue with bounded worker concurrency; seeded DAG, cancellation and failure tests; wave benchmark baseline.
- [x] **ABI-01 (first slice)**: 24 structs and 34 commands generated from a pinned Khronos registry, reproducibility check and 300 native C layout comparisons on Linux x64.
- [x] Headless device/queue discovery, command pool, memory, fence and verified buffer transfer via Mesa software Vulkan.
- [x] **GFX-02 (planning slice)**: typed resource uses, logical hazard and layout planning; tests.
- [x] Strict Linux software-Vulkan and generated ABI CI job configured. Hosted Linux, Windows and strict Vulkan CI passed.

## 0.1.0-alpha.3 — graphics, diagnostics and data-oriented foundations
- [x] Native Vulkan graphics pipeline: shader modules, render pass, image allocation/view, framebuffer, dispatch, copy and verified screenshot.
- [x] Native GLFW window, polling/key state, surface, FIFO swapchain, graphics/present queue selection, acquire/draw/present synchronization and resize/minimize status.
- [x] Generated ABI expansion: 63 structs, 70 commands, 605 native layout comparisons on x64.
- [x] First MEM-01 slice: guarded allocation canaries, allocation ledger, live/peak/reserved metrics, corruption detection and benchmark.
- [x] First GFX-02 native slice: Vulkan 1.0 barrier-mask translation used in transfer/readback, serial-based deferred disposal queue.
- [x] ECS chunk-storage experiment and comparative sparse/chunk workload.
- [x] Strict validation-layer, SPIR-V, Xvfb presentation and screenshot artifact CI configuration.

## Next — hardening and ABI expansion
- [ ] **MEM-01**: guarded allocation diagnostics, allocation counters, sanitizer/Valgrind experiments and lifetime misuse analysis. Accept: reproducible leak checks and documented overhead.
- [ ] **MEM-02**: compare slab and free-list strategies under fragmentation; deterministic workload and peak resident bytes.
- [ ] **ABI-01 follow-up**: verify compiled C fixtures on Windows and ARM64; add descriptors, vertex inputs and dynamic pipeline state.
- [ ] **COL-01**: hash-map adversarial and allocation-failure testing, alternate probing strategy comparison.
- [ ] Scheduler follow-up: allocation overhead, persistent worker pool, bounded queue/backpressure and work-stealing experiments.
- [ ] **TEST-01**: formal ABI and memory tests for ARM64, CI test output and fuzzing.

## 0.2.0 — graphics and platform
- [ ] Expand the GLFW adapter into a reusable platform abstraction (mouse, resize, event queue, multiple windows).
- [ ] Persistent device/surface/swapchain and frames in flight, resize-safe recreation, separate graphics/present families, indexed meshes, texture and descriptor support.
- [ ] Execute graph barriers against real resource handles/subresources; integrate deferred disposal with frame fences and test screenshots beyond the triangle.
- [ ] GPU integration tests on physical hardware/Windows WSI.

## 0.3.0 — data-oriented engine services
- [ ] Generalized multi-archetype ECS, component migration, query filters, structural change buffer and deterministic iteration option.
- [ ] SIMD math kernels with scalar reference and ULP/error analysis.
- [ ] Asset import pipeline, versioned serialization, content hashing and incremental rebuild.
- [ ] Optional physics integration through a stable, documented ABI.

## 0.4+ — extensibility
- [ ] Networking transport and replication, scripting, audio, diagnostics, plugin lifecycle.
- [ ] Editor built as an optional consumer of public APIs, not a prerequisite.
- [ ] Package distribution with API baseline, signing, SBOM, reproducible versioning and naming/licensing review.
- [ ] Independent compatibility test suite for selected public BRUTAL behaviors.

Priority order: correctness and ownership → scheduling → native bindings → renderer → integration. Performance claims require published workloads and hardware/runtime details.
