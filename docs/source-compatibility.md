# C# source compatibility

OpenBRUTAL provides an optional, independently implemented subset of the C# names used in [Ahwoo’s foundation samples](https://github.com/ahwootech/BRUTAL/tree/53e63be7a9794a5995290397ed6b5b2f5666a9d2/samples/Hello). These are ordinary .NET 10 APIs. The numeric `.obr` interpreter remains separate.

Reference `src/OpenBrutal.Compatibility/OpenBrutal.Compatibility.csproj` from a .NET 10 project. Remove the corresponding Ahwoo references to avoid ambiguous types. Keep the original namespaces. This adapter is excluded from packaging and does not claim binary compatibility.

## Stage 1 · Script regressions

Afterglow v1 uses a speed motor and channels through 13. The v2 header enables target angles, normal strength, transmission and IOR. Pin the version at the top of edited scripts. The numeric runner preserves small triangle-wave phases and interpolation endpoints.

## Stage 2 · Core and storage

| Example | Implemented surface | Boundaries |
| --- | --- | --- |
| HelloCore | Platform family, element counts, checked byte-size arithmetic, unsafe pointer indexing and offsets | Managed counts are nonnegative 32-bit integers. Caller controls pointer bounds and lifetime. |
| HelloMemory | Zeroed native spans, explicit free and disposable single-value ownership | Free the original span exactly once. Never reuse stale spans. No custom allocators. |
| HelloCollections | Ordered insertion and removal, bulk append, enumeration and writable spans over native storage | Single-owner. Reacquire spans after structural edits. |
| HelloNumerics | Integer pairs, float triples, dot, cross, length, matrices and transforms | Uses System.Numerics row-vector conventions. No promise of native layout, formatting or SIMD parity. |

## Stage 3 · Text, jobs and utilities

| Example | Implemented surface | Boundaries |
| --- | --- | --- |
| HelloStrings | UTF-8 storage, prefix checks, rune counting and growable byte builder | Managed storage, strict decoding, no allocation parity |
| HelloMaths | Half-open random floats, rectangle, disk, sphere and unit directions | Rectangle starts at the origin. Disk and sphere are centered. Seed sequences may differ. |
| HelloConcurrency | Queue `IJob.Run` work by estimated cost, execute and wait via `JobGraph` | Thread-pool tasks. Create and control on one thread. Wait before reuse. A failing worker cancels outstanding jobs. |
| HelloLocalization | Named substitutions, translation providers and fallback strings | Simple ASCII placeholder names. No pluralization, escaping or catalog tooling. |
| HelloLogging | Console configuration and default or named categories | Add `src/OpenBrutal.Compatibility.Logging/OpenBrutal.Compatibility.Logging.csproj` separately. Requires the ASP.NET Core 10 shared framework for Microsoft.Extensions.Logging. Call `LogSystem.Shutdown()` when done. |

A small consumer using the core adapter can compose the new APIs as follows.

```csharp
using Brutal.Collections;
using Brutal.Numerics;

using var points = new NativeList<float3>();
points.Add(new float3(0, 2, 1));
var offset = float4x4.CreateTranslation(3, 0, -1);
points[0] = float3.Transform(points[0], offset);
Console.WriteLine(points[0].Length());
```

## Stage 4 · GLFW

Add `src/OpenBrutal.Compatibility.Glfw/OpenBrutal.Compatibility.Glfw.csproj` and install GLFW 3 for Windows or Linux. The adapter provides `Brutal.GlfwApi` initialization, no-client-API window creation, key callbacks, event polling, close flags and termination. Use the main thread and keep one window open at a time. For Vulkan presentation, pass the wrapper’s `Native` property to the OpenBRUTAL renderer. Dispose the renderer before closing the window.

On Windows, if the desktop enlarges the requested logical client area to fit title-bar buttons, the wrapper uses a borderless window and reapplies the requested size when GLFW supports changing window attributes.

The native callback queues up to 4,096 key events between polls. The managed event runs on return from polling. Only some key codes have named enum values. The adapter reports initialization failures using a local status and message. Native GLFW error numbers, shared OpenGL contexts, fullscreen monitors, multiple simultaneous windows and macOS are outside this implementation.

## Stage 5 · Native handles and UTF-8

The core adapter exposes the public names from [Brutal.Interop](https://github.com/ahwootech/BRUTAL/tree/53e63be7a9794a5995290397ed6b5b2f5666a9d2/Brutal.Interop). Implement `Pointer` and `IsNull()` explicitly. The marker attribute alone does not generate members. This example uses a 32-bit token. Use `nint` or `nuint` for a native pointer.

```csharp
using Brutal.Interop;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

[InteropHandle]
readonly record struct TextureId(uint Pointer) : IInteropHandle<uint, TextureId>
{
    public bool IsNull() => Pointer == 0;
}

static partial class Native
{
    [LibraryImport("my_renderer", EntryPoint = "lookup")]
    [return: MarshalUsing(typeof(InteropHandleMarshaller<TextureId, uint>))]
    internal static partial TextureId Lookup([MarshalUsing(typeof(InteropStringMarshaller))] string name);
}
```

Enable unsafe compilation for LibraryImport. Handles transport values only. Their owning binding decides when to destroy them. Both string adapters borrow UTF-8 inputs only for the call, distinguish null from empty and reject embedded NUL. Returned pointers must refer to readable, NUL-terminated borrowed bytes. A null result becomes an empty string with `InteropStringMarshaller` or remains null with `InteropNullableStringMarshaller`. The adapters never free native return storage. Owned returns and string ref parameters need a separate ownership policy.

## Stage 6 · Dynamic native exports

`NativeModule.Bind<TDelegate>(symbol)` resolves an export once per module, exact symbol and delegate type. Invoke it with `binding.Invoke(fn => fn(...))`. Use only trusted libraries and delegates matching the native calling convention and parameter widths. Never save the delegate or let asynchronous work use it after the callback returns. Disposal rejects new calls, clears cached references and delays unloading until active callbacks exit.

The independent [C fixture](../tools/compatibility/interop-probe.c) covers pointer-width and 32-bit values, null and multibyte strings, the heap path, a C-to-managed callback, missing exports and concurrent disposal. On Linux, run from the repository root with the .NET 10 SDK and a C compiler.

```sh
cc -Wall -Werror -shared -fPIC tools/compatibility/interop-probe.c -o /tmp/libcontracts-interop.so
OPENBRUTAL_INTEROP_PROBE=/tmp/libcontracts-interop.so dotnet run --project tests/OpenBrutal.Contracts -c Release
```

On Windows x64, use a matching clang installation from PowerShell.

```powershell
$env:OPENBRUTAL_INTEROP_PROBE = Join-Path $env:TEMP 'contracts-interop.dll'
clang -shared -Wall -Werror tools/compatibility/interop-probe.c -o $env:OPENBRUTAL_INTEROP_PROBE
dotnet run --project tests/OpenBrutal.Contracts -c Release
```

## Remaining coverage

The nine [foundation examples](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/samples/README.md#foundations) and HelloGlfw are the current compile targets. Existing OpenBRUTAL physics, networking, rendering and audio APIs remain independent. The adapters do not cover upstream interop generation, Roslyn analyzers, full allocator and job semantics, SDL add-ons, ImGui, Jolt, Box2D, RakNet, FMOD, VMA, ShaderC, Slang, OpenGL, RenderDoc or the compressed texture packages. See [coverage](../COMPATIBILITY.md) for the wider inventory.

## Verification

Run the independent behavior tests on Windows or Linux. Set `OPENBRUTAL_REQUIRE_WSI=1` with GLFW 3 and a desktop session to include repeated initialization, polling, close requests and teardown. To check public sample source separately, point PowerShell at a local upstream sample directory. The script builds each file in a temporary project, replacing file-based package and property directives with project settings. It prints the temporary path and never executes the samples. No upstream files are shipped.

```powershell
dotnet run --project tests/OpenBrutal.Contracts -c Release
pwsh -File tools/compatibility/Test-Samples.ps1 -HelloDirectory ../BRUTAL/samples/Hello
```

A successful compile checks only the expressions used by that sample. It does not verify output equivalence, allocation behavior, complete overloads, native ABI, package substitution or other versions.
