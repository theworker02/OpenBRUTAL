# Compatibility and provenance

OpenBRUTAL is independent of Ahwoo and BRUTAL. No affiliation is implied. No source or binaries from BRUTAL have been incorporated. Public signatures and samples inform the adapters. Upstream sample compilation uses an external checkout. The name is provisional; trademark/name review is required before package publication.

| Surface | Current state |
|---|---|
| Source/API compatibility | [Opt-in C# foundation, interop, GLFW and SDL3 subset](docs/source-compatibility.md) with separate contract tests. No general compatibility |
| Binary compatibility | Not implemented |
| BRUTAL package substitution | Not supported |
| Vulkan | Generated Vulkan 1.0 command subset from pinned 1.4.309 registry; optional version query; headless transfer on software driver |
| Windows | Local offscreen Vulkan tests passed on Radeon RX 7800 XT. Desktop presentation and Windows ABI validation remain separate checks. |
| Linux | Local x64 C layout checks and real software Vulkan device submission verified in validation notes |

## Functional coverage

This inventory follows the broad areas in the [public BRUTAL overview](https://github.com/ahwootech/BRUTAL#readme). It tracks independent capabilities. No API parity is implied.

| Area | OpenBRUTAL coverage | Remaining work |
|---|---|---|
| Native interop and memory | Clang-based C11 imports with struct and union layouts, selected bitfields and flexible tails, cdecl, stdcall and Windows x64 receiver and callback support, generated C# handles, borrowed pointer views, fixed-address and lifetime diagnostics across local aliases, delegates and simple conditional helpers, typed dynamic bindings, UTF-8 and handle marshalling, C ABI probes, native buffers, arenas and pools | Broader ABI fixtures and platform testing |
| Math, collections and scheduling | Transforms, spatial tests, native collections including a stable priority queue and bounded job dispatch | SIMD comparisons and worker reuse |
| Text, localization and logging | Bounded UTF-8 strings, JSON catalogs, culture fallback and JSON Lines logs | Pluralization and rotating file sinks |
| Graphics and windows | Selected Vulkan and GLFW operations, SDL2 multi-window presentation and input events, separate SDL3 window and renderer adapters | High-DPI scaling, controller events and broader bindings |
| UI and monitoring | Software controls, bitmap labels, frame statistics, RGBA and ASCII plots | ImGui, ImPlot, docking, remote monitor and RenderDoc integrations |
| Physics | 2D rigid boxes and disks with friction, distance joints and continuous disk pairs and sweeps against fixed and translating kinematic shapes, 3D particles and spheres | 3D rigid bodies, hinge joints, Jolt and Box2D bindings |
| Audio | PCM WAV import/export, stereo mixing and synchronous Windows output | Streaming devices, compressed codecs, FMOD, OpenAL and SDL mixer |
| Networking | Trusted-peer UDP snapshots, selective receipts, bounded window retries, pose interpolation and ordered TCP streams | Network reconnection, replication policies and RakNet integration |
| Graphics toolchain | Vulkan subset and offline shader assets | OpenGL, VMA, ShaderC and Slang integrations |
| Assets | Versioned OBM meshes and OBT textures, height fields, procedural textures, sRGB PNG metadata, linear-light RGBA8 mipmaps, OBJ, PNG decoding and encoding, a GLB primitive subset, vertex compaction and zlib blocks | Full glTF scenes, KTX, GLI, stb, MeshOptimizer and compressed GPU textures |
| Platform and text | GLFW mouse, keyboard and window operations, UTF-8 builder, fixed bitmap font and optional FreeType 2 grayscale rendering, pair kerning and multiline alignment, SDL3_image PNG and SDL3_ttf text | Remaining SDL image and TTF bindings, SDL mixer, text shaping, native file dialogs, NotCurses and wider analyzer coverage |
| OpenBRUTAL additions | Compute camera paths, temporal reprojection, cross-bilateral denoising, delayed pose playback, Vulkan KHR ray queries, hybrid path tracing, live compact UDP prediction, exponential drag, diffuse indirect lighting, BVH reuse and refitting, body-local thrusters, cubic snapshot playback, BVH traversal, multi-bounce reflections, sampled triangle shadows, torque-limited motors, reordered snapshot playback, environment maps, mesh visibility flags, angular springs, planar interpolation, material lighting and sphere proxy visibility, compact UDP windows, implicit springs, CPU sphere lighting and reflections, Vulkan trilinear filtering, signed distances, reflection helpers, dependency-based ECS waves with rollback, motion curves, array predicates and folds, multi-line breakpoints, statement recordings, runtime call stacks, post-test loops, session checkpoints, deterministic tick helpers, array comprehensions, curve and gradient sampling, named arguments, parameter defaults, hex literals, packed RGBA functions, value noise, threshold functions, array statistics, vector math, numeric match expressions, labeled traces, persistent script sessions, numeric arrays, block functions, named inputs, registered callbacks, range and array loops, array searches, ordered ECS visits, staged parallel updates, command buffers and render planning | Live stepping and editor integration |

Any future compatibility layer must be separate from original modules. Propose a public API behavior spec, identify independent sources, document provenance and license requirements, and write tests using authorized public inputs before a compatibility claim. Do not paste upstream code or treat its custom license as plain MIT. If third-party material is introduced, retain the applicable notices and review redistribution conditions.

Upstream: https://github.com/ahwootech/BRUTAL and https://ahwoo.com/brutal
