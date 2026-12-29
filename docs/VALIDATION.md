# Initial validation — 2026-12-28

Environment: Debian 13 x64, .NET SDK 10.0.405, runtime 10.0.16.

- Release build: succeeded, 0 warnings, 0 errors (12 projects).
- Dependency-free test suite: 39/39 cases passed (including seeded model-based tests, boundary and lifecycle cases, native C ABI, DAG cancellation/failure, ECS and render graph).
- Playground: generated 10 entities, extracted 10 entities, allocated 120 bytes, and compiled geometry → lighting → present.
- Vulkan loader: present; reported instance API version 1.4.309. Instance creation returned VK_ERROR_INCOMPATIBLE_DRIVER (-9). The integration probe reported this without rendering; GPU instance/device compatibility remains unverified.
- Benchmark: eight workloads, seven measured repetitions after two warmups, 100,000 elements (10,000 graph jobs). Raw exploratory data: [baseline JSON](../benchmarks/baselines/debian13-x64-net10.0.16.json).
- Windows/Linux GitHub Actions matrix configured. Windows execution and hosted workflow outcomes not yet verified at the time of local validation.

Native span lifetimes are manually enforced by callers. The project is not production-ready or BRUTAL-compatible. Benchmark times are environment-dependent and not comparative claims against upstream BRUTAL. The managed allocation counter does not include native allocations.

## Alpha.2 validation — 2026-12-28

Same Debian 13 x64 / SDK 10.0.405 / runtime 10.0.16 environment.

- Release build: all 12 projects, 0 warnings, 0 errors.
- 58/58 test cases passed with strict Vulkan enabled, up from 39. The optional-driver path also passed (native execution is explicitly skipped if no compatible driver is detected).
- The pinned Khronos C fixture compiled with GCC: 24 structure sizes and 276 member offsets (300 comparisons) matched managed layouts.
- Mesa Lavapipe from Debian mesa-vulkan-drivers 25.0.7-2+deb13u1 provided a real software Vulkan device: llvmpipe (LLVM 19.1.7, 256 bits), API 1.4.305. Loader 1.4.309, 18 instance extensions, 0 layers. Tests verified all 4096 words using a 0xA1B2C3D4 pattern and all 257 words with another pattern; sample verified 1024 words. The test submitted actual Vulkan commands and read back mapped coherent memory. No physical GPU, validation layers, surface, swapchain or triangle was verified.
- Ready-queue scheduling eliminates wave barriers; tests exercised a blocked unrelated job, fan-in, concurrent graph reuse, deterministic single worker, failure/cancellation and seeded DAG stress.
- Typed render graph compiled the sample geometry → lighting → present plan and emitted five logical barriers. No native graph execution is implied.
- [Alpha.2 benchmark data](../benchmarks/baselines/debian13-x64-net10.0.16-alpha2.json): 12 workloads, seven timed trials after two warmups. Independent 10k job medians: ready queue 6.783 ms vs waves 9.467 ms. Skewed 14-job DAG: ready queue 52.340 ms vs waves 78.432 ms. These are local exploratory comparisons of two executors, not performance guarantees or comparisons to BRUTAL.
- GitHub Actions: previous alpha.1 run failed during checkout before compiling. CI now requests full history with exact event-commit verification, and configures a strict software Vulkan job. Hosted alpha.2 outcome requires separate verification.

### SHA-256 checkout/build compatibility follow-up

Hosted alpha.2 checkout and exact event-SHA verification succeeded, resolving alpha.1's checkout failure. The SDK's GitHub SourceLink URL generator then rejected the 64-hex Git revision during compilation. The narrow build-target workaround disables SourceLink URL generation only for a detected SHA-256 revision; it does not disable compilation/tests or change Git checkout. In a fresh real local SHA-256 Git repository, .NET 10 built the Core project with no warnings/errors and the full 64-hex commit was retained in AssemblyInformationalVersion. SHA-1 builds retain normal SourceLink behavior. Hosted rerun is a separate result.

## Alpha.3 validation — 2026-12-28

Debian 13 x64, .NET SDK 10.0.405/runtime 10.0.16, Mesa 25.0.7 llvmpipe (LLVM 19.1.7), Vulkan loader 1.4.309 and Khronos validation layers 1.4.309.0.

- Release build: all 12 projects, zero warnings and zero errors.
- 70/70 tests passed with OPENBRUTAL_REQUIRE_VULKAN=1, OPENBRUTAL_REQUIRE_WSI=1 and validation layer enabled. Xvfb via authenticated loopback X11 transport (Unix sockets restricted in execution environment). Two Vulkan swapchain frames presented successfully; no validation error or VUID was reported, including with synchronization validation enabled.
- 63 generated Vulkan core/KHR structs and unions, 70 delegates, 112 constants; all 605 C size/offset checks matched. Registry generation verified byte-for-byte.
- Original vertex (277 words) and fragment (91 words) SPIR-V passed SPIRV-Tools validation targeting Vulkan 1.0, and regeneration with glslang 15.2.0 matched checked-in words.
- Offscreen pipeline: verified all 11,811 pixels of 127×93 test image, including 3,127 triangle pixels; repeated rendering returned identical RGBA bytes. Actual sample produced 320×240 PPM with 20,160 triangle pixels and verified 1,024 buffer words. Test verified 4,096 transfer words plus a second 257-word transfer.
- Guarded allocator: concurrent tracking stress with 1,000 owners, prefix/suffix corruption detection and zero outstanding allocations after disposal. Chunk ECS: model-based 6,000-operation stress, cross-chunk swap-removal and mutation guard. Deferred disposal: serial ordering, FIFO ties and exception drain.
- [Alpha.3 exploratory benchmark](../benchmarks/baselines/debian13-x64-net10.0.16-alpha3.json): 16 workloads, 10,000 elements, seven measurements after two warmups. Two-component sparse ECS measured median 2.8902 ms / 2,779,384 managed bytes; experimental chunk storage 0.4595 ms / 1,161,128 managed bytes, with equal checksums. Small native allocations median 1.001 ms; guarded allocations 5.767 ms, showing diagnostic overhead. This is one local environment and one fixed workload, not a general performance guarantee. Managed allocation counters do not include native reserved bytes.
- Hosted CI configuration adds strict software WSI, shader validation, validation-layer error checking and a screenshot/log artifact. Hosted result is tracked by GitHub Actions separately.

Limits: a physical GPU, native Windows WSI and independently compiled Windows/ARM64 layouts have not been tested here. Desktop presentation is a scoped per-frame reference implementation, not a persistent renderer. The chunk experiment covers a fixed two-component archetype; the guarded allocator detects canary damage, not every possible memory error.

### Hosted alpha.3 and resize follow-up

[CI run 52351115813](https://github.com/theworker02/OpenBRUTAL/actions/runs/52351115813) succeeded on Linux, Windows and the strict software Vulkan job. The job published the actual PPM screenshot and validation logs as the `vulkan-software-validation` artifact.

The resize follow-up passed the strict local 70/70 suite with no validation errors: presentation at 200×160, resize to 256×192, and successful fresh window/device/swapchain at 96×64 after explicit disposal. Windows CI now also requests independent compiled C fixture comparison; the new hosted result is separate from the initial green run.

Isolated two-component create/read/iterate workload, 7 repetitions, same machine and runtime:

| Entities | Sparse median | Fixed chunk median | Sparse managed bytes | Chunk managed bytes |
| ---: | ---: | ---: | ---: | ---: |
| 100,000 | 70.4111 ms | 6.5345 ms | 24,480,896 | 9,947,592 |
| 1,000,000 | 238.962 ms | 72.9303 ms | 216,598,744 | 86,844,640 |

Checksums matched for both workloads. Raw data: [100K](../benchmarks/baselines/debian13-x64-net10.0.16-ecs-100k-alpha3.json), [1M](../benchmarks/baselines/debian13-x64-net10.0.16-ecs-1m-alpha3.json). Run `dotnet run --project benchmarks/OpenBrutal.Benchmarks -c Release --no-build -- 1000000 --ecs-only` to isolate this comparison. This is specialized fixed-archetype storage versus general-purpose sparse ECS; it does not establish speedups for general archetype queries, migrations, or all game workloads.

## Alpha.4 validation — 2026-12-28

Debian 13 x64, .NET SDK 10.0.405/runtime 10.0.16, Mesa 25.0.7 llvmpipe (LLVM 19.1.7), Vulkan loader 1.4.309 and Khronos validation layers 1.4.309.0.

- Release build: all 12 projects, zero warnings/errors. Strict native test runner: **78/78** passed with Vulkan and WSI required, Xvfb and synchronization validation enabled; no validation errors or VUIDs reported.
- ABI: 78 structures/unions, 92 commands and 146 constants; all 713 native C sizes/offsets matched. All four original shaders validate for Vulkan 1.0; reproducible compiler output is checked with the pinned tool version.
- Persistent offscreen: 17 frames on one renderer, two simultaneous outstanding tickets collected in reverse order, backpressure and stale/foreign tickets, sampled color checks, depth occlusion independent of draw order, directional lighting/ambient response and nine distinct 3D pixel colors. Texture images share one compatible memory allocation in the tested configuration; checked alignment/type intersection also tested.
- Persistent WSI: 12 native frames with two swapchain builds (initial and resize), one retained device. Window changes from 200×160 to 256×192. The offscreen extent stays fixed.
- Playground: actual 640×480 PPM captures the textured rotating 3D scene, two successive frames with differing pixels; triangle output and complete benchmark executable smoke run also succeeded. GPU timestamps were available (timing depends on the software driver and workload).
- ECS: randomized 7,000-operation reference model, component-set migrations and handle validation. OBJ/PNG tests cover supported input, malformed references, CRC rejection and scanline filters.

The software driver and native C fixtures do not establish performance or compatibility on physical GPUs, ARM64 or Windows WSI. Presentation teardown uses conventional device-idle draining, not explicit present fences. CI publishes the scene and logs as part of the software Vulkan artifact; hosted results are tracked separately.

### Attachment-reuse synchronization follow-up

The first hosted alpha.4 strict run completed all 78 functional cases but the runner's validation layer reported a write-after-read hazard when a frame slot reused its color image after a presentation blit. The incoming external subpass dependency now explicitly orders previous transfer reads and attachment writes before the next attachment layout transitions. The outgoing dependency still orders rendering before blit/readback. The full strict local suite passed again (78/78, no validation errors, screenshot and benchmark smoke); hosted confirmation is tracked in the follow-up CI run.

## Windows scripting checks

.NET SDK 10.0.400 on Windows, AMD Radeon RX 7800 XT. Release build with one MSBuild node and shared compilation disabled produced zero warnings and errors. The runner reported 87/87 with OPENBRUTAL_REQUIRE_VULKAN=1. The run exercised GPU transfer, triangle readback and 17 persistent offscreen frames. Desktop WSI was disabled and no Windows C layout fixture was supplied.

The health and camera CLI samples returned 70 and 8 respectively with the README inputs. All C# examples in the README compiled and ran together in a temporary .NET 10 console project.

## Simulation runtime

Release build, Windows x64, .NET SDK 10.0.400 and Radeon RX 7800 XT. The runner reported 101/101 with OPENBRUTAL_REQUIRE_VULKAN=1. Desktop WSI and the native Windows ABI fixture were unavailable. Mouse polling remains covered by the optional desktop test. Local UDP loopback, software controls, simulated contacts, WAV output, GLB fixtures, compression, conditional scripts and concurrent evaluations ran locally. See [runtime measurements](runtime.md#script-benchmark).

## Rigid bodies and replay

The Windows x64 Release run with OPENBRUTAL_REQUIRE_VULKAN=1 reported 109/109. The eight rigid-body checks include momentum, off-center torque, collision order, friction, a two-box stack over 600 steps, rotated separation, containment, sweep pruning and input validation. The Playground exported 481 frames with the first disk-to-box contact at tick 65. Desktop WSI and the native Windows ABI layout fixture were unavailable.

## Control flow, ECS changes and PCM input

Windows x64 Release, .NET SDK 10.0.400. The test runner reported 123/123 with OPENBRUTAL_REQUIRE_VULKAN=1. The new checks cover short-circuit evaluation, scoped names, early returns, shared iteration budgets, concurrent script reuse, filtered entity visits, stale command batches, JSON resource parsing, concurrent logging and PCM layouts. Desktop WSI and native Windows ABI checks remained unavailable.

The recovery demo loaded the same rule for en-US and fr-CA. Health changed from 42 to 60 and 85 to 100. Both logs contained three records. The impact WAV decoded to 48,000 stereo frames at 48 kHz. A silent Windows format query indicated support. Audible playback was not exercised.

## Scripted routes and ordered streams

Windows x64, .NET SDK 10.0.400, Release. The test runner reported 135/135 with OPENBRUTAL_REQUIRE_VULKAN=1. Desktop WSI and the Windows native layout fixture were unavailable. New checks cover script array isolation, block functions, named inputs, partial and cancelled reads, malformed frames, PNG round trips, clipped glyphs and peak preservation in dense plots.

The route command sent 121 OBS1 snapshots through a TCP loopback connection. Its 122-line CSV included the header and heights 0, 2, 5, 1 and 0 at ticks 0, 30, 60, 90 and 120. The plotted image is included in the README.

## Host functions and scalable text

Windows x64 Release, .NET SDK 10.0.400. The runner reported 142/142 with offscreen Vulkan and the FreeType fixture enabled. The C program compiled against MSYS2 UCRT64 FreeType headers matched all 11 checked field offsets. Rendering used local Arial Bold at two test sizes, with additional 164 px and 38 px specimens. No typeface or native binary is shipped. An invalid font produced a managed error. The standard run also passed without the optional font fixture.

The lettering syntax check accepted advance/1 and rejected advance/2. Linux CI is configured to compile the fixture and run with DejaVu Sans Bold. Linux execution, Windows desktop WSI and the Windows Vulkan ABI fixture were not validated in this local run.

## Persistent scripts and SDL2

The Windows x64 Release runner reported 150/150 with the SDL2 dummy video driver, FreeType fixture and offscreen Vulkan enabled. C11 static assertions against the installed SDL2 headers checked the event union, flags, pixel format and offsets. The software renderer returned the expected 3,072 opaque RGBA pixels. Two hidden windows received synthetic input in order. The test disposed them and opened another window after reinitializing the video subsystem.

The CPU preview simulated 240 ticks. Tests covered braking, wall reflection, state arrays, isolated sessions, reset, reentry, failed assertions and rollback. No human keyboard input or visible desktop window was exercised. Linux execution, Windows Vulkan presentation and its C layout fixture remain unverified locally.

## Distance joints and script diagnostics

The Windows x64 Release run passed 157/157 tests with SDL2 dummy video, FreeType and offscreen Vulkan enabled. Tests exercise unequal masses, rotated and coincident anchors, a fixed pivot, removal, lazy numeric selection, trace budgets and callback rollback. The 720-step pendulum checks absolute rod error below 0.0001 m after every step. This tolerance covers the included single rod. Joint chains and conflicting contacts can accumulate larger errors.

## Continuous disks and vector math

The Windows x64 Release suite passed 165/165 with offscreen Vulkan, FreeType and SDL2 dummy video. Coverage includes 44 tilted sliding surfaces, finite face strips, corner hits and misses, repeated impacts, the traversal limit and legacy script overrides. The supplied 25-degree launch produced one bumper impact and six wall impacts in 400 ms. Linux and Windows presentation were not exercised in this run.

## Paragraph layout and array calculations

Windows x64 Release passed 169/169 tests with SDL2 dummy video, FreeType and offscreen Vulkan. The local C fixture checked 14 offsets, including the glyph index and both vector fields. Arial Bold at 72 pixels reported a −5 pixel adjustment for AV. The 74-pixel paragraph sample picked the 1,200-pixel column. Metrics and choices can vary by font. Synthetic masks independently check exact pixel placement. Linux and Windows presentation were not run locally.

## Mipmaps and procedural textures

The Windows x64 Release run passed 173/173 tests. The 18-frame persistent Vulkan test rendered a 256 × 256 alternating checkerboard on a smaller quad and compared two interior pixels to the filtered color on a Radeon RX 7800 XT. CPU cases cover odd widths, transparent edges, narrow images, invalid levels, smooth thresholds and periodic noise. The terrain sample builds ten levels totaling 1,398,100 bytes. Windows presentation and Linux execution remain untested in this local run.

## Script colors and sRGB textures

Windows x64 Release passed 177/177 tests. The 19-frame offscreen Vulkan case checked that tagged RGB bytes (128, 188, 255) reached the linear target as approximately (55, 128, 255) on a Radeon RX 7800 XT. The suite compared 128 seeded pairs of RGBA pixels between script interpolation and mipmap reduction, tested PNG tag round trips and rejected duplicate and late declarations. Linux execution and Windows presentation were not exercised locally.

## Ordered entities and array loops

The Windows x64 Release suite passed 183/183 tests. Cases cover slot reuse, migration, mutable array reads, nested iteration budgets, filtering, worker failure, cancellation and reads of unchanged components. With the supplied script, 3,000 particles and 96 updates, worker limits of one and four produced identical PNG bytes on the same machine. This check does not establish cross-platform bitwise equality or a speedup.

## Script calls and OBM meshes

The Windows x64 Release suite passed 189/189 tests. Cases cover default literals, mixed call syntax, source-order evaluation, invalid arguments, grid normals, consecutive archives, truncation, corruption and invalid geometry with a recomputed digest. The Summit sample produced 37,249 vertices and 73,728 triangles. The offscreen renderer loaded the archive on a Radeon RX 7800 XT. Linux and Windows presentation were not exercised locally.

## Texture archives and generated arrays

Windows x64 Release passed 194/194 tests. New cases cover generated state arrays, scoped bindings, shared loop budgets, clamped and periodic sampling, transparent color stops, odd texture sizes, stream boundaries and damaged archives. A second Prism build reused the verified archive. Its extracted 512 × 512 PNG matched direct rendering byte for byte. Linux execution and Windows presentation were not exercised locally.

## Session recovery and UDP receipts

Windows x64 Release passed 200/200 tests. Two separate 240-step invocations produced the same 480 numeric outputs and final checkpoint bytes as one uninterrupted run. The local replay acknowledged 480 OBS1 datagrams and compared the final 240 script results bit for bit. Additional tests covered invalid checkpoint data, stale and duplicate snapshots, receipt gaps, cancellation and tick boundaries. No remote network, Linux host or Windows presentation surface was tested in this run.

## Script breakpoints and branching

The Windows x64 Release suite passed 206/206 tests. New tests cover post-test loop control, branch selection, scoped snapshots, exception frames, rollback and checkpoint exchange. The docking sample recorded 24 hits over six ticks. A local headless Chrome check exercised previous and next, keyboard navigation, slider seeking and the previous-value display. Linux and Windows presentation were not exercised locally.
