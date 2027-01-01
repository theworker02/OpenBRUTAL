![OpenBRUTAL](docs/brand/banner.png)

# OpenBRUTAL · Rust

[Modern C# edition](https://github.com/theworker02/OpenBRUTAL/tree/main) · [Rust](https://github.com/theworker02/OpenBRUTAL/tree/rust) · [C++](https://github.com/theworker02/OpenBRUTAL/tree/cpp) · [Lua](https://github.com/theworker02/OpenBRUTAL/tree/lua) · [Apache-2.0](LICENSE)

This experimental port implements the numeric script runtime, a fixed-step disk simulation, SVG output and the compact OBQ1 snapshot codec in Rust. It runs independently of .NET. The [modern edition](https://github.com/theworker02/OpenBRUTAL/tree/main) remains the reference for feature coverage.

![Three simulated disks and their recorded motion](preview.svg)

## Run a script

Install Rust 1.87 or newer with Cargo. Run these commands from the repository root. The first example prints 70. The second creates a local SVG that opens in a browser.

~~~sh
git clone --single-branch --branch rust https://github.com/theworker02/OpenBRUTAL.git OpenBRUTAL-rust
cd OpenBRUTAL-rust
cargo build --release --locked --offline
cargo run --quiet --release --locked --offline -- --script samples/health.obr 100 40 0.25
cargo run --quiet --release --locked --offline -- --scene samples/photon.obr 360 replay.svg
~~~

The crate has no external dependencies. Pass `u64` ticks and slices of `Pose` to `snapshot::encode`.

## Embed the evaluator

Use `openbrutal::Script::compile(source)?.run(&[100.0, 40.0, 0.25])?` with the text of [health.obr](samples/health.obr). The library, simulation and snapshot codec live in `src/lib.rs`, `src/physics.rs` and `src/snapshot.rs`.

~~~text
input health;
input damage;
input armor;
fn absorbed(hit, resistance) = hit * clamp(resistance, 0, 1);
let taken = damage - absorbed(damage, armor);
return max(0, health - max(0, taken));
~~~

Inputs follow declaration order. Single runs start fresh. A session retains state across successful steps. Try changing armor to 0.5 to get 80. The [camera](samples/camera.obr) uses an expression function. The [recovery](samples/regeneration.obr) sample uses a counted loop, and [waypoints](samples/route.obr) combines block functions with indexed arrays.

The evaluator accepts decimal numbers, # comments, let, const, scalar inputs, arithmetic, comparisons, short-circuit logic, ternaries, zero-based numeric arrays, len, if/else, repeat and return. Functions take positional numeric arguments. Built-ins include clamp, lerp, min, max, sin, cos, floor, sqrt, abs, pow, pingPong, decay, hermite, smootherstep, remapClamped, halton, tileEdge and checker2.

Use trusted scripts. Evaluation is bounded to 100,000 token reads and 10,000 iterations per repeat. These limits are not a security sandbox. The evaluator skips untaken blocks and may report a syntax error only when a path executes.

## Persistent sessions

Use the text of [docking.obr](samples/docking.obr) as `source`. A successful step commits scalar and array state. Failed steps discard their writes. Use `get` to inspect a state slot and `reset` to clear the session. Index arrays from zero, including in Lua.

```rust
let script = openbrutal::Script::compile(include_str!("../samples/docking.obr"))?;
let mut lift = script.session();
assert_eq!(lift.step(&[8.0])?, 2.0);
assert_eq!(lift.step(&[8.0])?, 4.0);
lift.reset();
```

The ports now support top-level state declarations, numeric assertions, ascending integer `for (i in range(start, end))` loops with an exclusive end, while, do/while, else if, approach, hypot and round. The loop cap is 10,000 iterations per loop. Tests cover the eight-step docking and [steering](samples/steering.obr) sequences, reset, one-time initialization and rollback.

## Pulse · UDP, sound and Vulkan

Run the [Pulse demo](pulse/README.md) to send 300 snapshots over UDP loopback, mix 24 kHz stereo impact audio and optionally render a frame or a video with FFmpeg and libplacebo. Use Rust 1.87+ and Cargo. The example uses only the standard library and this crate.

```sh
cargo run --release --offline --locked --example pulse -- 192
cargo run --release --offline --locked --example pulse -- --video
```

![Pulse Vulkan frame](pulse/preview.png)

## Simulate and inspect

The scene runner calls a script with the zero-based disk index and elapsed seconds at 120 Hz. Its return value changes horizontal speed by up to four pixels per second each tick. Equal-mass disks use normal impulses with 0.92 restitution and position correction. Wall restitution is 0.94. The renderer records trails every third tick and draws the final positions. Run from 0 through 3,600 ticks. [photon.obr](samples/photon.obr) and [radiance.obr](samples/radiance.obr) both work as controllers.

This scene is a shared port demonstration. It does not reproduce the main branch's full Photon renderer. The solver uses discrete contact tests, so very fast bodies can tunnel. Use the separate `sweep` query to find the first approaching circle contact over one relative displacement. Supply the difference of centers, the difference of displacements and the sum of radii. A hit returns the travel fraction and outward normal. Tangent and separating motion miss. The scene solver does not automatically apply the query.

## Reuse entity indices

The [index pool](src/pool.rs) implements the [main branch free list](https://github.com/theworker02/OpenBRUTAL/blob/829d8b1/src/OpenBrutal.Compatibility/FreeListIndexPool.cs). Allocate a zero-based ID with `add`, recycle it with `remove` and handle exhaustion without an exception using `try_add`. The most recently released ID is reused first. Call `is_free` before treating an ID as live. Reusing a slot does not preserve identity, so discard stale IDs after removal. The pool rejects double removal and protects free links against writes. Clearing resets the ID sequence and retains the logical capacity.

## Exchange snapshots

The codec uses the [C# compact snapshot format](https://github.com/theworker02/OpenBRUTAL/blob/19e5f70/src/OpenBrutal.Networking/CompactSnapshot.cs). Each datagram carries the four ASCII bytes OBQ1, a little-endian 64-bit tick and up to 74 poses. Each pose has a unique signed 32-bit ID and three signed 16-bit coordinates in units of 1/1024. Quantization rounds ties to even. Reject out-of-range coordinates before packing. The caller supplies transport and authentication.

## Verify the port

~~~sh
cargo test --locked --offline
~~~

[Reference values](tests/reference.txt) come from 30 executions of eight unchanged scripts on [main at 19e5f70](https://github.com/theworker02/OpenBRUTAL/tree/19e5f70). Tests compare numeric results within 1e-10 and cover invalid inputs, recursion, constant mutation, array bounds, a head-on collision and the 360-tick SVG. [The reference packet](tests/reference.obq) was encoded by C# with a high-bit tick, a negative ID, boundary coordinates and rounding ties. Tests check byte equality, decoding and malformed packets.

## Coverage and provenance

This is an early independent port. Outstanding work includes named and default parameters, full syntax diagnostics, debugger tooling, asset import, native windowing, native Vulkan and path tracing, general 3D physics, streaming audio, reliable and remote transports and the larger engine API. Roslyn tools and C# source adapters remain specific to main. Passing the fixtures establishes compatibility only for the tested cases.

OpenBRUTAL is independent of Ahwoo. See [NOTICE](NOTICE) and [LICENSE](LICENSE). Report a discrepancy with the branch name, command, input and expected result.
