![OpenBRUTAL](docs/brand/banner.png)

# OpenBRUTAL

[![CI](https://github.com/theworker02/OpenBRUTAL/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/theworker02/OpenBRUTAL/actions/workflows/ci.yml)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Apache 2.0](https://img.shields.io/badge/license-Apache_2.0-276749)](LICENSE)
[![Preview](https://img.shields.io/badge/preview-0.1.0--alpha.4-B45309)](https://github.com/theworker02/OpenBRUTAL/releases/tag/v0.1.0-alpha.4)

**Build a C# game loop, tune its rules in a script, and render a scene with Vulkan.**

[Download](#downloads) · [Gallery](#gallery) · [Sample catalog](samples/README.md) · [Build from source](#get-started) · [Write a script](#write-a-script) · [Embed in C#](#embed-a-script) · [Render a scene](#render-a-textured-3d-scene) · [Troubleshooting](#troubleshooting) · [Roadmap](ROADMAP.md) · [Cite](#citing-openbrutal)

## Choose an implementation

**[Main · C# and .NET 10](https://github.com/theworker02/OpenBRUTAL/tree/main)** is the modern implementation and the reference for the engine, scripting language and compatibility work. The three experimental ports below are independent source trees. Each includes native source in its own language, tests and a runnable command line. No .NET runtime is required for the ports.

| Branch | Build or run | Library entry point |
|---|---|---|
| [Rust](https://github.com/theworker02/OpenBRUTAL/tree/rust) | `cargo test --locked --offline` | `openbrutal::Script` |
| [C++20](https://github.com/theworker02/OpenBRUTAL/tree/cpp) | `cmake -S . -B build` then `cmake --build build` | `openbrutal::Script` in `include/openbrutal.hpp` |
| [Lua 5.4](https://github.com/theworker02/OpenBRUTAL/tree/lua) | `lua tests/run.lua` | `require("openbrutal").compile` |

To keep your main checkout intact, clone a separate directory with `git clone --single-branch --branch rust https://github.com/theworker02/OpenBRUTAL.git OpenBRUTAL-rust`. Substitute `cpp` or `lua` in the branch and directory names for the other editions.

The ports share 30 numeric reference cases, stateful steering and docking scripts, reusable indices, circle sweeps, an [SVG replay](https://github.com/theworker02/OpenBRUTAL/blob/rust/preview.svg) and the Pulse demo. The larger engine, direct Vulkan renderer and asset pipeline remain on main.

## Run Pulse on any edition

[Pulse](pulse/README.md) runs three scripted bodies through 300 UDP snapshots, mixes their impacts into stereo PCM and uses the decoded positions to render a reflective stage. The same shader runs on all four editions through FFmpeg�s libplacebo Vulkan backend. The following command uses .NET 10 and exports the replay with sound.

```sh
dotnet run --project pulse/Pulse.csproj -c Release -- --video
```

![Pulse Vulkan frame](pulse/preview.png)

## About OpenBRUTAL

OpenBRUTAL is a collection of independent .NET 10 libraries for games and engine development. You choose which parts to use. A game can load damage formulas from text files without initializing a graphics driver. A renderer can submit textured meshes without adopting the entity system or scheduler.

The project draws inspiration from [Ahwoo’s BRUTAL framework](https://github.com/ahwootech/BRUTAL). OpenBRUTAL has its own implementation and APIs. The **OpenBRUTAL Script** language and `.obr` format are original to this project. See the [compatibility table](COMPATIBILITY.md) for coverage and gaps.

Porting C# code from Ahwoo? The [optional source adapters](docs/source-compatibility.md) cover the C# calls in 13 public examples covering foundations, GLFW, SDL3, PNG and font rendering. They are separate from OpenBRUTAL Script and require project references. The [compiler setup](docs/source-compatibility.md#stage-9--automatic-handles) adds handle generation and fixed-address diagnostics. The core adapter includes native Booleans and borrowed pointers. [Stages 12–14](docs/source-compatibility.md#stage-12--c-headers-to-native-bindings) cover Clang header import, lifetime diagnostics and pointer views. [Stages 15–17](docs/source-compatibility.md#stage-15--c-structs-and-unions) add struct and union layouts, calling conventions and checks across C# helper calls. [Stages 18–20](docs/source-compatibility.md#stage-18--bitfields-and-flexible-array-members) cover bitfields, flexible arrays, Windows x64 calling conventions and conditional ownership checks.

> **Experimental alpha** · The source on `main` targets `0.1.0-alpha.5-dev`. The downloads below are the earlier `alpha.4` preview. [Try Afterglow from source](#afterglow). The framework includes a scriptable simulation, audio, TCP and UDP snapshots, GLB import and UI controls. APIs may change. Review native memory ownership and driver requirements before deploying.

## Downloads

[Read the preview release notes](https://github.com/theworker02/OpenBRUTAL/releases/tag/v0.1.0-alpha.4) or see the [changelog](CHANGELOG.md). Choose one of the two archives below.

| File | Choose it when | Install first |
| --- | --- | --- |
| [Playground ZIP](https://github.com/theworker02/OpenBRUTAL/releases/download/v0.1.0-alpha.4/OpenBRUTAL-Playground-0.1.0-alpha.4.zip) | You want to edit and run the 17 examples immediately | [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |
| [Source ZIP](https://github.com/theworker02/OpenBRUTAL/releases/download/v0.1.0-alpha.4/OpenBRUTAL-Source-0.1.0-alpha.4.zip) | You want to build the libraries, run tests or change the engine | [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) |
| [SHA256SUMS.txt](https://github.com/theworker02/OpenBRUTAL/releases/download/v0.1.0-alpha.4/SHA256SUMS.txt) | You want to verify either download | PowerShell or a SHA-256 utility |

<details>
<summary>Verify a download before extracting it</summary>

Save the checksum file next to the ZIP. In PowerShell, run the following from your downloads folder.

```powershell
$file = "OpenBRUTAL-Playground-0.1.0-alpha.4.zip"
$hash = (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content SHA256SUMS.txt) -notcontains "$hash  $file") { throw "Checksum mismatch" }
```

On Linux use `sha256sum --ignore-missing -c SHA256SUMS.txt`. On macOS use `shasum -a 256 OpenBRUTAL-Playground-0.1.0-alpha.4.zip` and compare the full digest with the corresponding line. Use the exact Source filename for the source package. The checksums apply to the two named assets above. GitHub also generates its own archives with different filenames and contents.

</details>

### Run the binary in a new folder

Extract the Playground ZIP into a writable directory. Open a terminal alongside `OpenBrutal.Playground.dll`. The following examples run locally without a graphics driver, native window library or development environment.

```sh
dotnet --list-runtimes
dotnet OpenBrutal.Playground.dll --script samples/scripts/health.obr 100 40 0.25
dotnet OpenBrutal.Playground.dll --inspect samples/scripts/docking.obr 14 6 docking.html 6
dotnet OpenBrutal.Playground.dll --texture samples/scripts/sundown.obr lake.png
```

1. Check for `Microsoft.NETCore.App 10.x` in the runtime list. The health rule should print `70`.
2. Open `docking.html` in a browser. Advance to hit 5 and watch the movement limit change. The report works offline.
3. Open `lake.png` and compare it with the gallery below. Edit [sundown.obr](samples/scripts/sundown.obr) in your extracted folder, then repeat the last command with a new output filename to compare versions.

**Using the rest of this guide with the ZIP** — Replace `dotnet run --project samples/OpenBrutal.Playground -c Release --no-build --` with `dotnet OpenBrutal.Playground.dll`. Keep everything from the command flag onward. The [sample catalog](samples/README.md) lists the arguments separately.

## Gallery

These are outputs from the included scripts. Select a title for the commands that reproduce it, or open the image at full resolution.

| [Sunset lake](#paint-a-texture-in-openbrutal) | [Procedural palette](#generate-arrays-and-sample-a-color-palette) |
| --- | --- |
| ![Sunset over a mountain lake](docs/gallery/sundown.png) | ![Bands of color generated from UV coordinates](docs/gallery/prism.png) |
| [Ricochet arena](#launch-a-disk-through-a-ricochet-arena) | [Paragraph layout](#render-scalable-type) |
| ![Disk trajectory through the arena](docs/gallery/ricochet.png) | ![Typeset paragraph with varying line widths](docs/gallery/paragraph.png) |

### How a script becomes a result

```mermaid
flowchart LR
    File[".obr file"] --> Parse["Parse and validate"]
    Parse --> Script["Compiled script"]
    Script --> Run["Run once"]
    Run --> Value["Damage or color"]
    Script --> Session["Start a session"]
    Session --> Step["Step with inputs"]
    Step --> State["Updated state"]
    State --> Step
    State --> Save["Checkpoint"]
    Save -->|Restore| Session
```

Pick **Run** for independent calculations such as the color at a pixel. Pick **Step** for values that depend on the previous tick, such as velocity. A checkpoint lets you continue a session later. A trace lets you study what happened during a run.

| Goal | Start here | What to look for |
| --- | --- | --- |
| Tune a rule | [Write a script](#write-a-script) | Inputs and return values |
| Diagnose unexpected movement | [Inspector](#inspect-a-running-rule) | Changes between consecutive hits |
| Resume a simulation | [Save and replay](#save-a-simulation-and-replay-it) | Checkpoints and matching results |
| Make a reusable asset | [3D island](#build-a-3d-island-from-a-script) | Separate baking and rendering steps |
| Integrate a library | [Embedding](#embed-a-script) and [architecture](ARCHITECTURE.md) | Project references and object lifetimes |
| Assess compatibility | [Coverage](COMPATIBILITY.md) and [validation](docs/VALIDATION.md) | Implemented paths and platform limits |

## Get started

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and extract the source archive. Open a terminal in the directory containing `OpenBrutal.sln`. The managed projects have no external NuGet package dependencies. The first example requires only the SDK and source.

```sh
dotnet --version
dotnet build OpenBrutal.sln -c Release
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --script samples/scripts/health.obr 100 40 0.25
```

You should see **70**. The player starts with 100 health and takes 40 damage. Armor absorbs a quarter of the hit, leaving 30 damage. Change the last argument to `0.5` and the result becomes **80**. You can edit the script and repeat the command without rebuilding C#.

For an overview of the other systems, run the Playground without arguments. It simulates entities, prints a render plan and probes local Vulkan support.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build
dotnet run --project tests/OpenBrutal.Tests -c Release --no-build
```

The test suite uses an executable runner. Check the final count, process exit code and any platform skip messages. A green run can include optional tests whose hardware prerequisites were absent.

## Afterglow

Afterglow traces every primary ray from a moving perspective camera. A GPU compute pass follows light paths through indexed triangles and analytic spheres. A second pass filters the accumulated image before tone mapping. Both KHR ray queries and portable Vulkan traversal support the same scene.

| One frame, filter off | 32 frames, edge-aware filter |
| --- | --- |
| ![Raw camera rays with two samples per pixel](docs/gallery/afterglow-raw.png) | ![Accumulated camera rays with cyan and amber rings refracted through the central glass sphere](docs/gallery/afterglow.png) |

The central sphere is a closed glass mesh. Rays bend at entry and exit, reflect at grazing angles and can bounce inside the glass. The floor uses a tangent-space normal map to catch the light on each tile edge. Both tracing backends use the same texture table. The previous eight-map and 256-texture caps are gone. [Memory costs and device requirements](docs/specifications/persistent-renderer.md#textured-surfaces) determine how many textures fit.

The tiled floor and rotating inner ring use the same geometry and UVs for direct hits and reflections. The [scene script](samples/scripts/afterglow.obr) generates the tile pattern. RGB controls the surface tint, and alpha controls roughness. The clearcoat adds a sharper reflection at grazing angles. Moving meshes carry their previous transforms so the renderer can follow the same surface across frames.

### Run Afterglow

Build `main` with .NET 10. Use a Vulkan device with a graphics queue that also supports compute and allow local UDP. From the repository root, choose a new filename and run the following commands.

```sh
dotnet build OpenBrutal.sln -c Release
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --afterglow samples/scripts/afterglow.obr afterglow.png auto
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --afterglow samples/scripts/afterglow.obr --bench auto
```

For the live view, put GLFW 3 on the native library path. Escape closes the window. Append a positive frame count after `auto` for a timed check.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --afterglow samples/scripts/afterglow.obr --live auto
```

The default still traces two samples per pixel per frame at 960×540. The camera and simulation stay fixed at tick 85.5 for 32 frames, giving 64 primary samples per pixel. The renderer filters and reads back only the final frame. In live mode the camera moves while a force-limited drive steers each satellite. A torque-limited drive turns the ring toward its scripted angle. The receiver plays all three poses as a group. The receiver samples two ticks behind the sender to smooth out packet timing. On a stall, the receiver predicts up to 1.5 ticks ahead and holds that pose until updates resume.

### Tune the script

The first line `# afterglow-v2` selects angle steering and optics. Unmarked scripts default to the previous textured scene with a speed motor and no channels 14–16. The original optical sample header is also recognized. Use an explicit header for customized scripts.

In [afterglow.obr](samples/scripts/afterglow.obr), change the return value for a channel and rerun with a fresh filename.

| Channel | Meaning | Default |
| --- | --- | --- |
| 2 | Ring target angle in radians | Scripted sweep |
| 4 | Maximum surface visits per camera path | 7 |
| 5 | Primary samples per pixel per frame | 2 |
| 6 | History length in frames | 32 |
| 7 | Filter radius in pixels | 2 |
| 10 | Camera X position | Scripted sweep |
| 11 | Clearcoat strength from 0 to 1 | 0.82 |
| 12 | Alternating tile index | `checker2` |
| 13 | Distance to a tile edge | `tileEdge` |
| 14 | Glass index of refraction | 1.46 |
| 15 | Transmission probability | 0.96 |
| 16 | Floor normal strength | 0.65 |

To see how glass changes the image, set channel 15 to 1 and render once with channel 14 at 1 and again at 1.46. Compare the light bars inside the sphere. Set channel 16 to zero to see the floor without bevels. Keep the path depth at three or more so a ray can enter, exit and reach the background.

For channels 12 and 13, `time` is the row-major texel index in a 256×256 map. Try changing channel 11 to zero to isolate the base material. For your own meshes, follow the [textured surface example](docs/specifications/persistent-renderer.md#textured-surfaces).

Set channel 6 to 1 and channel 7 to 0 to reproduce the raw image. Set only channel 7 to 0 to inspect accumulation without spatial filtering. See the [camera path API](docs/specifications/persistent-renderer.md#camera-paths) for history rejection, material limits and memory costs.

### Measured playback

Three 60-frame Release runs on a Radeon RX 7800 XT at 640×360 measured **148.2–151.3 fps** with `hardware` and **20.9–23.9 fps** with `portable`. The benchmark includes pose sampling, scene updates, denoising and readback. It starts after UDP capture and one warmup frame. Desktop presentation and PNG export are outside the timer. Results apply to this workload and device.

## Photon

![Photon on a Radeon RX 7800 XT. Amber and violet emitters surround a polished ring and three spheres.](docs/gallery/photon.png)

Photon connects a fixed-step rigid-body simulation to Vulkan through compact UDP updates. The GPU rasterizes the visible surfaces, then traces shadow rays, mirror reflections and stochastic light paths from those surfaces. The same shader logic runs with Vulkan KHR ray queries or with portable triangle traversal.

### Run the scene

Use .NET 10, a Vulkan driver and local UDP. From the repository root, run the following commands. Choose an unused filename for the still.

```sh
dotnet build OpenBrutal.sln -c Release
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --photon samples/scripts/photon.obr photon.png
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --photon samples/scripts/photon.obr --bench auto
```

To open the live window, install GLFW 3 on the native library path and run the command below. Escape closes the window. Append a frame count after `auto` to stop after a fixed number of presentations.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --photon samples/scripts/photon.obr --live auto
```

| Backend | Selection |
| --- | --- |
| `auto` | Try KHR ray queries first and fall back when capabilities are unavailable. This is the Photon default. |
| `hardware` | Require the Vulkan 1.2 ray-query feature set. Check the printed device name to identify the implementation. |
| `portable` | Use the Vulkan 1.0 shader and CPU-built acceleration tree. |

### Follow a frame

1. [photon.obr](samples/scripts/photon.obr) supplies two thruster forces, a motor speed, indirect light strength and path depth. Set the final return value to 1 to compare against one-bounce lighting.
2. In live mode the host advances physics at 60 Hz, applies drag and sends new poses over loopback UDP. The display samples the newest received pose and predicts at most two ticks ahead. After a gap it holds the last pose until consecutive samples arrive.
3. The hardware backend builds one bottom-level acceleration structure per unique ray mesh. The three luminous rings share geometry. Each frame slot owns a top-level instance structure and refreshes it when transforms or membership change.
4. At each secondary surface the shader samples direct lights and chooses between a mirror and a diffuse continuation. The scene uses three secondary visits by default. The [renderer guide](docs/specifications/persistent-renderer.md#ray-query-backend) explains path limits and sampling noise.

### Compare the backends

Replace `auto` in the benchmark with `hardware` and then `portable`. Both use the same 120-tick capture and 60 measured 640×360 offscreen frames, two indirect samples per pixel and three reflection bounces. The timer includes GPU readback and excludes startup, UDP capture, warmup and desktop presentation.

| Radeon RX 7800 XT, Windows x64, Release | Run 1 | Run 2 | Run 3 |
| --- | ---: | ---: | ---: |
| KHR ray queries | 158.6 fps | 155.0 fps | 159.9 fps |
| Portable traversal | 45.9 fps | 45.9 fps | 45.8 fps |

These measurements describe this scene on one machine. PNG export uses a separate quality preset with 16 indirect samples, six shadow samples and a 1920×1080 render resolved to 960×540.

## Radiance

Watch warm and cool light spill onto the floor as a pair of thrusters moves two satellites around a motor-driven ring. These images show the same physics tick and camera. Both include shadows and specular reflections.

| Direct lighting | With one diffuse bounce |
| --- | --- |
| ![Direct lighting in the Radiance chamber](docs/gallery/radiance-direct.png) | ![Indirect lighting carries wall color to the floor](docs/gallery/radiance.png) |

Build with .NET 10 from the repository root. Use a Vulkan driver and allow local UDP sockets. The live window also requires GLFW 3 on the native library path.

```sh
dotnet build OpenBrutal.sln -c Release
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --radiance samples/scripts/radiance.obr --live
```

Press **Escape** to close. The program captures 120 ticks through two loopback UDP sockets, then plays the received motion forward and backward. It samples the motion at the display time and traces shadows, reflections and diffuse rays for each frame. The window displays a 640×360 render at 1280×720. Append a positive frame count after `--live` to stop automatically.

To measure performance or save a higher-quality still without opening a window, run either command below. Choose an unused PNG filename.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --radiance samples/scripts/radiance.obr --bench
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --radiance samples/scripts/radiance.obr radiance.png
```

| Mode | Internal resolution | Diffuse rays | Shadow samples per light |
| --- | --- | --- | --- |
| Live and benchmark | 640×360 | 2 | 1 |
| Still at tick 85.5 | 1920×1080, resolved to 960×540 | 16 | 6 |

The benchmark warms up once and times 60 offscreen frames including pose sampling, moving geometry, GPU work and readback. Startup, UDP capture and desktop presentation are outside the timer. On a Radeon RX 7800 XT, three local Release runs measured 109.1–113.7 fps. Results depend on hardware, drivers and workload.

Edit [radiance.obr](samples/scripts/radiance.obr) to change the forces, ring speed or indirect strength. Set the last return value to zero to reproduce the left image. See the [renderer guide](docs/specifications/persistent-renderer.md#indirect-lighting) for how rays are traced and the [runtime guide](docs/runtime.md#radiance-motion) for the script and physics APIs.

## Eclipse

Three rings turn around a mirror sphere. A fourth motor sweeps a light over the floor. Compare the ring silhouettes, the shadow beneath the sphere and the reflected pillars at two points in the same simulation.

| Tick 30.5 | Tick 118.5 |
| --- | --- |
| ![Nearly concentric rings with a shadow extending left](docs/gallery/eclipse-30.png) | ![Crossed gold and silver rings reflected in the floor](docs/gallery/eclipse.png) |

From the repository root, use .NET 10, a Vulkan driver and local UDP. Each command creates a new PNG. Use a fresh filename when repeating a render.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release -- --eclipse samples/scripts/eclipse.obr early.png 30
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --eclipse samples/scripts/eclipse.obr late.png 118
```

The optional tick ranges from 0 through 118 and defaults to 118. Both runs simulate 120 steps at 60 Hz and sample halfway to the next tick. Expect **5,100 ray triangles** across 44 draws, three reflection bounces and eight shadow samples per area light. The center sphere uses an analytic proxy.

1. Edit [eclipse.obr](samples/scripts/eclipse.obr). Negative inputs −1 through −3 control the rings. Set the −4 result to zero to stop the moving key light. Positive inputs paint the panorama.
2. The physics solver limits each change in angular velocity by available torque and inertia. The sender packs the four angles into UDP snapshots. The receiver restores tick order before sampling each angle along the shorter arc.
3. [EclipseDemo](samples/OpenBrutal.Playground/EclipseDemo.cs) builds transforms and lighting from those samples. The renderer maintains a bounding volume hierarchy (BVH) for the current transforms and traces the same geometry for shadows and reflections.

For a faster preview, set `ShadowSamples` and `ReflectionBounces` to 1 in the demo and rebuild. The [renderer guide](docs/specifications/persistent-renderer.md#triangle-visibility-and-environments) explains storage, quality settings and limits.

## Solstice

![Solstice on Radeon RX 7800 XT. A gold sphere reflects a sunset and rotating blue pillars with illuminated insets.](docs/gallery/solstice.png)

Run the development build with .NET 10, a Vulkan driver and local UDP enabled. The shader is embedded. Pick a new output name on each run.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release -- --solstice samples/scripts/solstice.obr solstice.png
```

Open `solstice.png` to inspect the frame sampled halfway between ticks 118 and 119. Ten rigid boxes turn under spring control. The sender transmits their centers and angles in five windows of 24 snapshots. The receiver interpolates those angles, then uses each pose to place a pillar and its light strip. The same transforms feed rasterization, point-light shadows and reflections.

Try these edits in [solstice.obr](samples/scripts/solstice.obr) and render to a fresh file.

| Change | What to look for |
| --- | --- |
| Replace the first `meshMask` call with `meshMask(1, 0, 0)` | Light strips remain visible on the pillars and disappear from the mirrored floor. |
| Change the motor amplitude from `0.72` to `0.2` | Smaller rotations change the silhouette of each pillar and its shadow. |
| Change `panoramaU(-0.18, -1)` to `panoramaU(0.12, -1)` | The painted sun moves right. Direct lights stay in place. |

The camera can see dense meshes while the ray pass uses a smaller selection. Solstice combines indexed triangles for architecture with sphere proxies for the three orbs. The [renderer guide](docs/specifications/persistent-renderer.md#triangle-visibility-and-environments) covers budgets, color and frame ownership.

## Forge Vulkan lighting

![Forge rendered on Vulkan with copper, silver and violet materials, reflected emitters and a tiled floor](docs/gallery/forge.png)

Build `main` and run this command from the repository root on a machine with a Vulkan driver. Forge uses local UDP sockets. The shader modules ship inside the assembly. You only need a shader compiler to change the GLSL.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --forge samples/scripts/forge.obr forge.png
```

Open `forge.png`. Three emissive spheres and two studio lights illuminate a textured floor and four solid spheres. The terminal reports **120 frames in five windows**, the detected Vulkan device, five lights and seven proxies. If Vulkan is unavailable, [Lumen](#lumen-lighting-studio) exercises the CPU rendering path.

### Change a material or move a light

Edit [forge.obr](samples/scripts/forge.obr) and choose a fresh PNG filename for each run.

| Change | Effect |
| --- | --- |
| Lower the fifth gloss value from `0.91` to `0.30` | Broaden the silver sphere’s highlights and soften its reflected colors |
| Change the amber hue from `21` to `105` | Move the warm light toward green and inspect the floor reflection |
| Change the period of `oscillate` from `2.8` to `4` | Move the violet emitter by changing its spring target over time |
| Reduce the return value for index `7` to `0.7` | Lower the exposure across the entire scene |

The script returns packed colors for indices 0–6, exposure for 7, the spring target for 8 and material roughness for 9–15. Time is in seconds.

```mermaid
flowchart LR
    A["Scripted spring"] --> B["Continuous disk solver"]
    B --> C["Compact UDP windows"]
    C --> D["Interpolated poses"]
    D --> E["Sphere meshes and proxies"]
    F["Scripted materials"] --> G["Vulkan mesh shader"]
    E --> G
    G --> H["Linear resolve and sRGB PNG"]
```

The GPU shades the actual triangle meshes. Shadow and reflection rays use a separate set of spheres to approximate the scene. A mesh without a proxy can receive shadows and reflections, but does not automatically appear in them. Read the [Vulkan lighting guide](docs/specifications/persistent-renderer.md#material-lighting) for limits and a C# example.

### Optics and motion functions

| Expression | Result |
| --- | --- |
| `reflectance(1.5)` | About 0.04 reflectance at normal incidence from air |
| `iorFresnel(0, 1.5)` | 1 at grazing incidence using the Schlick approximation |
| `roughness(0.9)` | About 0.1 from a gloss input in [0, 1], with a minimum roughness of 0.04 |
| `oscillate(-2, 2, time, 4)` | A cosine cycle from −2 to 2 and back over four seconds |

Index of refraction and period must be positive. The first argument to `iorFresnel` is the view cosine in [0, 1]. For the network format and spring units, see [Forge integration](docs/runtime.md#forge-integration).

## Lumen lighting studio

![Seven simulated spheres on a reflective floor with cyan, amber and violet light](docs/gallery/lumen.png)

Build `main` first. Lumen runs on the CPU and uses local UDP sockets. It is available in the development build and requires no Vulkan installation.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --lumen samples/scripts/lumen.obr lumen.png 4
```

Open `lumen.png`. Three glowing spheres illuminate a copper surface, a polished metal sphere, a violet sphere and a smaller teal sphere. The console reports **120 frames in five windows**. The reference run recorded nine disk collisions. The final argument limits rendering workers to a value between 1 and 128.

1. Open [lumen.obr](samples/scripts/lumen.obr) and change the cyan hue from `181` to `105`.
2. Change the exposure expression for index `7` to `return 0.65;`.
3. Run the same command with `green.png` as the output. Compare the reflected light on the floor and silver sphere. Each run creates a new file.

### From simulation to pixels

```mermaid
flowchart LR
    A["7 continuous disks"] --> B["120 simulation ticks"]
    B --> C["5 UDP windows"]
    C --> D["Reassemble by tick"]
    D --> E["Interpolate poses"]
    E --> F["LightStudio"]
    G["Scripted materials"] --> F
    F --> H["sRGB PNG"]
```

The 2D simulation supplies horizontal positions for a 3D scene. Each disk becomes a sphere resting on the floor. The receiver stores out-of-order frames by tick, then samples halfway between the last two updates. The sender retries only the missing packets in each window.

The [CPU renderer](src/OpenBrutal.Graphics/LightStudio.cs) traces four primary rays per pixel and one reflection bounce. It combines colored lights, approximate soft shadows and GGX specular highlights in linear RGB. Bloom runs before tone mapping and sRGB conversion. For Vulkan mesh rendering, see [Relay](#relay-networked-physics).

### Lighting functions

| Expression | Meaning |
| --- | --- |
| `hsv(180, 1, 1)` | Opaque cyan. Hue wraps in degrees. Saturation and value range from zero to one. |
| `expose(0xFFFFFFFF, -1)` | Halve linear intensity and preserve alpha. Accepts −32 through 32 stops. |
| `addLight(a, b)` | Add linear RGB, clamp to display range and return opaque color. Input alpha is ignored. |
| `fresnel(0.5, 0.04)` | Estimate reflectance from the view cosine and normal-incidence reflectance. Both inputs must be in [0, 1]. |
| `falloff(3, 3)` | Return half intensity at a distance of three units. Distance must be nonnegative and the half-power radius positive. |

Read the [lighting and networking contracts](docs/runtime.md#lumen-integration) before adapting the sample to your own simulation.

## Relay networked physics

![Relay arena with the disk path, orange impact markers and moving paddle](docs/gallery/relay.png)

Build `main` first. The alpha.4 ZIP predates Relay. Run the first command to test the networked simulation without a GPU. Use the second to draw a PNG with Vulkan. Choose a fresh filename each time.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --relay samples/scripts/relay.obr
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --relay samples/scripts/relay.obr relay.png
```

Expect **240 confirmed frames and two paddle hits** with the included rule. Retry counts depend on delivery timing. The four seconds of simulation run at a fixed 60 Hz step without waiting for wall-clock time. The orange markers show frames with an impact, including wall bounces. The paddle is shown at its final position.

```mermaid
flowchart LR
    S["relay.obr"] --> P["Paddle target"]
    P --> W["Continuous disk sweep"]
    W --> TX["UDP sender"]
    TX -->|OBS1| RX["Loopback receiver"]
    RX -->|OBA1| TX
    RX --> H["Snapshot history"]
    H --> V["Vulkan scene"]
    S --> T["Table texture and mipmaps"]
    T --> V
```

The renderer uses the received poses. A short history fills in half-tick positions between snapshots, except when an impact interrupts the path. The GPU samples a mipmapped table at twice the output width and height. The CPU resolves each group of four samples before adding the text overlay.

### Change the physics and surface

Open [relay.obr](samples/scripts/relay.obr). In mode `0`, `x` is elapsed simulation time in seconds. Change `2.4` to `3.2` to lengthen the paddle cycle. Keep its center between −2.5 and 2.5. In mode `1`, `x` and `y` are table coordinates. Change the ring radius or the duty fraction of the dashed center line, then rerun the renderer. A changed script can produce a different impact count.

| Function | Meaning |
| --- | --- |
| `lengthSq2(x, y)` | Squared vector length |
| `circleSdf(x, y, radius)` | Distance from a circle boundary, negative inside |
| `boxSdf(x, y, halfWidth, halfHeight)` | Signed distance from a centered axis-aligned box |
| `reflectX(vx, vy, nx, ny)` and `reflectY(vx, vy, nx, ny)` | Components of a reflected vector using a nonzero normal of any length |
| `pulse(t, period, duty)` | One during the first fraction of each cycle and zero otherwise |

Shape dimensions and pulse period must be positive. Duty ranges from zero to one. See [motion, delivery and interpolation contracts](docs/runtime.md#relay-integration) for limits and failure behavior.

## Render the repository banner

The banner at the top of this page comes from [Horizon](samples/scripts/horizon.obr). Build `main` and run the following command from the repository root. This sample requires no GPU. The published alpha.4 preview predates it.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --horizon samples/scripts/horizon.obr horizon.svg 4
```

Open `horizon.svg` in a browser. The terminal should report `5152 vertices, 2 waves.` Change `154` in the script to `240` and run again with a new filename to lift the ridges. The last argument caps the number of workers. Try `1` and compare the files. The scene stays the same.

```mermaid
flowchart LR
    A["Scripted relief"] --> C["Displace vertices"]
    B["Project grid"] --> C
    C --> D["Visit in slot order"]
    D --> E["32 SVG contours"]
```

The first two systems write different components. The displacement system needs both results. OpenBRUTAL schedules it in the second wave and restores the original component values if a system fails. See [system scheduling](docs/runtime.md#system-pipelines) and the [brand assets](docs/brand/README.md).

### Motion and interpolation functions

| Expression | Result | Use |
| --- | --- | --- |
| `wrap(-1, 4)` | `3` | Repeat a phase over a positive period |
| `triangle(0.25)` | `0.5` | Rise from zero to one and back each cycle |
| `ease(0.5)` | `0.5` | Smooth a clamped transition with a quintic curve |
| `inverseLerp(10, 20, 25)` | `1.5` | Locate a value between distinct endpoints, allowing extrapolation |
| `bezier(0, 4, 4, 0.5)` | `3` | Evaluate a quadratic curve at a parameter |
| `damp(0, 10, 2, 2)` | `5` | Halve the remaining distance every two time units |
| `degrees(deltaAngle(radians(350), radians(10)))` | About `20` | Find the shortest signed turn |
| `degrees(mixAngle(radians(350), radians(10), 0.5))` | About `360` | Interpolate across the angle boundary |

Angles use radians. An exact half turn chooses `-π`. The interpolated angle stays relative to its start. Use `wrap` to normalize it. Neither `bezier` nor `mixAngle` clamps the final parameter. For `damp(current, target, halfLife, elapsed)` use a positive half-life and nonnegative elapsed time in the same units.

## Scripted pathfinding

Build `main` as described above. The new [Passages rule](samples/scripts/passages.obr), array queries and multi-line debugger require the development build. They are absent from the published alpha.4 archives.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --passages samples/scripts/passages.obr 0
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --passages samples/scripts/passages.obr 3
```

The map has three barriers with three gates each. With risk set to zero, the route runs straight across the central gates in **38 moves**. At risk 3, the same search takes **46 moves** through a sheltered corridor. Follow `*` from `S` to `G`. Walls use `#`, ordinary floor uses `.` and expensive ground uses `~`.

Change the `gates` array in the script and run the command again. The host evaluates `x`, `y` and `risk` for each cell of a 39 by 13 grid. Return zero for a wall or a positive 32-bit integer for the cost of entering that cell. The start is free. The solver explores four directions with a [stable native priority queue](src/OpenBrutal.Collections/NativePriorityQueue.cs). Equal-cost routes resolve in discovery order.

### Array queries and reductions

```text
let costs = [1, 4, 7, 2];
assert(any(costs, v: v > 6));
assert(all(costs, v: v > 0));
assert(findIndex(costs, v: v > 3) == 1);
assert(countWhere(costs, v: v >= 4) == 2);
return fold(costs, 0, total, v: total + v);
```

The result is `14`. Read `fold` from left to right. Begin at the seed `0`, bind the running result to `total` and the next item to `v`, then evaluate the expression after the colon. Each result becomes the next total. The seed runs once.

`any` and `all` return numeric booleans. `findIndex` returns the first matching zero-based index or `-1`. All three stop as soon as the answer is known. `countWhere` visits every element and counts nonzero results. Each visit uses one iteration of the shared 10,000-iteration budget. Nested queries can read outer bindings. Give each temporary name a distinct spelling.

## Run the steering demo

The [steering script](samples/scripts/steering.obr) owns position, velocity and distance. The host supplies horizontal input, vertical input and braking at 60 ticks per second. Both commands work without SDL2, a window or a GPU.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --steps samples/scripts/steering.obr 3 1 0 0
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --steer-preview samples/scripts/steering.obr steering.png
```

The first command simulates holding the right arrow for three ticks. It prints **12**, **24** and **36** on separate lines as speed builds. The preview runs a different four-second input sequence and writes a new PNG. Choose an unused output path.

![Steering preview with a motion trail, speed, position and distance](docs/steering.png)

### Control the simulation

Install SDL2 on Windows or Linux x64 to use the interactive window. On Windows, point the process to a trusted SDL2 DLL. This PowerShell example uses an existing MSYS2 UCRT64 installation.

```powershell
$env:OPENBRUTAL_SDL2 = 'C:\msys64\ucrt64\bin\SDL2.dll'
```

Linux uses `libSDL2-2.0.so.0` by default. From a desktop session, run the following command.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --steer samples/scripts/steering.obr
```

Use the **arrow keys** to steer, **Space** to brake, **R** to reset and **Esc** to quit. Change `thrust` or `maximum` and restart the demo to try a different response. See [SDL2 setup and tests](tools/sdl2/README.md).

## Inspect a 2D collision

Generate a standalone replay of a disk hitting a stack of 12 boxes. Run this command after building the solution.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --rigid replay.html
```

Open `replay.html` in a browser. Select **First impact**, step through the collision one tick at a time, or play the full four seconds at reduced speed. Yellow rings show impulses above 0.35 N·s. The C# solver records each pose at 120 Hz. Playback works offline. Choose a new output filename to preserve an earlier run.

See [rigid-body parameters and limits](docs/runtime.md#rigid-bodies-in-2d) and the [sample setup](samples/OpenBrutal.Playground/RigidDemo.cs).

## Run a complete simulation

From the repository root after a Release build, run the [impact demo](samples/OpenBrutal.Playground/ImpactDemo.cs).

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --impact samples/scripts/impact.obr impact.wav
```

The demo simulates one second in 60 fixed steps. A moving circle hits a stationary obstacle. The [damage rule](samples/scripts/impact.obr) reads the collision impulse and updates an ECS health component. The mixer places a short noise burst at the collision frame, and two loopback sockets verify the final position.

```text
Tick 60 | impacts 1 | health 84 | UDP verified
```

The second line reports the 95th percentile of simulation step time and the output path. Open `impact.wav` in an audio player. The demo creates a new file and leaves existing files untouched. Choose a fresh filename on subsequent runs. This sample requires local UDP access and runs without Vulkan, speakers or a display.

Try changing the exponent in `pow(force, 2)` to `1` and running again with a different filename. The same impact now removes four health points, leaving **96**. Restore the example before running the test suite.

See the [runtime guide](docs/runtime.md) for the component APIs, file formats, limits and benchmark results.

## Write a script

Open [health.obr](samples/scripts/health.obr) or save the following as `health.obr`.

```text
# Current health, incoming damage and fractional armor resistance
input health;
input damage;
input armor;
fn absorbed(hit, resistance) = hit * clamp(resistance, 0, 1);
let taken = damage - absorbed(damage, armor);
health = max(0, health - max(0, taken));
return health;
```

1. Declare each `input` in command-line order. The host supplies finite numbers.
2. Define a function with `fn`. Each call binds its own parameter values. Functions can read previously declared globals and call earlier functions.
3. Create variables with `let`. Assign a new value with `=`. Changes last for one run.
4. End the program with `return` and a numeric expression. The Playground prints that value to standard output.

Try a second example with [camera.obr](samples/scripts/camera.obr). It eases a camera from 4 to 12 units over two seconds.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --script samples/scripts/camera.obr 1 2
```

At one second the camera is **8** units away. Try elapsed times of `0` and `2` for the endpoints. Use a positive duration.

### Use a rule across multiple entities

The [regeneration rule](samples/scripts/regeneration.obr) applies a series of healing pulses to each active unit. Below half health, a poisoned unit receives four health points per pulse. Otherwise it receives ten. Recovery stops at 100.

```text
input health;
input pulses;
input poisoned;
const cap = 100;
if (health <= 0 || health >= cap) {
    return clamp(health, 0, cap);
}
repeat (pulses) {
    let amount = 8;
    if (poisoned && health < 50) {
        amount /= 2;
    } else {
        amount += 2;
    }
    health += amount;
    if (health >= cap) { return cap; }
}
return health;
```

Run the first command to check syntax and see the input order. Run the second to evaluate a single unit, then the third to apply the rule to a group.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --check samples/scripts/regeneration.obr
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --script samples/scripts/regeneration.obr 42 3 1
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --recover samples/scripts/regeneration.obr en-US recovery.jsonl
```

The second command prints **60**. The three pulses move health from 42 to 46, then 50, then 60. The [group demo](samples/OpenBrutal.Playground/RecoveryDemo.cs) skips a paused unit, updates two active units and marks one fully recovered. It also writes one JSON event per line. Try `fr-CA` and a fresh log filename to exercise the French translation fallback. The command preserves existing files.

`--check` parses both branches without evaluating either. Runtime errors such as division by zero still require test inputs. The C# host can inspect `BrutalScript.InputNames` in declaration order.

### Animate a route with arrays and functions

The [route script](samples/scripts/route.obr) stores five heights in an array. A function finds the current segment and blends its endpoints. Run the script once at tick 60, then send all 121 positions over a local TCP connection and plot the received data.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --script samples/scripts/route.obr 60 120
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --route samples/scripts/route.obr route.csv route.png
```

The first command prints **5**. The second verifies every tick and position before writing `route.csv` and the optional `route.png`. Choose unused paths. The sample binds only to loopback and requires no GPU.

![Route height plotted from 121 received snapshots, peaking at 5 on tick 60](docs/route.png)

Try a shorter version in a new file. The block function below uses a local variable, an early return and an indexed lookup.

```text
input tick;
input duration;
const heights = [0, 2, 5, 1, 0];

fn sample(t) {
    if (t >= 1) { return heights[len(heights) - 1]; }
    let x = max(0, t) * (len(heights) - 1);
    let i = floor(x);
    return lerp(heights[i], heights[i + 1], x - i);
}

return duration > 0 ? sample(tick / duration) : 0;
```

This version uses linear segments. The bundled script eases into and out of each waypoint. Pass either file to `--route` with the same input names.

### Iterate over a range

A range evaluates its start, stop and optional step once. The stop is exclusive. The example below adds **6** from the first two positive samples. It skips the negative reading and stops at the zero sentinel.

```text
const readings = [2, -1, 4, 0, 9];
let sum = 0;
for (i in range(0, len(readings))) {
    if (readings[i] < 0) { continue; }
    if (readings[i] == 0) { break; }
    sum += readings[i];
}
return sum;
```

Use `range(5, 0, -2)` to visit 5, 3 and 1. The counter is read-only inside the loop and goes out of scope at the closing brace. Bounds and step must be signed 32-bit integers. The default step is 1. Zero is invalid. A step pointing away from the stop produces zero iterations.

### Remember values between ticks

Declare persistent values with `state` at the top level before the first control block. Use `let` for temporary calculations. Save the following as `counter.obr` and run `dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --steps counter.obr 3 4`. The program prints 4, 8 and 12.

```text
input amount;
state total = 0;
assert(amount >= 0);
total += amount;
return total;
```

`--steps` accepts 1 to 10,000 steps and reuses the same inputs each time. `--script` starts fresh on every invocation. Failed steps preserve committed state. Host callback side effects cannot be rolled back.

### Language reference

| Syntax | Behavior |
|---|---|
| `# comment` | Ignores the rest of the line |
| `let speed = 2.5;` | Declares a mutable double-precision number |
| `speed = speed + 1;` | Updates a declared variable |
| `const cap = 100;` | Binds a read-only numeric value when execution reaches the declaration |
| `state p = [0, 0];` | Persists a scalar or fixed-size array across successful steps |
| `assert(condition, "message");` | Stops the step with a line number and optional message if the condition is zero |
| `match(x) { 1: a, _: b }` | Evaluates one branch using exact numeric equality and a required final fallback |
| `trace("label", value);` | Evaluates a value and emits a labeled diagnostic when a listener is attached |
| `approach(x, target, step)` | Moves toward the target without overshoot. Step must be nonnegative. |
| `hypot(x, y)` | Length of a two-dimensional vector |
| `radians(deg)`, `degrees(rad)` | Convert angles between degrees and radians |
| `rotateX(x, y, angle)`, `rotateY(x, y, angle)` | Components after a counterclockwise rotation in radians |
| `dot2(ax, ay, bx, by)` | Dot product of two vectors |
| `cross2(ax, ay, bx, by)` | Signed 2D cross product. Positive when B is left of A |
| `distance2(ax, ay, bx, by)` | Euclidean distance between two points |
| `sign(x)`, `round(x)` | Sign and nearest integer, with ties rounded to even |
| `x += 1;` | Updates a variable with `+=`, `-=`, `*=`, `/=` or `%=` |
| `if (condition) { … } else { … }` | Runs one block. The else block is optional. |
| `repeat (count) { … }` | Evaluates the count once. Requires a nonnegative integer. |
| `for (i in range(0, n)) { … }` | Iterates from zero to n minus one |
| `for (value in readings) { … }` | Visits each element in index order |
| `for (i, value in readings) { … }` | Binds the zero-based index and current value |
| `contains(a, x)` | Returns 1 for a match and 0 otherwise |
| `indexOf(a, x)` | Returns the first matching index or −1 |
| `countOf(a, x)` | Counts exact matches |
| `break;` and `continue;` | Leave the nearest loop or skip to its next iteration |
| `1.25e-3` | Scientific notation with an optional signed exponent |
| `while (condition) { … }` | Tests before each iteration |
| `do { … } while (condition);` | Tests after each iteration, including after `continue` |
| `if (a) { … } else if (b) { … }` | Tests alternatives in order until a condition succeeds |
| `return value;` | Exits the program immediately, including from nested loops |
| `true`, `false`, `!x` | Numeric booleans and logical negation |
| `a && b`, `a \|\| b` | Short-circuit AND and OR. Only evaluate the right side when needed. |
| `fn square(x) = x * x;` | Defines a single-expression function |
| `fn square(x) { let v = x*x; return v; }` | Defines a block function. End it with an unconditional return. |
| `let weights = [1, 2, 3];` | Declares a nonempty, fixed-size array initialized in order |
| `weights[0] += 4;` | Updates one element. Indices must be integers in the range zero through length minus one. |
| `len(weights)` | Returns the number of elements |
| `sum(weights)`, `mean(weights)` | Total and arithmetic mean of the current values |
| `minOf(weights)`, `maxOf(weights)` | Smallest and largest value |
| `argmin(weights)`, `argmax(weights)` | Zero-based index of the first minimum or maximum |
| `+ -` | Unary signs, addition and subtraction |
| `* / %` | Multiplication, division and remainder, evaluated before addition |
| `(expression)` | Overrides precedence |
| `<`, `<=`, `>`, `>=`, `==`, `!=` | Compare two arithmetic expressions. True returns 1 and false returns 0. |
| `test ? yes : no` | Evaluate only the selected expression. Zero is false. |
| `floor(x)`, `ceil(x)` | Round toward negative or positive infinity |
| `pow(x,y)`, `atan2(y,x)` | Exponentiation and signed angle in radians |
| `abs(x)`, `sqrt(x)` | Magnitude and square root |
| `sin(x)`, `cos(x)` | Trigonometric functions in radians |
| `min(a,b)`, `max(a,b)` | Smaller or larger value |
| `clamp(x,lo,hi)` | Inclusive bounds with `lo <= hi` |
| `lerp(a,b,t)` | Linear interpolation with exact endpoints. Allows extrapolation. |

Names are case-sensitive and use ASCII letters, digits and underscores. A digit cannot start a name. Write decimals with a period. End declarations, assignments and returns with semicolons. Control blocks use braces without a trailing semicolon. Arithmetic operators of equal precedence associate left to right. Comparisons follow arithmetic and cannot be chained. Logical AND binds more tightly than OR. Both follow comparisons. Conditional expressions have the lowest precedence and associate right to left. Zero is false. Logical operators return 0 or 1.

Declare names before use. Inputs and functions belong at the top level. Block variables are local to their braces and initialize on every entry. Active names cannot be shadowed. Keep a final top-level return even when a block returns early. Older scripts that used `const`, `true`, `false`, `if`, `else`, `repeat`, `while`, `for`, `break`, `continue`, `sign`, `round`, `hypot` or `approach` as names must rename them.

Use `const` to make array elements read-only. Functions can read earlier globals and update their own local variables and arrays. Parameters are read-only. Functions take and return individual numbers. Pass an indexed element to supply a number from an array. A block function ends at its closing brace with no trailing semicolon. A user-defined function named `len` takes precedence over the built-in array operation.

Scripts operate on numbers and have no strings, recursion, file operations or native calls. A run allows 10,000 loop iterations across all loops and a separate 10,000 calls including runtime built-ins and host callbacks (the compiler folds array `len`). Source length is limited to 65,536 UTF-16 code units, expression nesting to 48 levels, block nesting to 32 and runtime expression depth to 96. These limits are guardrails for trusted game content. Isolate untrusted workloads separately.

## Inspect a running rule

The [docking sample](samples/scripts/docking.obr) moves a cargo lift toward a destination in up to four substeps per tick. Line 14 updates its position. Build Release, then run these commands from the repository root. Use an unused HTML filename.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --inspect samples/scripts/docking.obr 14 6 docking.html 6
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --debug samples/scripts/docking.obr 14 6 6
```

![Docking inspector with highlighted source, recorded hits and variable values](docs/gallery/inspector.png)

Open `docking.html` locally. Select **Next** or use the arrow keys to visit the 24 recorded hits. At hit 5 the gap has fallen to 4 and the movement limit drops from 0.5 to 0.25. The source panel highlights the statement about to execute. The variables panel shows values before that statement, with changes since the preceding hit.

The arguments after the script are the one-based source line, step count, optional report path for `--inspect`, then the script inputs. In this example the final `6` is the destination. The report embeds source and variable values. Review it before sharing.

`--debug` prints one result per step on stdout and one JSON snapshot per hit on stderr. Use line `0` for runtime error locations and a script call stack without variable capture. See the [debugging API and limits](docs/runtime.md#script-debugging).

### Follow multiple lines on main

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --inspect samples/scripts/docking.obr 12,14 6 pair.html 6
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --inspect samples/scripts/docking.obr all 6 steps.html 6
```

Open `pair.html` to compare the gap calculation with the position update across 48 hits. Open `steps.html` to follow the calls into `speed` as well. **Next** advances one recorded hit. **Next tick** jumps to the first hit of the following recorded tick. **Previous tick** jumps to the first hit of the preceding recorded tick. The same selectors work with `--debug` for JSON lines.

### Branches and post-test loops

```text
let remaining = 7;
let moves = 0;
do {
    if (remaining > 4) { remaining -= 3; }
    else if (remaining > 1) { remaining -= 2; }
    else { remaining -= 1; }
    moves += 1;
} while (remaining > 0);
return moves;
```

The result is `3`. A `do` block runs at least once. `continue` goes to the condition and `break` exits immediately. End the condition with a semicolon. An `else if` chain runs only the first matching branch.

## Save a simulation and replay it

The [Drift rule](samples/scripts/drift.obr) models a buoy responding to a spring, wind and occasional gusts. Each successful session step advances a zero-based clock. A failed assertion, calculation or trace callback leaves the next tick and committed state unchanged.

| Expression | Result |
|---|---|
| `tick()` | Number of previously committed steps. Standalone runs start at zero |
| `every(60)` | 1 at ticks 0, 60, 120 and so on. The period must be a positive 32-bit integer |
| `random(7)` | Repeatable number in [0, 1) for the current tick and signed 32-bit seed |
| `chance(0.8, 3)` | 1 when `random(3)` is below 0.8, otherwise 0 |

A seed selects a stream. Calling `random(7)` twice in one step gives the same value. Use different seeds for separate effects. These helpers are for simulations. Existing script functions and host bindings with the same names take precedence.

After a Release build, run these commands from the repository root. Choose fresh filenames for each output. The first command prints ticks 0 through 239 and saves the state. The second starts a new process at tick 240 and runs another 240 steps.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --save-steps samples/scripts/drift.obr 240 halfway.obc
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --resume-steps samples/scripts/drift.obr 240 halfway.obc finish.obc
```

For scripts with inputs, append the numbers after the output filename. Keep the script text unchanged between runs. A checkpoint contains persistent numeric values and the next tick. The host supplies future inputs and callbacks.

### Verify a replay over UDP

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --replay samples/scripts/drift.obr buoy.png
```

This demo requires a rule with no inputs and a result representable as a finite float. It compares the restored second half against an uninterrupted run, sends the positions over local UDP, checks each receipt and plots all 480 received heights. See [checkpoint format](docs/runtime.md#session-checkpoints) and [UDP receipts](docs/runtime.md#snapshot-receipts) for limits.

## Generate arrays and sample a color palette

Build a fixed-size array from a sequence of indices or transform an existing array. The [Prism example](samples/scripts/prism.obr) uses both forms to build a wave, then samples the wave to draw ribbons.

```text
let positions = [for i in range(5): i / 4];
let squares = [for x in positions: x * x];
assert(sample(squares, 0.5) == 0.25);
return sample(squares, 0.75);
```

The result is `0.5625`. The comprehension index stays local to its expression. Use a positive literal count up to 10,000 for `range(n)` in a comprehension. An ordinary `for (i in range(n))` loop also accepts a computed upper bound. Each generated element costs one iteration from the shared loop budget.

| Function | How coordinates work |
|---|---|
| `sample(values, t)` | Interpolates between numbers. Zero selects the first value and one selects the last. Values outside this interval clamp to an endpoint |
| `sampleLoop(values, t)` | Wraps every unit, including negative positions, with a final segment from the last value back to the first |
| `gradient(colors, t)` | Samples packed RGBA stops using the same clamped coordinates as `sample` and blends in linear light |

### Cache a generated texture

After building Release, run the following commands in PowerShell from the repository root. The first invocation writes an OpenBRUTAL texture archive. The second verifies and reuses it.

```powershell
$project = 'samples/OpenBrutal.Playground'
$rule = 'samples/scripts/prism.obr'
dotnet run --project $project -c Release --no-build -- --bake-texture $rule artifacts/textures
$result = dotnet run --project $project -c Release --no-build -- --bake-texture $rule artifacts/textures
$archive = $result -replace '^(Built|Reused) ', ''
dotnet run --project $project -c Release --no-build -- --extract-texture $archive prism.png
dotnet run --project $project -c Release --no-build -- --extract-texture $archive small.png 2
```

Choose unused PNG filenames. Level zero is 512 × 512. Level two is 128 × 128. The archive holds all ten levels, so extracting another size needs no script or GPU. Change one palette entry and bake again to get a different cache entry. See the [texture archive specification](docs/specifications/texture-archive.md) for the file layout and cache rules.

## Named arguments and default values

Use names when several numbers have different meanings. This rule calculates the height of a peak. The first call uses the default radius, and the second supplies both arguments by name.

```text
fn peak(distance, radius = 0.5, height = 1) {
    return height * saturate(1 - distance / radius);
}
let first = peak(0.25, height: 2);
let second = peak(radius: 1, distance: 0.25);
return first + second;
```

The result is `1.75`. Both block functions and expression functions accept defaults. Required parameters come first. Defaults can be signed numeric literals, hexadecimal integers or booleans. Positional arguments must precede named ones. Names are case-sensitive. The parser rejects missing required arguments, unknown labels and duplicate assignments. Argument expressions run once in written order. Built-ins and host callbacks still take positional arguments.

## Build a 3D island from a script

![Summit island rendered from a baked mesh with Vulkan](docs/gallery/summit.png)

```mermaid
flowchart LR
    A["summit.obr"] --> B["Bake mesh on CPU"]
    B --> C["summit.obm"]
    C --> D["Render with Vulkan"]
    D --> E["summit.png"]
```

Keep the baked file to render the same geometry again. If you change the terrain formula, bake a new mesh before comparing the two renders.

The [Summit rule](samples/scripts/summit.obr) combines four peaks with three scales of noise. It takes normalized coordinates `u` and `v` and returns elevation. The Playground samples a 193 × 193 grid, constructs an indexed surface and writes a versioned OpenBRUTAL mesh. The first command needs only a Release build. The second uses an offscreen Vulkan device. Choose fresh output paths.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --bake-mesh samples/scripts/summit.obr summit.obm
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --render-mesh summit.obm summit.png
```

The first command prints vertex and triangle counts plus a SHA-256 content digest. The second reads the archive independently of the script and colors the terrain by elevation. To broaden the main mountain, increase `radius: 0.52` to `radius: 0.65` in a copy of the rule and bake it again. The demo camera and palette suit heights between zero and one.

See the [mesh format and embedding guide](docs/specifications/mesh-archive.md) for storage limits and C# examples.

## Simulate a current with 3,000 particles

The [current script](samples/scripts/current.obr) uses three vortex centers and an array of indices to choose which vortices spin clockwise. The [host](samples/OpenBrutal.Playground/CurrentDemo.cs) updates particle positions in parallel, then draws trails in a consistent order. Run these commands from the repository root after a Release build. Choose unused output filenames.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --current samples/scripts/current.obr one.png 1
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --current samples/scripts/current.obr four.png 4
```

The last argument limits workers to a value between 1 and 64. Omit it to use the processor count capped at 64. Both commands use the same starting positions. Compare the PNGs, then change `let clockwise = [1];` to `let clockwise = [0, 2];` in a copy of the rule to reverse all three vortices.

Here is a smaller example of the same array syntax.

```text
let readings = [3, 7, 3, 9];
let ignored = [1, 3];
let total = 0;
for (i, value in readings) {
    if (contains(ignored, i)) { continue; }
    total += value;
}
assert(countOf(readings, 3) == 2);
assert(indexOf(readings, 9) == 3);
return total;
```

This returns `6`. Drop `i,` when you only need the value. Both loop bindings are read-only and scoped to the body. A loop reads each element when it reaches that index, so changing a later element of a mutable array affects a later iteration. Searches evaluate the target once and compare numbers exactly. All loops share the existing iteration budget.

See [ordered visits and parallel updates](docs/runtime.md#ordered-visits-and-parallel-updates) for the C# API.

## Paint a texture in OpenBRUTAL

The [Sundown sample](samples/scripts/sundown.obr) draws a mountain lake with layered noise, a sunset gradient and reflections. It needs no font or GPU. Build Release first, then run the commands below with fresh filenames.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --texture samples/scripts/sundown.obr lake.png
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --texture samples/scripts/sundown.obr lake-small.png 2
```

The first command writes a 512 × 512 sRGB PNG. The second writes level 2 at 128 × 128. Levels 0 through 9 are available. The host calls the rule once per source pixel with normalized coordinates `u` and `v`, measured from the upper left. Return one packed `0xRRGGBBAA` integer. Use `FF` for opaque alpha. A six-digit literal has no implicit alpha.

For a simple two-color sky, save this rule as `sky.obr` and substitute that filename for the sample path.

```text
input u;
input v;
let sky = mixColor(0x272057FF, 0xFF814EFF, v);
let glow = 1 - smoothstep(0.08, 0.30, distance2(u, v, 0.65, 0.45));
return over(rgba(255, 232, 160, round(glow * 255)), sky);
```

| Expression | Result |
|---|---|
| `rgb(r,g,b)`, `rgba(r,g,b,a)` | Pack whole channels from 0 to 255. RGB defaults to opaque |
| `red(c)`, `green(c)`, `blue(c)`, `alpha(c)` | Read a single byte |
| `mixColor(a,b,t)` | Blend from a to b with a weight from 0 to 1 |
| `over(source,background)` | Composite a foreground over a background |
| `luminance(c)` | Relative luminance of the RGB channels, ignoring alpha |

Hexadecimal literals accept one to eight digits after `0x` or `0X` and work in arithmetic and `match` keys. Color functions use the same numeric values as the rest of the language. Both blending functions decode sRGB before combining colors, weight by alpha and return straight-alpha sRGB. Halfway between black and white is `0xBCBCBCFF`. Existing user-defined functions with these names keep precedence.

## Generate a terrain texture

The [terrain script](samples/scripts/terrain.obr) combines three scales of smooth noise with contour lines. The Playground samples the script once per pixel at the center of each texel. It maps results in [0, 1] to a fixed palette and builds ten levels from 512 × 512 to 1 × 1. The generator runs on the CPU without a graphics driver.

Run these commands from a Release build with unused output filenames. Omit the level for a comparison sheet or supply an integer from 0 through 9 for a standalone texture.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --terrain samples/scripts/terrain.obr preview.png
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --terrain samples/scripts/terrain.obr terrain.png 0
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --terrain samples/scripts/terrain.obr thumbnail.png 3
```

Try this shorter rule in a new `.obr` file for a two-tone pattern. Decrease the threshold to expand the high regions.

```text
input u;
input v;
let elevation = noise2(6 * u, 6 * v);
return step(0.55, elevation);
```

| Function | Result |
|---|---|
| `noise2(x, y)` | Smooth two-dimensional value noise between 0 and 1, repeating every 65,536 cells per axis |
| `fract(x)` | Fractional part relative to the floor, so `fract(-1.25)` is 0.75 |
| `saturate(x)` | Value clamped to [0, 1] |
| `step(edge, x)` | 0 below the edge and 1 at or above it |
| `smoothstep(low, high, x)` | Smooth cubic transition from 0 to 1 with `low < high` |

Existing script functions and host bindings with these names take precedence. To use smaller levels on the GPU, pass `texture.WithMipmaps()` to the scene renderer. See [texture storage and sampling](docs/specifications/persistent-renderer.md#texture-storage-and-sampling).

## Launch a disk through a ricochet arena

Run the [ricochet script](samples/scripts/ricochet.obr) from the repository root after building Release. Use a fresh PNG filename.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --ricochet samples/scripts/ricochet.obr ricochet.png
```

The disk travels 6 meters per step. Each wall is only 5 centimeters thick. The [host](samples/OpenBrutal.Playground/RicochetDemo.cs) enables continuous detection, records each impact time and normal impulse, then draws the path between impacts. The open ring marks the launch, orange dots mark impacts and the solid mint disk marks the final position.

The script computes launch velocity with a rotation. The host requests the horizontal component first and the vertical component second.

```text
input component;
let angle = radians(25);
let vx = rotateX(120, 0, angle);
let vy = rotateY(120, 0, angle);
return component == 0 ? vx : vy;
```

Change `radians(25)` to `radians(26)` in the sample and rerun with another filename. One degree is enough to miss the round bumper. Use `--trace samples/scripts/ricochet.obr 0` to inspect the horizontal velocity and squared speed. Existing script functions and host bindings take precedence over the seven geometry helpers.

See [continuous disk motion](docs/runtime.md#continuous-disk-motion) for queries, impact history and limits.

## Run a scripted pendulum

The [pendulum rule](samples/scripts/pendulum.obr) returns a horizontal impulse for each simulation tick. After the Release build, run these commands from the repository root. Choose fresh output filenames each time.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --trace samples/scripts/pendulum.obr 0
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --pendulum samples/scripts/pendulum.obr pendulum.csv pendulum.png
```

The first command prints `2.5` on stdout and a JSON record on stderr with the line number, label and value. Try tick `1` for a quiet frame or `180` for the second kick. Use `--trace` with any numeric script that accepts positional inputs.

```text
input tick;
assert(tick >= 0, "tick must be nonnegative");
let kick = match(tick) { 0: 2.5, 180: -1, 360: 1.5, _: 0 };
if (kick != 0) { trace("kick", kick); }
return kick;
```

The second command runs a 1 kg bob on a 2 m rod for 720 ticks at 120 Hz. The PNG plots horizontal position in meters against tick number. Each CSV row records the tick, impulse in N·s, post-step coordinates and signed length error in meters. Change `180: -1` to `180: 0` and rerun with new filenames to see how the second kick changes the swing.

See [distance joints and script diagnostics](docs/runtime.md#distance-joints) for the embedding API and solver limits.

## Embed a script

From an existing .NET 10 application, add a project reference. Adjust the relative path to point to your checkout.

```sh
dotnet add reference ../OpenBRUTAL/src/OpenBrutal.Scripting/OpenBrutal.Scripting.csproj
```

Parse once when loading a level. Reuse the program for multiple entities. Ordinary Run and RunNamed calls get fresh variables. Reuse the input array to avoid a new argument array per call. See the [benchmark](docs/runtime.md#script-benchmark) before using scripts in a tight loop.

```csharp
using OpenBrutal.Scripting;

var program = BrutalScript.Parse("""
    input baseSpeed;
    input stamina;
    fn multiplier(s) = lerp(0.5, 1, clamp(s, 0, 1));
    return baseSpeed * multiplier(stamina);
    """);

Console.WriteLine(program.Run(12, 1));   // 12
Console.WriteLine(program.Run(12, 0.5)); // 9
```

For file-based rules, pass `File.ReadAllText(path)` to `Parse`. Validate a replacement program before swapping it into a running game. Syntax errors throw `FormatException` with a line and column. Invalid inputs throw `ArgumentException`. Non-finite arithmetic throws `ArithmeticException`. Execution limits throw `InvalidOperationException`.

When the caller knows names instead of order, use `RunNamed`. Every declared input must appear exactly once with its original spelling.

```csharp
using OpenBrutal.Scripting;

var route = BrutalScript.Parse(File.ReadAllText("samples/scripts/route.obr"));
double height = route.RunNamed(new Dictionary<string, double>
{
    ["duration"] = 120,
    ["tick"] = 60
});
Console.WriteLine(height); // 5
```

### Step a script from C#

Create one session per moving entity. Pass new inputs on each tick. `GetState` reads a committed scalar or one element of an array.

```csharp
using OpenBrutal.Scripting;

var movement = BrutalScript.Parse(File.ReadAllText("samples/scripts/steering.obr"));
var vehicle = movement.CreateSession();
vehicle.Step([1, 0, 0]);
double speed = vehicle.StepNamed(new Dictionary<string, double>
{
    ["horizontal"] = 1, ["vertical"] = 0, ["brake"] = 0
});
Console.WriteLine(speed); // 24
Console.WriteLine(vehicle.GetState("position", 0));
vehicle.Reset();
```

See [session semantics](docs/runtime.md#script-sessions) for thread safety and initialization.

### Register a C# function

Supply a name, argument count and synchronous callback when parsing the script. Only registered functions are visible to that program. An unknown function or incorrect argument count fails during parsing.

```csharp
using OpenBrutal.Scripting;

var pixels = new HostFunction("pixels", 1, args => args[0] * 32);
var sizeRule = BrutalScript.Parse("input meters; return pixels(meters);", pixels);
Console.WriteLine(sizeRule.Run(2.5)); // 80
```

The host owns the callback and anything it captures. Keep callbacks bounded, validate application-specific inputs and return a finite number. See the [runtime contract](docs/runtime.md#host-functions) for lifetime and concurrency requirements.

## Render scalable type

The [lettering program](samples/scripts/lettering.obr) calls `advance(i)` to read the width of each letter. It uses a range loop to calculate the starting position for each glyph. The [Playground](samples/OpenBrutal.Playground/TypeDemo.cs) draws the result into a standalone PNG. The numbers below the baseline show horizontal advances in pixels.

You can validate the script on any platform without loading a native library. `advance/1` declares one argument for the syntax check.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --check samples/scripts/lettering.obr advance/1
```

Rendering requires a trusted FreeType 2 installation and a local scalable font. Neither is bundled. The following Windows x64 example uses an existing MSYS2 UCRT64 installation. Adjust the paths to match your system.

```powershell
$env:OPENBRUTAL_FREETYPE = 'C:\msys64\ucrt64\bin\libfreetype-6.dll'
$env:PATH = "C:\msys64\ucrt64\bin;$env:PATH"
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --type samples/scripts/lettering.obr C:\Windows\Fonts\arialbd.ttf specimen.png
```

On Linux x64 with `libfreetype.so.6` and DejaVu Sans installed, run the following command.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --type samples/scripts/lettering.obr /usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf specimen.png
```

### Compare paragraph layouts

The [paragraph example](samples/scripts/paragraph.obr) scores three column widths using a single font. The host wraps the same sentence at 680, 920 and 1,200 pixels. For each line it squares the unused fraction of the column and averages those values. The script selects the lowest score. The result depends on the font.

With the Windows setup above, run the following from the repository root.

```powershell
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --paragraph samples/scripts/paragraph.obr C:\Windows\Fonts\arialbd.ttf paragraph.png
```

On Linux, substitute `/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf` for the font path. Use a new output filename on each run. To explore the rule without FreeType, supply three scores directly.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --trace samples/scripts/paragraph.obr 0.12 0.04 0.09
```

The result is `1`, the index of the middle column. Change the last score to `0.04` and the first tied index still wins. To see a different choice in the PNG, change `argmin(costs)` to `argmax(costs)` in a copy of the rule.

FreeType is optional for all other samples. See [native text setup and validation](tools/freetype/README.md).

## Inspect and play a WAV file

After running the impact demo, inspect `impact.wav` on any supported platform. The first command is silent. The second plays the clip on Windows and waits for it to finish.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --wave-info impact.wav
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --play-wave impact.wav
```

The impact file contains 48,000 stereo frames at 48 kHz. Read the [audio contract](docs/runtime.md#mixing-and-export) for accepted formats and device limitations.

## Localize messages and capture events

Reference `src/OpenBrutal.Core` for these APIs. The catalog searches the requested culture, its parents, then the invariant entry (`""`). It formats numbers using the requested culture. Use a stable key for each message.

```csharp
using System.Globalization;
using OpenBrutal.Core;

var messages = new MessageCatalog([
    new("", "score", "Score {0:F1}"),
    new("fr", "score", "Points {0:F1}")
]);
var log = new EventLog(e => Console.WriteLine($"[{e.Level}] {e.Category} / {e.Message}"));
var text = messages.Format(CultureInfo.GetCultureInfo("fr-CA"), "score", 12.5);
log.Write(LogLevel.Information, "match", text);
// [Information] match / Points 12,5
```

The sink runs synchronously on the calling thread. Synchronize shared sinks and handle sink failures in the host. `Utf8Z` provides strict UTF-8 conversion when passing text to native APIs. The caller owns the buffer.

```csharp
using OpenBrutal.Core;

Span<byte> label = stackalloc byte[64];
int bytes = Utf8Z.Write("Player 1", label); // Includes the trailing zero
Console.WriteLine(Utf8Z.Read(label[..bytes]));
```

## What works now

| Module | Implementation |
|---|---|
| Core | Checked alignment, bounded fixed-step timekeeping, compressed asset blocks, UTF-8, JSON translations and JSON Lines logging |
| Platform | Optional SDL2 software windows, queued keyboard and pointer events, RGBA frame presentation |
| Scripting | Persistent state, arrays, assertions, block functions, named inputs, callbacks, range loops and motion math |
| Text | Optional FreeType 2 rasterization, pair kerning, multiline layout and clipped RGBA compositing |
| Physics | Rotating 2D boxes and disks, friction, angular impulses, contact points, plus 3D sphere simulation |
| Audio | PCM WAV decoding, mixing, pan, gain, looping, WAV export and optional Windows playback |
| Networking | Ordered TCP snapshots, framed streams and latest-tick UDP with optional receipts |
| Diagnostics | Rolling frame statistics and terminal plots |
| Memory | Aligned native buffers, fixed-capacity bump arena, generation-checked slab pool, opt-in guarded allocations and live/peak/reserved-byte accounting |
| Collections | Growable unmanaged vector, fixed-capacity FIFO ring queue, open-addressed hash map |
| Interop | Dynamic native library loading, symbol resolution and scoped native calls |
| Mathematics | SRT transforms, quaternion rotation and axis-aligned bounding boxes/ray tests |
| Concurrency | Validated dependency DAG, dependency-driven ready queue, bounded workers, failure/cancellation propagation; wave baseline |
| ECS | Generational entities, sparse sets, fixed SoA chunks, archetype migration, filtered and ordered visits, parallel transforms and deferred component changes |
| Graphics | Versioned graph validation, typed synchronization, deferred destruction, immutable mesh/texture data, OBJ and GLB mesh import, PNG reading and writing, mesh compaction, CPU overlays, bitmap labels and trace plots |
| Vulkan | Generated ABI, persistent indexed 3D renderer, sampled textures, directional lighting, depth, frame tickets, GPU timestamps and GLFW presentation |

The Vulkan backend supports a portable Vulkan 1.0 pipeline and optional Vulkan 1.2 KHR ray queries using original GLSL compiled to SPIR-V. In addition to the scoped triangle reference, a persistent scene renderer retains the device, pipeline, geometry, texture descriptors and frame resources across submissions. It supports indexed 3D meshes, per-draw transforms, depth testing, sampled RGBA textures with optional mipmaps, directional diffuse lighting, fence-backed frame tickets, optional GPU timestamps and an optional GLFW FIFO swapchain. Linux software Vulkan and synchronization validation exercise both rendering paths. This is an experimental renderer, not a full engine or a compatibility implementation of BRUTAL.

## Run the engine examples

Run these commands from the repository root.

```sh
dotnet build OpenBrutal.sln -c Release
dotnet run --project tests/OpenBrutal.Tests -c Release --no-build
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build
dotnet run --project benchmarks/OpenBrutal.Benchmarks -c Release --no-build -- 100000
# Isolate the two-component ECS comparison at one million entities
dotnet run --project benchmarks/OpenBrutal.Benchmarks -c Release --no-build -- 1000000 --ecs-only
```

The solution contains no external NuGet package references. The test runner is a dependency-free executable (not `dotnet test`); it returns nonzero for failures. Vulkan integration is optional by default, and a missing loader/device is reported rather than treated as successful rendering. Set `OPENBRUTAL_REQUIRE_VULKAN=1` to require successful native transfer and graphics readback on a configured Vulkan driver.

## Render a triangle

```sh
# Headless render and write a verified PPM screenshot
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --triangle-output triangle.ppm

# Optional desktop demo; requires GLFW 3 and a Vulkan loader/driver
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --present
```

The desktop demo polls the window, recreates the scoped renderer after resize and exits on Escape or close. On Linux install `libglfw3` and a Vulkan ICD; on Windows provide a trusted `glfw3.dll` available to the process. GLFW and driver binaries are not bundled. Set `OPENBRUTAL_REQUIRE_WSI=1` to require the opt-in native window test on a desktop or Xvfb. For strict validation, see [Vulkan rendering specification](docs/specifications/vulkan-rendering.md).

## Render a textured 3D scene

```sh
# Render rotating textured cubes and a ground plane; write a verified image
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --scene-output scene.ppm

# Persistent interactive desktop scene (Escape to close)
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --scene
```

The renderer accepts immutable mesh and texture collections at initialization, including triangulated OBJ and supported RGB/RGBA PNG files. For example:

```csharp
using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan;

var status = VulkanRuntime.SceneRenderer.TryCreate(640, 480,
    [MeshData.Cube()], [TextureData.Checker(128, 16).WithMipmaps()],
    out var renderer, out var error);
if (renderer is null)
    throw new InvalidOperationException(error ?? status.ToString());

using (renderer)
{
    var camera = SceneCamera.Perspective(new(2, 2, 3), Vector3.Zero,
        MathF.PI / 3, 640f / 480);
    var frame = new SceneFrame(camera, Vector3.Normalize(new(1, 2, 3)),
        .15f, new MeshDraw[] { new(0, 0, Matrix4x4.Identity) });
    var image = renderer.Render(frame);
    using var output = File.Create("cube.ppm");
    image.WritePpm(output);
}
```

For asynchronous offscreen rendering, submit up to the configured frame-slot count and collect their tickets. Desktop rendering retains the device when rebuilding a resized swapchain. See the [persistent renderer contract](docs/specifications/persistent-renderer.md) for supported features, synchronization and limitations.

## Explicit lifetimes

```csharp
using OpenBrutal.Memory;
using OpenBrutal.Collections;
using OpenBrutal.Concurrency;

using var arena = new NativeArena(4096);
var numbers = arena.Allocate<int>(64);
numbers.Fill(7);

using var queue = new NativeRingQueue<int>(16);
queue.TryEnqueue(numbers[0]);
queue.TryDequeue(out int value);

var graph = new JobGraph([
    new Job("prepare", _ => ValueTask.CompletedTask),
    new Job("simulate", _ => ValueTask.CompletedTask, "prepare")
]);
await graph.RunAsync(maxConcurrency: 4);
```

Never retain an arena or buffer span beyond its owner's lifetime, reset or growth; do not share mutation across threads without synchronization. See [memory contract](docs/specifications/memory.md).

## Troubleshooting

| Symptom | What to check |
|---|---|
| SDK resolution failed | Run `dotnet --list-sdks` and compare with [global.json](global.json). Install the SDK, including the build tools. |
| A sample cannot start with `--no-build` | Build the solution in Release from the same checkout. For build-server issues try `dotnet build OpenBrutal.sln -c Release -m:1 -p:UseSharedCompilation=false`. |
| Script reports an unexpected name | Check declaration order, spelling, the terminating semicolon and the line and column in the error. |
| Script reports missing inputs | Supply exactly one number for each `input`, in order. Use a period for decimals. |
| Script exits with an error | Exit 2 means the script path is missing. Exit 1 indicates a file, parse, input or evaluation error. Read standard error. |
| Vulkan reports unavailable | Verify the loader and driver. Use `--script` for a CPU-only workflow. Desktop mode additionally needs GLFW and a display. |
| No image viewer opens the screenshot | The renderer writes binary PPM. Choose a viewer that supports Netpbm images. |

## Repository guide

| Path | Contents |
|---|---|
| [src](src) | Independently referenceable library projects |
| [samples](samples) | Playground command line and runnable script examples |
| [tests](tests/OpenBrutal.Tests) | Executable correctness tests, randomized models and optional native checks |
| [benchmarks](benchmarks) | Workloads for local performance comparisons |
| [docs](docs) | Contracts, research notes and validation records |
| [tools/vulkan](tools/vulkan) | Registry generation and ABI verification tools |
| [docs/brand](docs/brand) | Banner and scalable project mark |

## Citing OpenBRUTAL

> OpenBRUTAL contributors (2026). *OpenBRUTAL* (version 0.1.0-alpha.5-dev) [Computer software]. [GitHub](https://github.com/theworker02/OpenBRUTAL).

Download [BibTeX](CITATION.bib) or use the [Citation File Format metadata](CITATION.cff). For a development build, append the result of `git rev-parse HEAD` to identify the exact revision. For published builds, cite the specific release you ran. The [original BRUTAL project](https://github.com/ahwootech/BRUTAL) is a separate work.

## Development

### Build a distributable Playground

Run `pwsh -File tools/release/pack.ps1` from the repository root with PowerShell 7 and the .NET 10 SDK. The script reads the version from `Directory.Build.props` and publishes a framework-dependent build. It includes the scripts, sample configuration, license, notices and a [quick-start guide](tools/release/START-HERE.md).

The script extracts the ZIP into a fresh directory and checks the health calculation, HTML recorder, pathfinding demo, Relay loopback simulation, Lumen render, Horizon renderer and texture generator. After all checks pass, it copies the ZIP into `artifacts/release` and prints its SHA-256 digest. Pass `-OutputDirectory` to place it elsewhere. Intermediate files stay under the ignored `artifacts` directory. Windows and Linux CI run the same packaging checks.

### Work on the framework

- [Architecture](ARCHITECTURE.md)
- [Current validation evidence](docs/VALIDATION.md)
- [Reproducible Vulkan binding generation and ABI checks](tools/vulkan/README.md)
- [Roadmap and acceptance criteria](ROADMAP.md)
- [Research agenda](docs/research/agenda.md)
- [Compatibility policy](COMPATIBILITY.md)
- [Contributing](CONTRIBUTING.md)
- [Governance](GOVERNANCE.md)
- [Security](SECURITY.md)
- [License](LICENSE)

OpenBRUTAL's independent source is released under Apache License 2.0. References to BRUTAL are descriptive and do not imply affiliation or endorsement.
