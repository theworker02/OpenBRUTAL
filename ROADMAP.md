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

## 0.1.0-alpha.4 — persistent 3D rendering and generalized archetypes
- [x] Persistent Vulkan device, pipeline, geometry, textures, descriptors, frame slots and optional GLFW surface/swapchain.
- [x] Indexed triangle meshes, camera and model transforms, inverse-transpose normals, RGBA texture sampling, depth testing and directional diffuse lighting.
- [x] Fence-backed offscreen frame tickets, per-image presentation semaphores, resize rebuilding, GPU timestamp queries, verified rendered pixels.
- [x] Packed geometry buffer and compatible optimal-tiling texture image memory blocks.
- [x] Bounded triangulated OBJ and RGB/RGBA PNG import, original mesh shaders, expanded 713-value ABI fixture.
- [x] Generalized SoA archetype storage, component migration and scoped typed queries, randomized model test.
- [x] Strict 3D screenshot artifact and validation-layer CI configuration.

## Integrated features
- [x] Numeric scripting library, command-line runner and examples for health and camera distance.
- [x] Strict UTF-8 native strings, culture-aware messages and filtered log events.
- [x] COL-01 collision churn and allocation-failure recovery during compaction and growth.
- [x] Add comparisons and lazy conditional expressions. Test that an unused branch cannot trigger arithmetic errors.
- [x] Benchmark repeated script evaluation and document allocations per run.
- [x] Integrate scripted ECS updates, sphere contacts, PCM export, frame timings and UDP loopback.
- [x] Read selected GLB primitives, compact meshes and add CPU overlay controls.
- [x] Add scoped blocks, early return, constants, short-circuit logic, bounded loops and script validation.
- [x] Apply scripted rules using filtered ECS queries and deferred structural changes.
- [x] Load JSON localization resources and write JSON Lines logs.
- [x] Decode PCM WAV files and provide opt-in synchronous Windows output.
- [x] Add fixed-length numeric arrays, named host inputs and block functions.
- [x] Send framed OBS1 snapshots over TCP and export a verified route to CSV and PNG.
- [x] Draw bitmap text and diagnostic plots without a GPU.
- [x] Add range loops, break and continue, scientific literals and explicit host callbacks.
- [x] Rasterize scalable glyphs through optional FreeType 2 bindings and validate the ABI against native headers.
- [x] Cache FreeType pair adjustments and wrap and align multiline text.
- [x] Select paragraph widths with script array statistics and extremum indices.
- [ ] Add complex text shaping, bidirectional layout and fallback faces.
- [x] Add persistent script state, assertions and motion math with step rollback.
- [x] Integrate SDL2 multi-window software presentation and queued keyboard and mouse input.
- [ ] Expand the [coverage table](COMPATIBILITY.md) with per-module behavioral fixtures for remaining native integrations.

- [x] Add 2D rotating boxes, disk contacts, angular impulses and an offline collision replay.

## Next — hardening and ABI expansion
- [ ] **MEM-01**: guarded allocation diagnostics, allocation counters, sanitizer/Valgrind experiments and lifetime misuse analysis. Accept: reproducible leak checks and documented overhead.
- [ ] **MEM-02**: compare slab and free-list strategies under fragmentation; deterministic workload and peak resident bytes.
- [ ] **ABI-01 follow-up**: maintain compiled Windows/Linux x64 fixtures; verify ARM64 and extend the registry allowlist as new features require.
- [ ] **COL-01**: compare alternate probing strategies under identical collision workloads.
- [ ] Scheduler follow-up: allocation overhead, persistent worker pool, bounded queue/backpressure and work-stealing experiments.
- [ ] **TEST-01**: formal ABI and memory tests for ARM64, CI test output and fuzzing.

## 0.2.0 — graphics and platform
- [ ] Extend SDL2 and GLFW support with per-display scaling, controller events and text input.
- [ ] Separate graphics/present queue families, present-fence retirement via swapchain maintenance, dynamic render extent and robust surface-loss recovery.
- [ ] Execute graph barriers against real resource handles/subresources; integrate deferred disposal with frame fences, dynamic asset lifetime, staging allocator and dedicated allocation support.
- [x] Build alpha-weighted mipmaps and sample them with the persistent Vulkan renderer.
- [x] Generate terrain textures with scripted value noise, thresholds and interpolation.
- [x] Read and write sRGB PNG tags, filter in linear light and decode tagged textures in Vulkan.
- [x] Add hexadecimal literals, RGBA operations and a full-color texture host.
- [x] Add Vulkan bilinear and trilinear texture sampling with fractional mip tests.
- [x] Add a CPU lighting reference for sphere materials, colored lights, approximate soft shadows, reflections and bloom.
- [x] Trace camera rays and accumulate unfiltered radiance with motion rejection and edge-aware denoising in Afterglow.
- [x] Add hardware ray queries, stochastic secondary paths and live fixed-step UDP simulation in Photon.
- [x] Add Radiance playback with per-frame BVH refits, diffuse indirect light and a reusable readback buffer.
- [x] Replace fixed triangle arrays with a frame-local BVH and trace multiple bounces and sampled shadows in Eclipse.
- [x] Trace indexed triangles, switch panorama maps and drive mesh visibility from replicated planar motion.
- [x] Add Vulkan point lights, per-draw materials, proxy shadows and reflections with frame-local buffers.
- [x] Drive a spring target from script and transfer fixed-point poses in selective UDP windows.
- [ ] Add Windows WSI integration tests, triangle shadow maps and environment texture sampling.

## 0.3.0 — data-oriented engine services
- [x] Visit filtered components in slot order and stage parallel transforms with cancellation.
- [x] Add array iteration, indexed iteration and search expressions to the language.
- [x] Schedule multiple ECS systems from declared component dependencies and benchmark staging costs.
- [ ] Extend system inputs beyond two component types and investigate staging buffer reuse.
- [ ] SIMD math kernels with scalar reference and ULP/error analysis.
- [x] Serialize indexed meshes in OBM v1 with a content digest and load them for Vulkan rendering.
- [x] Generate height fields using script functions with optional parameters and named arguments.
- [x] Save complete texture mip chains in OBT v1 and reuse verified script builds by content key.
- [x] Generate fixed-size arrays and sample numeric curves, periodic waves and color gradients.
- [ ] Extend asset handling with full glTF, material metadata and incremental builds across asset dependencies.
- [x] Constrain rotating local anchors with 2D distance joints and measure drift in a scripted pendulum.
- [x] Select numeric cases with match expressions and report labeled values and assertion messages.
- [x] Sweep dynamic disks against fixed boxes and circles with impact history and a ricochet sample.
- [x] Add script helpers for angle conversion, rotation, vector products and point distance.
- [x] Sweep disks against translating kinematic boxes and circles.
- [x] Resolve continuous dynamic disk pairs at shared collision times.
- [ ] Extend continuous detection to rotating obstacles and dynamic boxes. Add sleeping to the 2D solver.
- [ ] Optional physics integration through a stable, documented ABI.

## 0.4+ — extensibility
- [x] Track 64-tick UDP receipt windows and verify a restored script over loopback.
- [x] Save and restore script state, tick counters and repeatable simulation samples.
- [x] Add post-test loops and chained conditional branches.
- [x] Capture script line breakpoints, scoped variables and runtime call stacks with an offline inspector.
- [x] Support multiple breakpoints, statement capture and tick navigation in recorded sessions.
- [x] Add bounded array predicates and folds, a stable native priority queue and scripted grid routing.
- [ ] Add live debugger controls for pausing, resuming and stepping over calls.
- [x] Confirm UDP updates with bounded retries and interpolate received poses by ID.
- [x] Send UDP snapshots in bounded windows with selective retries and late arrival delivery.
- [ ] Network reconnection and congestion control, streaming audio devices, remote diagnostics and plugin lifecycle.
- [ ] Editor built as an optional consumer of public APIs, not a prerequisite.
- [ ] Package distribution with API baseline, signing, SBOM, reproducible versioning and naming/licensing review.
- [ ] Independent compatibility test suite for selected public BRUTAL behaviors.

Priority order: correctness and ownership → scheduling → native bindings → renderer → integration. Performance claims require published workloads and hardware/runtime details.
