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

## Verification

Run the independent behavior tests on Windows or Linux. To check public sample source separately, point PowerShell at a local upstream sample directory. The script builds each file in a temporary project, replacing file-based package and property directives with project settings. It prints the temporary path and never executes the samples. No upstream files are shipped.

```powershell
dotnet run --project tests/OpenBrutal.Contracts -c Release
pwsh -File tools/compatibility/Test-Samples.ps1 -HelloDirectory ../BRUTAL/samples/Hello
```

A successful compile checks only the expressions used by that sample. It does not verify output equivalence, allocation behavior, complete overloads, native ABI, package substitution or other versions.
