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

## 0.1.0-alpha.2 — hardening and ABI (contribution-ready)
- [ ] **MEM-01**: guarded allocation diagnostics, allocation counters, sanitizer/Valgrind experiments and lifetime misuse analysis. Accept: reproducible leak checks and documented overhead.
- [ ] **MEM-02**: compare slab and free-list strategies under fragmentation; deterministic workload and peak resident bytes.
- [ ] **ABI-01**: generate platform-specific Vulkan bindings from pinned Khronos registry XML. Accept: layout/size/offset assertions against compiled C on Windows/Linux.
- [ ] **COL-01**: hash-map adversarial and allocation-failure testing, alternate probing strategy comparison.
- [ ] **JOB-01**: eliminate wave barriers using dependency counters and a bounded ready queue. Accept: cancellation, failure, no oversubscription, dependency race stress tests.
- [ ] **TEST-01**: formal ABI and memory tests for ARM64, CI test output and fuzzing.

## 0.2.0 — graphics and platform
- [ ] Native window API adapter and event/input abstraction.
- [ ] Physical-device and queue selection, device/swapchain ownership, command pools, synchronization and validation-layer-enabled triangle sample.
- [ ] Rendering graph barriers, resource versions, GPU resource lifetime deferred deletion and screenshot-based integration tests.
- [ ] Headless Vulkan CI via software driver; GPU integration tests on real devices.

## 0.3.0 — data-oriented engine services
- [ ] ECS archetypes and chunk storage; query filters, structural change buffer and deterministic iteration option.
- [ ] SIMD math kernels with scalar reference and ULP/error analysis.
- [ ] Asset import pipeline, versioned serialization, content hashing and incremental rebuild.
- [ ] Optional physics integration through a stable, documented ABI.

## 0.4+ — extensibility
- [ ] Networking transport and replication, scripting, audio, diagnostics, plugin lifecycle.
- [ ] Editor built as an optional consumer of public APIs, not a prerequisite.
- [ ] Package distribution with API baseline, signing, SBOM, reproducible versioning and naming/licensing review.
- [ ] Independent compatibility test suite for selected public BRUTAL behaviors.

Priority order: correctness and ownership → scheduling → native bindings → renderer → integration. Performance claims require published workloads and hardware/runtime details.
