![OpenBRUTAL](docs/brand/banner.png)

# OpenBRUTAL

**Build a C# game loop, tune its rules in a script, and render a scene with Vulkan.**

[Get started](#get-started) · [Write a script](#write-a-script) · [Embed in C#](#embed-a-script) · [Render a scene](#render-a-textured-3d-scene) · [Troubleshooting](#troubleshooting) · [Roadmap](ROADMAP.md)

OpenBRUTAL is a collection of independent .NET 10 libraries for games and engine development. You choose which parts to use. A game can load damage formulas from text files without initializing a graphics driver. A renderer can submit textured meshes without adopting the entity system or scheduler.

The project draws inspiration from [Ahwoo’s BRUTAL framework](https://github.com/ahwootech/BRUTAL). OpenBRUTAL has its own implementation and APIs. The **OpenBRUTAL Script** language and `.obr` format are original to this project. See the [compatibility table](COMPATIBILITY.md) for coverage and gaps.

> **Experimental alpha** · The current project version is `0.1.0-alpha.4`. The framework includes a scriptable simulation, audio, UDP snapshots, GLB import and UI controls. APIs may change. Review native memory ownership and driver requirements before deploying.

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

### Language reference

| Syntax | Behavior |
|---|---|
| `# comment` | Ignores the rest of the line |
| `let speed = 2.5;` | Declares a mutable double-precision number |
| `speed = speed + 1;` | Updates a declared variable |
| `fn square(x) = x * x;` | Defines a single-expression function |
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
| `lerp(a,b,t)` | Linear interpolation using `a + (b - a) * t`. Allows extrapolation. |

Names are case-sensitive and use ASCII letters, digits and underscores. A digit cannot start a name. Write decimals with a period. Terminate statements with a semicolon. Arithmetic operators of equal precedence associate left to right. Comparisons follow arithmetic and cannot be chained. Conditional expressions have the lowest precedence and associate right to left. Parameters cannot shadow existing globals. Declare names before use.

This first language version supports numeric expressions only. It has no strings, loops, recursion, file operations or native calls. Source length is limited to 65,536 UTF-16 code units, expression nesting to 48 levels, runtime depth to 96 and calls to 10,000 per run including built-ins. These limits are guardrails for trusted game content. Isolate untrusted workloads separately.

## Embed a script

From an existing .NET 10 application, add a project reference. Adjust the relative path to point to your checkout.

```sh
dotnet add reference ../OpenBRUTAL/src/OpenBrutal.Scripting/OpenBrutal.Scripting.csproj
```

Parse once when loading a level. Reuse the program for multiple entities. Each invocation gets fresh variables. Reuse the input array to avoid a new argument array per call. See the [benchmark](docs/runtime.md#script-benchmark) before using scripts in a tight loop.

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
| Core | Checked alignment, bounded fixed-step timekeeping, compressed asset blocks, UTF-8, localization and event logging |
| Scripting | Numeric programs with inputs, functions, mutable variables and lazy conditionals |
| Physics | Rotating 2D boxes and disks, friction, angular impulses, contact points, plus 3D sphere simulation |
| Audio | Mono voice playback into stereo buffers, pan, gain, looping and PCM WAV export |
| Networking | Bounded position snapshots and latest-tick UDP reception |
| Diagnostics | Rolling frame statistics and terminal plots |
| Memory | Aligned native buffers, fixed-capacity bump arena, generation-checked slab pool, opt-in guarded allocations and live/peak/reserved-byte accounting |
| Collections | Growable unmanaged vector, fixed-capacity FIFO ring queue, open-addressed hash map |
| Interop | Dynamic native library loading, symbol resolution and scoped native calls |
| Mathematics | SRT transforms, quaternion rotation and axis-aligned bounding boxes/ray tests |
| Concurrency | Validated dependency DAG, dependency-driven ready queue, bounded workers, failure/cancellation propagation; wave baseline |
| ECS | Generational entities, sparse sets, fixed SoA chunks and generalized archetype migration |
| Graphics | Versioned graph validation, typed synchronization, deferred destruction, immutable mesh/texture data, OBJ, PNG and GLB mesh import, mesh compaction, CPU overlay |
| Vulkan | Generated ABI, persistent indexed 3D renderer, sampled textures, directional lighting, depth, frame tickets, GPU timestamps and GLFW presentation |

The Vulkan backend runs a real Vulkan 1.0 graphics pipeline using original GLSL compiled to SPIR-V. In addition to the scoped triangle reference, a persistent scene renderer retains the device, pipeline, geometry, texture descriptors and frame resources across submissions. It supports indexed 3D meshes, per-draw transforms, depth testing, sampled RGBA textures, directional diffuse lighting, fence-backed frame tickets, optional GPU timestamps and an optional GLFW FIFO swapchain. Linux software Vulkan and synchronization validation exercise both rendering paths. This is an experimental renderer, not a full engine or a compatibility implementation of BRUTAL.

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
    [MeshData.Cube()], [TextureData.Checker(128, 16)],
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

## Development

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
