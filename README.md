![OpenBRUTAL](docs/brand/banner.png)

# OpenBRUTAL · Lua 5.4

[Modern C# edition](https://github.com/theworker02/OpenBRUTAL/tree/main) · [Rust](https://github.com/theworker02/OpenBRUTAL/tree/rust) · [C++](https://github.com/theworker02/OpenBRUTAL/tree/cpp) · [Lua](https://github.com/theworker02/OpenBRUTAL/tree/lua) · [Apache-2.0](LICENSE)

This experimental port implements the numeric script runtime, a fixed-step disk simulation, SVG output and the compact OBQ1 snapshot codec in Lua 5.4. It runs independently of .NET. The [modern edition](https://github.com/theworker02/OpenBRUTAL/tree/main) remains the reference for feature coverage.

![Three simulated disks and their recorded motion](preview.svg)

## Run a script

Install Lua 5.4 with 64-bit integers and double-precision numbers. Run these commands from the repository root. The first example prints 70. The second creates a local SVG that opens in a browser.

~~~sh
git clone --single-branch --branch lua https://github.com/theworker02/OpenBRUTAL.git OpenBRUTAL-lua
cd OpenBRUTAL-lua
lua main.lua --script samples/health.obr 100 40 0.25
lua main.lua --scene samples/photon.obr 360 replay.svg
~~~

No LuaRocks packages are required. OBQ1 ticks use all 64 bits of a signed Lua integer. Values with bit 63 set display as negative and round-trip unchanged.

## Embed the evaluator

Use `require("openbrutal").compile(source)({100, 40, 0.25})` with the text of [health.obr](samples/health.obr). The library, simulation and snapshot codec live in `openbrutal.lua`, `physics.lua` and `snapshot.lua`.

~~~text
input health;
input damage;
input armor;
fn absorbed(hit, resistance) = hit * clamp(resistance, 0, 1);
let taken = damage - absorbed(damage, armor);
return max(0, health - max(0, taken));
~~~

Inputs follow declaration order. Each run starts fresh. Try changing armor to 0.5 to get 80. The [camera](samples/camera.obr) uses an expression function. The [recovery](samples/regeneration.obr) sample uses a counted loop, and [waypoints](samples/route.obr) combines block functions with indexed arrays.

The evaluator accepts decimal numbers, # comments, let, const, scalar inputs, arithmetic, comparisons, short-circuit logic, ternaries, zero-based numeric arrays, len, if/else, repeat and return. Functions take positional numeric arguments. Built-ins include clamp, lerp, min, max, sin, cos, floor, sqrt, abs, pow, pingPong, decay, hermite, smootherstep, remapClamped, halton, tileEdge and checker2.

Use trusted scripts. Evaluation is bounded to 100,000 token reads and 10,000 iterations per repeat. These limits are not a security sandbox. The evaluator skips untaken blocks and may report a syntax error only when a path executes.

## Simulate and inspect

The scene runner calls a script with the zero-based disk index and elapsed seconds at 120 Hz. Its return value changes horizontal speed by up to four pixels per second each tick. Equal-mass disks use normal impulses with 0.92 restitution and position correction. Wall restitution is 0.94. The renderer records trails every third tick and draws the final positions. Run from 0 through 3,600 ticks. [photon.obr](samples/photon.obr) and [radiance.obr](samples/radiance.obr) both work as controllers.

This scene is a shared port demonstration. It does not reproduce the main branch's full Photon renderer. The solver uses discrete contact tests, so very fast bodies can tunnel.

## Reuse entity indices

The [index pool](pool.lua) implements the [main branch free list](https://github.com/theworker02/OpenBRUTAL/blob/829d8b1/src/OpenBrutal.Compatibility/FreeListIndexPool.cs). Allocate a zero-based ID with `add`, recycle it with `remove` and handle exhaustion without an exception using `try_add`. The most recently released ID is reused first. Call `is_free` before treating an ID as live. Reusing a slot does not preserve identity, so discard stale IDs after removal. The pool rejects double removal and protects free links against writes. Clearing resets the ID sequence and retains the logical capacity.

## Exchange snapshots

The codec uses the [C# compact snapshot format](https://github.com/theworker02/OpenBRUTAL/blob/19e5f70/src/OpenBrutal.Networking/CompactSnapshot.cs). Each datagram carries the four ASCII bytes OBQ1, a little-endian 64-bit tick and up to 74 poses. Each pose has a unique signed 32-bit ID and three signed 16-bit coordinates in units of 1/1024. Quantization rounds ties to even. Reject out-of-range coordinates before packing. The caller supplies transport and authentication.

## Verify the port

~~~sh
lua tests/run.lua
lua tests/physics.lua
lua tests/wire.lua
lua tests/pool.lua
~~~

[Reference values](tests/reference.txt) come from 30 executions of eight unchanged scripts on [main at 19e5f70](https://github.com/theworker02/OpenBRUTAL/tree/19e5f70). Tests compare numeric results within 1e-10 and cover invalid inputs, recursion, constant mutation, array bounds, a head-on collision and the 360-tick SVG. [The reference packet](tests/reference.obq) was encoded by C# with a high-bit tick, a negative ID, boundary coordinates and rounding ties. Tests check byte equality, decoding and malformed packets.

## Coverage and provenance

This is an early independent port. Outstanding work includes persistent state, named and default parameters, full syntax diagnostics, debugger tooling, asset import, native windowing, Vulkan and path tracing, 3D physics, audio, network transports and the larger engine API. Roslyn tools and C# source adapters remain specific to main. Passing the fixtures establishes compatibility only for the tested cases.

OpenBRUTAL is independent of Ahwoo. See [NOTICE](NOTICE) and [LICENSE](LICENSE). Report a discrepancy with the branch name, command, input and expected result.
