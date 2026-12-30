# OpenBRUTAL 0.1.0-alpha.5-dev (unreleased)

- Read bitfield positions from Clang, bound flexible array views, support Windows x64 receiver and callback declarations and track release through conditional helpers and local delegates.
- Generate C structs, unions and numeric fixed buffers, preserve cdecl and stdcall callback conventions and follow local lifetimes through static helpers, ranges and simple finally cleanup.
- Import selected C11 functions through Clang, analyze local use after release and extend borrowed pointer conversions and span views.
- Generate partial C# handles, check fixed-address annotations with Roslyn and marshal Bool8 and Bool32 through LibraryImport.
- Add typed native bindings, UTF-8 and handle marshalling, a C ABI fixture and opt-in SDL3 window, event, rendering, image and font adapters.
- Add a single-window C# GLFW adapter with managed key dispatch and reusable desktop initialization.
- Add optional C# source adapters for core units, native ownership, ordered lists, numerics, random sampling, UTF-8 strings, localization, logging and batch jobs.
- Restore Afterglow speed-motor scripts with an explicit optics version and fix numerical cancellation at interpolation endpoints and small triangle-wave phases.
- Trace closed glass meshes with refraction and total internal reflection. Add tangent-space normal mapping and replace both texture count caps with a storage-backed table.
- Add `refractX`, `refractY`, torque-limited angle tracking and grouped UDP pose playback. Update the Afterglow scene and measurements.
- Trace repeating UV maps, packed roughness and clearcoat through camera and reflected hits. Reproject moving meshes by instance.
- Add script functions `checker2` and `tileEdge`, a force-limited tracking drive and a configurable prediction horizon for packet stalls.
- Add Afterglow with full camera-ray paths on both Vulkan backends, temporal accumulation, motion rejection and a cross-bilateral resolve.
- Add force-limited velocity control, delayed UDP pose playback and script functions `halton` and `remapClamped`.
- Add Photon with optional Vulkan 1.2 KHR ray queries, shared mesh acceleration structures and up to eight secondary path visits.
- Add live compact UDP updates, bounded planar prediction, exponential drag and the `pingPong` and `decay` script functions.
- Use a graphics or compute queue for Vulkan 1.0 buffer fill verification.
- Add Radiance with one diffuse bounce, live GLFW playback, a 60-frame benchmark and supersampled PNG export.
- Refit moving geometry, reuse static BVHs and allow caller-owned Vulkan readback storage.
- Add offset thrusters, smooth planar snapshot interpolation and the `smootherstep` and `hermite` script functions.
- Remove the fixed ray geometry caps with growable per-slot Vulkan storage and stackless BVH traversal.
- Add Eclipse, torus generation, up to eight reflection bounces and up to sixteen triangle shadow samples per light.
- Add torque-limited motors, reordered snapshot insertion and script functions `approachAngle` and `brakeSpeed`.
- Add Solstice with per-frame mesh visibility, camera culling, hard triangle shadows, single-bounce triangle colors and equirectangular environments.
- Add angular springs, planar snapshot sampling and script functions `angleWrap`, `panoramaU`, `panoramaV` and `meshMask`.
- Shade textured Vulkan meshes with point lights, per-draw materials, soft proxy shadows and one-bounce sphere reflections.
- Drive Forge with an implicit spring, compact UDP windows and four new optics and motion functions.
- Simulate continuous disk pairs at shared collision times and deliver 64-tick UDP windows with selective retries.
- Render the Lumen sample with CPU lighting, soft shadows, reflections, bloom and five new color and lighting functions.
- Drive translating obstacles from scripts and sweep continuous disks against their motion.
- Confirm UDP updates with bounded retries and sample a pose history at fractional ticks.
- Render the Relay arena using a cylinder mesh, Vulkan trilinear filtering and supersampling.
- Add signed distance, pulse, squared length and reflection functions.
- Schedule typed ECS systems in dependency waves and roll back failed runs.
- Render a vector banner with Horizon and eight new motion and interpolation functions.
- Include citation files in the Playground and retain a tested build in CI.
- Query arrays with `any`, `all`, `findIndex` and `countWhere`. Reduce them with `fold`.
- Select multiple breakpoints or record every reached statement site. Navigate between ticks in the offline viewer.
- Explore the Passages pathfinding example with a stable, bounded native priority queue.
- Exercise route selection during packaging and test multi-line recording in CI.

## OpenBRUTAL 0.1.0-alpha.4

First packaged preview of the framework and Playground. APIs and binary formats may change.

## Highlights

- Write game rules in .obr files, step through a simulation, save a checkpoint and inspect a trace offline in a browser.
- Generate procedural textures and bake a mesh from a script. Render the island with Vulkan or try the lake texture on the CPU.
- Explore steering, collision response, particle motion, text layout and audio with 17 editable examples.

## Downloads

Download the Playground ZIP to run examples with the .NET 10 Runtime. Extract it and open START-HERE.md. The Source ZIP includes the solution, tests, documentation and build tools for the .NET 10 SDK. SHA256SUMS.txt covers both named ZIP files.

## Requirements and limitations

The Playground includes managed assemblies and sample data. It uses the host's .NET runtime. GPU rendering requires a Vulkan driver. Interactive windows, audio playback and font rendering may require additional native libraries. Fonts and native libraries are distributed separately by their respective providers.

Use trusted scripts and assets. The inspector captures a recorded run. Editing a script requires generating a fresh recording.
