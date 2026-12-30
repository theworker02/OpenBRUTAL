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

The core adapter exposes the public names from [Brutal.Interop](https://github.com/ahwootech/BRUTAL/tree/53e63be7a9794a5995290397ed6b5b2f5666a9d2/Brutal.Interop). Implement `Pointer` and `IsNull()` explicitly or opt into the compiler project in stage 9. This example uses a 32-bit token. Use `nint` or `nuint` for a native pointer.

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

## Stage 7 · SDL3 native video

Reference `src/OpenBrutal.Compatibility.Sdl/OpenBrutal.Compatibility.Sdl.csproj`. Install a trusted SDL3 shared library (3.2 or newer) matching your process architecture. This adapter uses generated .NET imports to call SDL3 directly. The existing OpenBrutal.Platform library continues to target SDL2. The two APIs have different event layouts and must never exchange handles.

The [HelloSdl](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/samples/Hello/HelloSdl.cs) subset supports video initialization, hidden and resizable windows, UTF-8 titles, renderer selection, VSync requests, fill rectangles, debug text, presentation and keyboard or quit events. Observe boolean results because individual drivers may decline a request. The diagnostic `Sdl.Render.ReadPixel` copies the backbuffer and is intended for occasional checks before presenting.

```csharp
using Brutal.SdlApi;

Sdl.Init.Initialize(SdlInitFlags.Video);
try
{
    using var window = Sdl.Video.CreateWindow("Preview", 640, 360, SdlWindowFlags.Resizable);
    using var renderer = window.CreateRenderer(null);
    renderer.SetRenderDrawColor(16, 24, 32, 255);
    renderer.RenderClear();
    renderer.SetRenderDrawColor(255, 255, 255, 255);
    renderer.RenderDebugText(20, 20, "OpenBRUTAL");
    renderer.RenderPresent();
}
finally { Sdl.Init.Quit(); }
```

This one-frame example exits immediately. For an interactive program, poll events and draw repeatedly until a quit or close event. Run all operations on the initializing main thread. Dispose renderers before windows. The adapter also invalidates child handles when their parent closes and ignores repeated disposal. Only handles returned by these creation methods are valid. The managed lifetime tag makes their struct layout different from the native token. Use the typed marshaller for C calls.

Set `OPENBRUTAL_REQUIRE_SDL3=1` and `SDL_VIDEO_DRIVER=dummy` for the headless contract checks. They read pixels inside and outside a rectangle, round-trip a Unicode title, push an Escape event, reject cross-thread access and exercise repeated lifetimes.

## Stage 8 · SDL3 images and fonts

The same SDL project covers [HelloSdlImage](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/samples/Hello/HelloSdlImage.cs) and [HelloSdlTtf](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/samples/Hello/HelloSdlTtf.cs). Enable unsafe blocks and put SDL3, SDL3_image and SDL3_ttf on the native library search path. Windows x64 CI tests versions 3.4.22, 3.4.10 and 3.2.2 respectively.

```csharp
using Brutal.SdlApi;
using Brutal.SdlApi.Image;
using Brutal.SdlApi.Ttf;

unsafe
{
    SdlTtf.Init();
    try
    {
        using var font = SdlTtf.OpenFont(args[0], 24);
        var text = SdlTtf.RenderTextBlended(font, "Café", 0,
            new SdlColor { r = 255, g = 200, b = 40, a = 255 });
        try { SdlImage.SavePNG(text, "caption.png"); }
        finally { Sdl.PInvoke.DestroySurface(text); }
    }
    finally { SdlTtf.Quit(); }
}
```

Pass a readable TTF path as the first argument. Keep font operations on the initializing thread. Zero selects the entire NUL-terminated string. Explicit lengths count UTF-8 bytes and should end at a character boundary. The caller owns each raw surface returned by creation, image loading or text rendering and must destroy it exactly once.

For a Windows x64 check, run `./tools/compatibility/Enable-SdlTests.ps1` in PowerShell 7 before the contract command below. It downloads and verifies three pinned archives into temporary storage and configures that session for headless testing. Set `OPENBRUTAL_FONT` to override Arial. Other hosts can provide native dependencies and set `OPENBRUTAL_REQUIRE_SDL3_MEDIA=1` and `OPENBRUTAL_FONT` themselves. Linux CI exercises the C probe but skips SDL3.

## Stage 9 · Automatic handles

In addition to the core adapter, reference the compiler project from the **consumer** project. Adjust the path relative to your project. Build with the .NET 10 SDK. The compiler project references the SDK's Roslyn assemblies directly and does not add a runtime dependency.

```xml
<ProjectReference Include="../../src/OpenBrutal.Generators/OpenBrutal.Generators.csproj"
                  OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
```

```csharp
using Brutal.Interop;

[InteropHandle]
public readonly partial record struct TextureId : IInteropHandle<uint, TextureId>;
```

This generates an init-only `Pointer`, a token constructor and a default-token `IsNull()`. Declare your own null test for other sentinels. An existing positional `Pointer` on a readonly record needs only the null test. A complete manual handle remains valid. OBG001 flags a missing or ambiguous self contract or an incomplete declaration outside the supported top-level, non-generic partial struct subset. C# checks the member signatures. Keep the explicit `MarshalUsing` declarations from stage 5. Generation supplies the managed type, and the SDK LibraryImport generator handles native calls. For header parsing use the separate tool in stage 12.

## Stage 10 · Fixed-address checks

The same compiler reference enables independent diagnostics based on the [Core attribute contracts](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/Brutal.Core/Attributes.cs). Import `Brutal.Attributes`.

```csharp
static void Consume([Fixed] object storage) { }
static void Forward([Fixed] object storage) => Consume(storage);
static void Conditional<T>([FixedWhen(nameof(T))] object storage) { }
```

OBF001 warns when an argument or returned expression lacks evidence for a fixed-address requirement. Evidence includes annotated parameters, fields, properties, method returns and marked types or interfaces. Conditional contracts can name a method or enclosing type parameter or use `typeof`. OBF002 warns about unresolved parameter names. Warnings become errors under this repository's build settings.

These checks trust annotations. They cannot pin memory, prove lifetimes, follow local aliases, check all assignments or guarantee safety across native callbacks. A local alias can trigger a warning even when safe. The IDs and coverage are specific to OpenBRUTAL. Run `dotnet run --project tests/OpenBrutal.CompilerTests -c Release` to exercise generated source and diagnostic locations in memory.

## Stage 11 · Boolean ABI

Use [Bool8](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/Brutal.Core/Types/Bool8.cs) for an 8-bit integer flag and [Bool32](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/Brutal.Core/Types/Bool32.cs) for a 32-bit flag. Both live in `Brutal` and convert implicitly to and from `bool`. Check the C header before choosing a width. These wrappers represent truth values. To preserve arbitrary flag bits use the underlying integer type instead.

```csharp
[LibraryImport("device", EntryPoint = "set_enabled")]
internal static partial Bool32 SetEnabled(Bool8 enabled);
```

Declare this method inside a partial class with the interop and Brutal namespaces imported. The built-in marshallers send zero or one and accept any nonzero return as true. No per-argument attributes are needed. Character formatting on the wrappers uses True/False. UTF-8 formatting supports lowercase with `"l"`. Import `Brutal.Extensions` for the Boolean span formatting extensions. The C fixture exercises both widths, including noncanonical true values.

## Stage 12 · C headers to native bindings

Run Python 3.10+ and Clang on the target platform. This command regenerates the [checked-in declarations](../tests/OpenBrutal.Contracts/Probe.g.cs) from the [probe header](../tools/compatibility/interop-probe.h). Append `--verify` for a read-only comparison.

```sh
python tools/compatibility/bind.py tools/compatibility/interop-probe.h tests/OpenBrutal.Contracts/Probe.g.cs ob_bool8 ob_bool32 ob_pointer ob_token ob_length ob_borrowed ob_apply ob_scale ob_layout ob_adjust ob_reverse ob_frame_size ob_frame_offset ob_frame_edit --library openbrutal_contract_fixture --class-name ProbeNative
python -B tools/compatibility/test_bind.py
```

Replace the two paths, function list, library and class name for a different header. Use a dedicated generated file as the command overwrites it. Pass `--clang PATH` to choose the compiler. The tool reads Clang's C11 syntax tree and emits only the requested declarations. The .NET SDK compiles the resulting LibraryImport methods. Consumers need unsafe compilation. Ordinary solution builds use the checked-in file without invoking Clang.

The portable fixture uses the default x64 C calling convention on Windows and Linux with standard integer widths. The mapping includes fixed-width integers, native sizes, floats, doubles, typedef aliases, raw pointers and simple callback signatures. Character pointers are byte pointers. Ownership, pinning, buffer lengths and text encoding remain the caller's responsibility. Variadic, inline, ambiguous, unprototyped and unsupported declarations fail generation. Avoid platform-dependent long, unsupported aggregates, unrecognized calling conventions and nonstandard ABI attributes. Review generated signatures against the actual library. Parsing a header cannot check its binary exports. CI checks output drift and calls all fourteen portable fixture functions, including a callback and an in-place array operation.

## Stage 13 · Local allocation lifetimes

With the stage 9 compiler reference enabled, OBL001 flags use after release and OBL002 flags repeated explicit release. These independent OpenBRUTAL rules track local `Mem.AllocZeroed<T>` spans and `new PtrOwner<T>` instances, including direct local copies. Calling `Mem.Free` on a full allocation or `Dispose` on its owner invalidates those aliases. Keep the original span for cleanup. A view created with `.Slice(...)` expires with its source.

```csharp
var owner = new PtrOwner<int>(7);
var alias = owner;
owner.Dispose();
// Console.WriteLine(alias.Value);  // OBL001
// alias.Dispose();                // OBL002
```

The analyzer intersects facts at control-flow joins. It deliberately misses a release made on only one branch. Reassignment starts a new lifetime. Loops are analyzed to a stable state. Stage 17 extends this to simple helpers, ranges and cleanup. Fields, captures, exceptional paths, automatic disposal and calls through interfaces are still outside general coverage. Complex finally edges and ref/out reassignment can drop facts. Dynamic zero lengths and untracked alias changes can produce false positives. Treat diagnostics as an aid to code review. Use try/finally or using to ensure cleanup even when no warning appears. The compiler test project checks both warning locations and safe paths.

## Stage 14 · Borrowed pointers

The adapter follows the public [Ptr](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/Brutal.Core/Pointers/Ptr.cs) and [Ptr of T](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/Brutal.Core/Pointers/PtrOfT.cs) signatures for raw pointer conversion, null tests, casting and span views. Typed offsets count elements. Untyped offsets count bytes.

```csharp
using Brutal;
using Brutal.Pointers;

int[] values = [10, 20, 30];
unsafe
{
    fixed (int* start = values)
    {
        Ptr<int> typed = start;
        Ptr raw = typed;
        typed.Offset(new ElementCount(1)).Value = 25;
        Console.WriteLine(raw.Offset(ByteSize.Of<int>()).Cast<int>().Value); // 25
    }
}
```

Keep the pointer and every derived span inside the fixed block. The adapter deliberately omits implicit conversions from managed spans and does not expose writable pointers from read-only spans. Pin managed arrays or spans explicitly. The fixed-address and lifetime analyzers cannot prove raw pointer safety. Null checks and checked address arithmetic on Offset and AsSpan cannot validate the allocation size, alignment or lifetime. A cast never allocates or transfers ownership.

## Stage 15 · C structs and unions

The stage 12 command follows records reachable from selected functions. Each becomes a nested type on the generated class. Named tags and anonymous structures with typedef names are supported. The generator uses sequential layout for structs, explicit offset zero for union members and fixed buffers for one-dimensional arrays of supported numeric primitives. Named self-referential pointers are allowed. The Clang packed attribute selects Pack = 1. Stage 18 adds selected bitfields and flexible arrays. Pragma pack overrides, field alignment overrides and anonymous embedded members are unsupported.

For example, `ProbeNative.ob_packet` contains a byte tag, an `ob_word` union overlaying a float and unsigned integer, three unsigned short codes and a native-width cookie. The native contracts compare two sizes and four offsets with the C compiler and exercise both by-value calls and returns. See [the native implementation](../tools/compatibility/interop-probe.c) and [the C# assertions](../tests/OpenBrutal.Contracts/NativeInterop.cs). Repeat these checks for each new ABI. An overlapping field does not tell you which union member is active.

## Stage 16 · Export and callback conventions

Clang's explicit cdecl and stdcall attributes select the corresponding .NET call convention. An unannotated C prototype defaults to cdecl. Callback typedefs have their own convention independent of the exported function. Keep the managed callback's UnmanagedCallersOnly attribute consistent with its generated function pointer. This example uses a self-contained header and needs no Windows SDK headers.

```sh
python tools/compatibility/bind.py tools/compatibility/windows-probe.h tests/OpenBrutal.Contracts/WindowsProbe.g.cs ob_dispatch ob_cdecl_dispatch ob_fast ob_member --library openbrutal_contract_fixture --class-name WindowsProbe --target x86_64-pc-windows-msvc
```

Both CI platforms regenerate this Windows binding with `--verify`. Only Windows calls the Windows-specific exports. Windows x64 uses a shared machine ABI. The checks exercise the declarations and reverse calls without validating x86 stack cleanup. The optional target triple selects Clang parsing for x64 Windows or Linux. It does not install target headers or change the runtime. Other calling conventions such as vectorcall and decorated x86 symbols remain unsupported.

## Stage 17 · Lifetime analysis across helper calls

The stage 9 analyzer now follows up to six ordinary static helper methods in the current C# compilation. It recognizes single-expression or single-statement methods that directly release, return or slice a parameter. Named arguments are matched by parameter position. A range view or a chain of slices borrows the allocation. Explicit release through a full alias expires these views too.

```csharp
static void Release<T>(Span<T> items) where T : unmanaged => Mem.Free(items);
static Span<int> Tail(Span<int> items) => items[1..];

var values = Mem.AllocZeroed<int>(new ElementCount(4));
var tail = Tail(values);
try { tail[0] = 7; }
finally { Release(values); }
// Reading tail[0] here triggers OBL001.
```

The analysis applies straight-line finally cleanup on normal exit. It does not model general exception flow, general conditional cleanup helpers, indirect calls outside stage 20 or recursive ownership policies. It leaves deeper call chains unknown. Use `dotnet run --project tests/OpenBrutal.CompilerTests -c Release` to check warning IDs and locations, including the depth boundary. The tests compile examples in memory and never execute the invalid memory operations.

## Stage 18 · Bitfields and flexible array members

Use the stage 12 command to regenerate the portable header. For these layouts the generator asks Clang for exact field offsets and header size on the selected x64 target. Use named C struct tags with 4-byte alignment, signed or unsigned int bitfields contained in individual 32-bit words and ordinary integer or floating fields up to four bytes. Generated properties truncate writes and sign-extend signed reads. Padding is preserved. The read-modify-write sequence is not atomic.

For a flexible member such as `uint16_t values[]`, pass the entire allocation as a byte span. The generated accessor slices from the C member offset and checks the header size, element count, multiplication and available bytes. Pass this record by pointer. The span is borrowed and expires with its backing memory.

```csharp
Span<byte> storage = stackalloc byte[sizeof(ProbeNative.ob_frame) + 6];
storage.Clear();
Span<ushort> samples = ProbeNative.ob_frame.values(storage, 3);
samples[0] = 100;
```

Use an unsafe context. Verify a native count before converting it to int. A raw pointer still needs a known allocation length. The [frame contract](../tests/OpenBrutal.Contracts/FrameContract.cs) checks native size, tail offset, signed extremes, padding, writeback and bounds. Other alignments, crossing word boundaries, anonymous tags, bitfield unions and flexible records passed by value are outside this subset.

## Stage 19 · Windows x64 receiver and callback bindings

With the explicit Windows target in stage 16, thiscall exports use CallConvThiscall with an explicit receiver pointer. For fastcall declarations and callback typedefs, the generator emits Cdecl on that target because [Windows x64 ignores the fastcall keyword](https://learn.microsoft.com/en-us/cpp/cpp/fastcall?view=msvc-170) and the CLR rejected CallConvFastcall during native testing. Use CallConvCdecl on the managed callback too. Tests pass a receiver pointing to an integer and verify callback argument order with subtraction.

This mapping only applies to Windows x64. Do not reuse the generated declarations for x86. Vectorcall, C++ member pointers, decorated exports and cross-ABI thunks remain unsupported.

## Stage 20 · Conditional ownership and local delegates

OBL001 and OBL002 now follow a direct Boolean parameter in a single if/else helper when the argument is a compile-time constant. Named arguments are supported. With an unknown condition, both branches must have the same effect on the same parameter. The same rule applies to aliases returned by a conditional expression. Call-specific results never enter the shared method cache.

```csharp
static void MaybeClose(PtrOwner<int> item, bool close)
{
    if (close) item.Dispose();
}
static void Close(PtrOwner<int> item) => item.Dispose();

var owner = new PtrOwner<int>(42);
MaybeClose(owner, false);
Action<PtrOwner<int>> release = Close;
release(owner);
// owner.Value is now expired. Calling release(owner) again triggers OBL002.
```

The analyzer follows simple local copies of a static method group and direct delegate invocation, including Invoke. It drops the target after conflicting assignments or multicast updates. Captured variables, dynamically chosen targets, reflection, arbitrary Boolean expressions and general interprocedural control flow remain unverified. A clean build cannot establish lifetime safety.

## Remaining coverage

The nine [foundation examples](https://github.com/ahwootech/BRUTAL/blob/53e63be7a9794a5995290397ed6b5b2f5666a9d2/samples/README.md#foundations) plus HelloGlfw, HelloSdl, HelloSdlImage and HelloSdlTtf are the current compile targets. Existing OpenBRUTAL physics, networking, rendering and audio APIs remain independent. The adapters do not cover full upstream generation or analyzer parity, full allocator and job semantics, the full SDL API, SDL_mixer, ImGui, Jolt, Box2D, RakNet, FMOD, VMA, ShaderC, Slang, OpenGL, RenderDoc or the compressed texture packages. See [coverage](../COMPATIBILITY.md) for the wider inventory.

## Verification

Run the independent behavior tests on Windows or Linux. Set `OPENBRUTAL_REQUIRE_WSI=1` with GLFW 3 and a desktop session to include repeated initialization, polling, close requests and teardown. To check public sample source separately, point PowerShell at a local upstream sample directory. The script builds each file in a temporary project, replacing file-based package and property directives with project settings. It prints the temporary path and never executes the samples. No upstream files are shipped.

```powershell
dotnet run --project tests/OpenBrutal.Contracts -c Release
pwsh -File tools/compatibility/Test-Samples.ps1 -HelloDirectory ../BRUTAL/samples/Hello
```

A successful compile checks only the expressions used by that sample. It does not verify output equivalence, allocation behavior, complete overloads, native ABI, package substitution or other versions.
