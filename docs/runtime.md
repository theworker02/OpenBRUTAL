# Simulation runtime

[Run the demo](../README.md#run-a-complete-simulation) · [Source](../samples/OpenBrutal.Playground/ImpactDemo.cs) · [Coverage](../COMPATIBILITY.md)

Each service is a separate .NET 10 project. The Playground owns the simulation loop and passes data between services. Only the demo needs all four. Callers own the lifetime of streams, sockets and output buffers.

## Rigid bodies in 2D

Use `RigidWorld2D` for rotating boxes and solid disks. Use `ParticleWorld` below for spheres or for simpler planar motion. World coordinates are measured at each center of mass. Choose consistent units such as meters, kilograms and seconds. Positive angles are counterclockwise in radians.

```csharp
using System.Numerics;
using OpenBrutal.Physics;

var scene = new RigidWorld2D();
scene.AddBox(new Motion2D(new(0, -0.5f)), new(20, 1), mass: 0);
int crate = scene.AddBox(new Motion2D(new(0, 2)), new(2, 2), mass: 3);
scene.ApplyImpulse(crate, new(6, 0), new(0, 3));
Console.WriteLine(scene[crate].AngularVelocity); // -3 radians per second

for (int i = 0; i < 240; i++)
{
    scene.Step(1f / 120, new(0, -9.81f), iterations: 16);
    foreach (var hit in scene.Contacts)
        if (hit.NormalImpulse > 1) Console.WriteLine(hit.Point);
}
```

- `AddBox` takes full width and height. `AddCircle` takes a radius. Shapes and positive masses accept values from 0.0001 to 1,000,000. Mass zero creates an obstacle that remains fixed until assigned a kinematic velocity. IDs remain stable for the lifetime of the world.
- `ApplyImpulse` at the center changes linear velocity. A world-space point away from the center can also change spin. Box inertia uses mass times the sum of squared dimensions divided by twelve. Disk inertia is half the mass times squared radius.
- Friction and restitution range from zero to one. Contacts use the geometric mean friction and lower restitution. Closing speeds at or below 0.25 units per second suppress bounce. Each step performs 1–64 velocity iterations, default 10.
- The sweep sorts bounding boxes by minimum X, then checks Y before detailed shape tests. `CandidatePairs` counts pairs passing these checks, excluding fixed pairs. Dense scenes can still require quadratic work.
- Box contacts use four separating axes and clipped incident edges. Read `Contacts` before the next step. Each pair can produce two points. Their positions describe the contact before penetration correction. The normal points from the lower ID to the higher one. Impulses accumulate over the solver passes for this step.
- The single-threaded solver uses discrete contacts by default. Fast objects can cross thin obstacles between steps. Reduce the timestep and test representative scenes. Sleeping is unsupported and bitwise results can vary across platforms. Rebuild the world after numerical overflow.

## Continuous disk motion

```csharp
var world = new RigidWorld2D();
int disk = world.AddCircle(new Motion2D(Vector2.Zero, new(100, 0)), .25f, restitution: 1);
world.AddBox(new Motion2D(new(5, 0)), new(.1f, 6), mass: 0, restitution: 1);
var prediction = world.CastCircle(Vector2.Zero, .25f, new(10, 0));
world.SetContinuous(disk);
world.Step(.1f, Vector2.Zero);
foreach (var hit in world.Impacts)
    Console.WriteLine($"{hit.Time:F3} s, obstacle {hit.Obstacle}, impulse {hit.NormalImpulse}");
```

`CastCircle(start, radius, travel)` takes a displacement. It returns the first approaching hit on a zero-mass box or circle at its current pose, or null. At a hit, `Center` is the moving disk center, `Normal` points out of the obstacle and `Fraction` lies in [0, 1]. Equal fractions favor the earlier body ID. Zero travel and separating contacts miss. Start outside obstacles for reliable results. This query leaves the world unchanged.

In the example the predicted fraction is 0.47. The disk hits at 0.047 seconds and spends the remaining 0.053 seconds moving left. Both bodies need positive restitution for a bounce. The smaller coefficient wins. Call `SetContinuous(disk, false)` to restore discrete integration.

Read `Impacts` before the next step clears it. Events are chronological across all continuous disks. The lower body ID is the disk in each dynamic pair. Each impact is reported once. Times are relative to the beginning of the step. `Contacts` describes the separate end-of-step discrete pass. The shared budget is 16 impacts times the number of continuous disks. If exhausted with time remaining, all continuous disks stop advancing for that step and `SweepLimitReached` is set. Reduce the timestep if this happens.

Enable `SetContinuous` on both disks for dynamic pair sweeps. Dynamic boxes, disks without that flag and displacement from joint corrections still use discrete handling. The sweep uses velocity after gravity for the entire step. Each segment scans the body list, so enable continuous detection selectively.

## Distance joints

```csharp
var world = new RigidWorld2D();
int peg = world.AddCircle(default, .05f, mass: 0);
int bob = world.AddCircle(new Motion2D(new(0, -2)), .15f);
int rod = world.AddDistanceJoint(peg, bob, 2);
world.ApplyImpulse(bob, new Vector2(2.5f, 0));
world.Step(1f / 120, new(0, -9.81f));
DistanceJoint2D snapshot = world.GetDistanceJoint(rod);
Console.WriteLine(snapshot.Error);
world.RemoveDistanceJoint(rod);
```

Optional `localA` and `localB` offsets rotate with each body and default to the center. The snapshot reports world-space anchors and the requested length. Positive error means stretch. Length must be between 0.0001 and 1,000,000 inclusive. Use distinct bodies with at least one movable endpoint. Removing an already absent joint returns false. Reading a removed ID throws `KeyNotFoundException`.

Linked bodies still collide. Choose a length compatible with their geometry. Coincident anchors use the positive X axis for the first correction. Chains and competing contacts can retain residual error. Use small fixed time steps and increase `iterations` for long chains. Discrete integration can damp the swing over time.

## Array comprehensions and interpolation

`let values = [for i in range(8): i * i];` allocates eight numeric slots and evaluates the body for indices 0 through 7. `const shifted = [for x in values: x + 1];` creates an independent array of the same length. Each comprehension has one local binding and may refer to earlier declarations. The destination is unavailable until the initializer ends. A `state` array initializes once per session, and reset makes the next step rebuild it.

The count in a comprehension is a literal integer from 1 through 10,000. The parser rejects a comprehension that would take total slot usage above 65,536, including its temporary binding. Nested loops and comprehensions share the iteration limit. Ordinary `range(n)` is shorthand for `range(0, n)` and may be empty.

For N elements, `sample(a,t)` maps the clamped coordinate to `t * (N - 1)`. `gradient(a,t)` uses the same mapping for packed colors. `sampleLoop(a,t)` maps the fractional part to `fract(t) * N` with wraparound. With four elements, the last value sits at 0.75 in a loop and 1 in a clamped sequence. A one-element sequence is constant. Each call evaluates the coordinate once.

## Array calculations

Pass a declared array name to `sum`, `mean`, `minOf`, `maxOf`, `argmin` or `argmax`. Each call scans the current values once, using one call from the same budget as a numeric function. Arrays are nonempty. An index result is zero-based and ties select the first occurrence. Accumulation uses double precision in element order. A nonfinite intermediate total raises an arithmetic error, including when computing a mean. Existing host bindings or declared functions of the same name take precedence.

```text
let costs = [8, 3, 3];
assert(argmin(costs) == 1);
costs[1] += 2;
assert(sum(costs) == 16);
return argmin(costs);
```

The returned index is now `2`. For an example with a renderer, see [paragraph selection](../samples/scripts/paragraph.obr).

## Script diagnostics and selection

`match(value) { -1: left, 1: right, _: idle }` evaluates its selector once. Each key is a unique finite numeric literal, optionally signed. Equality uses double precision, so use integer ticks for schedules. All branches are parsed and only the selected branch runs. A previously declared function named `match` keeps its call syntax.

```csharp
var rule = BrutalScript.Parse(File.ReadAllText("samples/scripts/pendulum.obr"));
var entries = new List<ScriptTrace>();
double impulse = rule.RunTraced([0], entries.Add);
var session = rule.CreateSession();
double next = session.Step([180], entries.Add);
```

Trace labels and optional assertion messages accept up to 256 UTF-16 code units without control characters. Escape a quote with `"` and a backslash with `\`. These literals are confined to diagnostics. Trace statements always evaluate their argument and consume a separate budget of 10,000 per run or step. A listener receives the one-based line, label and numeric value synchronously. Exceptions abort the step before state commits. Previously delivered events and other external effects remain visible.

## Physics and rules

Create a `ParticleWorld(planar: true)` for the XY plane or omit the flag for three dimensions. `Add` returns an index stable for the lifetime of that world. An inverse mass of zero makes a stationary obstacle. Use finite, moderately scaled coordinates, positive radii and restitution in [0, 1].

```csharp
using System.Numerics;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;

var world = new ParticleWorld(planar: true);
world.Add(new Particle(-Vector3.UnitX * 2, Vector3.UnitX * 2, 0.5f, 1, 1));
world.Add(new Particle(Vector3.Zero, Vector3.Zero, 0.5f, 0, 1));
var rule = BrutalScript.Parse("input hp; input j; return j < 1 ? hp : max(0, hp - j*j);");
double hp = 100;
for (int tick = 0; tick < 60; tick++)
{
    world.Step(1f / 60, Vector3.Zero);
    foreach (var hit in world.Contacts)
        hp = rule.Run(hp, hit.Impulse);
}
Console.WriteLine(hp); // 84
```

The solver updates velocity before position and visits each pair once in insertion order. It separates overlaps by inverse mass and uses the smaller restitution. The contact list is replaced each step. Read contacts immediately. A separating overlap can generate a zero impulse. Coincident centers use the X axis. The work grows quadratically with body count. Use small steps and modest populations. Fast objects can tunnel. There is no angular motion, friction, continuous collision detection or joint solver. Recreate the world after numerical overflow as a failed step can leave earlier bodies updated.

## Scripted component updates

The [recovery sample](../samples/OpenBrutal.Playground/RecoveryDemo.cs) reads the order of `BrutalScript.InputNames` before it supplies component values. Each `Run` starts with independent slots and loop and function budgets. The script sees numbers only. The host decides which changes to apply.

Use `ComponentFilter.All.With<Active>().Without<Paused>()` with either `Visit<T>` or `Visit<T,U>`. Filters are immutable. Each world matches the requested types against its own archetypes. An unknown required component matches nothing. An unknown excluded component has no effect.

Record `Set`, `Remove` and `Destroy` through `world.CreateCommandBuffer()` while iterating. After the visitor returns, call `Playback()`. The buffer is single-threaded and tied to the creating world. It captures values by copy and allocates an action per command. Destruction prevents further commands for that entity. Playback validates all generations before applying any change. A failed preflight leaves the queue intact for inspection or `Clear()`. Once application begins, the queue is cleared even on failure. A later allocation error can leave earlier changes applied.

## Ordered visits and parallel updates

```csharp
var world = new ArchetypeWorld();
var entity = world.Create();
world.Set(entity, 5);
var active = ComponentFilter.All.Without<bool>();
int updated = world.TransformParallel<int>((e, value) => value + 1, 4, active);
world.VisitOrdered<int>((ArchetypeWorld.Entity e, ref int value) =>
{
    Console.WriteLine($"Slot {e.Slot} holds {value}");
}, active);
```

`VisitOrdered<T>` scans live entities by ascending slot, independent of component migration or chunk compaction. Recycling a slot puts the new generation at that position. This is not creation-time ordering. The callback edits components directly. Edits made before an exception remain visible. Use a command buffer for structural changes after the visit.

`TransformParallel<T>` returns the number of matching components. Its second argument is a positive concurrency limit. Supply an optional filter and `cancellationToken`. Each worker receives a handle and a copy of its component. Workers can call `TryGet` to read the unchanged world. Writes, nested visits and command playback are rejected. Keep command buffers and non-thread-safe callbacks out of worker code.

The owner must exclude unrelated concurrent access until the method returns. Computation order is unspecified. Results commit in slot order only after successful completion and a final cancellation check. Cancellation during commit cannot interrupt that commit. A worker exception normally surfaces as `AggregateException`. Failure during computation discards staged component values. External effects cannot be rolled back.

The ordered scan costs time proportional to allocated slots, including holes. Parallel transforms also allocate row references and result storage proportional to matches. Prefer ordinary chunk visitors for small updates that do not require ordering. The [current demo](../samples/OpenBrutal.Playground/CurrentDemo.cs) separates independent computation from order-sensitive compositing.

## Resource files and logs

`MessageCatalog.ReadJson` loads a trusted UTF-8 resource stream with one object per culture. Each key maps to a .NET composite format string. See [recovery.json](../samples/OpenBrutal.Playground/recovery.json) for the invariant and French entries. A missing key falls back through parent cultures to the empty culture name. Duplicate culture or message keys and malformed templates are errors.

`EventLog.JsonLines` writes UTF-8 records with timestamp, level, category, message and optional exception type. Each logger synchronizes writes and flushes every event. Exception text and stack traces are omitted. Keep sensitive data out of the message field. The caller owns both streams. A flush does not guarantee persistence after a power failure.

## Mixing and export

`StereoMixer.Play` copies finite mono samples in [-1, 1] and returns a handle for `Stop`. It accepts gain from zero to one and pan from -1 (left) to 1 (right). Each `Mix` call replaces an even-length span with interleaved stereo samples. Voices carry their cursor across calls. The mixer sums before clipping. Use the same sample rate for every voice. `WriteWave` writes 16-bit stereo PCM at the supplied sample rate and leaves the stream open. The host supplies resampling.

`PcmClip.ReadWave` reads [RIFF/WAVE](https://learn.microsoft.com/en-us/windows/win32/xaudio2/resource-interchange-file-format--riff-) PCM with 8-bit unsigned or 16-bit signed samples, one or two channels and sample rates from 1 to 384,000 Hz. The decoder accepts files up to 32 MiB and 8 million frames, skips padded ancillary chunks and rejects incomplete frames. Mono samples are duplicated into left and right channels. `ToMono()` averages each stereo pair for `StereoMixer.Play`.

`WindowsAudio.Supports` uses a [format query](https://learn.microsoft.com/en-us/windows/win32/api/mmeapi/nf-mmeapi-waveoutopen) without opening the output device. `TryPlay` re-encodes stereo floats to PCM16, keeps the buffer alive throughout the synchronous Windows multimedia call and returns false when the platform or device is unavailable. Use it for short sounds off the simulation thread. It does not change system volume. There is no streaming device backend.

## Arrays and function calls

Array lengths are fixed by nonempty literal initializers or comprehensions. The built-in `len` is a compile-time constant and consumes no runtime calls. Array elements occupy consecutive numeric slots. Each index is checked before conversion and access. Negative, fractional and out-of-range values throw `ArgumentOutOfRangeException`. An unindexed array cannot be assigned, passed to a function or returned. Initializers execute each time their declaration is reached.

Functions bind only to earlier declarations, so there are no call cycles. Each block function owns a separate range of slots per run. The same function can appear in its own call arguments because the arguments finish before the outer call starts. Local declarations reinitialize on entry. Both function styles share the run's loop and call budgets.

## Script debugging

```csharp
var source = File.ReadAllText("samples/scripts/docking.obr");
var rule = BrutalScript.ParseDebug(source, 14, pause =>
{
    double gap = pause.Variables["gap"][0];
    if (gap <= 1) Console.WriteLine($"Tick {pause.Tick}, gap {gap}");
});
var session = rule.CreateSession();
for (int i = 0; i < 6; i++) session.Step([6]);
```

`ParseDebug` accepts one line per compiled program. Use `BrutalScript.ParseBreakpoints(source, [12, 14], hits.Add)` for multiple lines or `BrutalScript.ParseStepping(source, hits.Add)` for every reached statement site. Repeated line numbers select one set of sites. Empty selections, nonpositive numbers and lines without executable sites fail during compilation. Array query elements are expressions and do not create additional statement sites. The callback is synchronous. It can inspect the snapshot, wait for a host signal or throw to abort the step. Use a separate callback or synchronization for concurrent runs. The CLI records hits and continues automatically. The HTML viewer replays that recording offline.

Locations use one-based lines and columns. A breakpoint fires before each reached statement starting on that line. A loop header fires on entry. Select a statement inside its body to capture each iteration. Expression functions use their declaration line, block functions use their body statements, and `state` initializers run only during initialization. Comments and input declarations alone are not breakpoint sites.

Snapshots include visible globals, parameters, loop bindings and block locals. Scalars use one-element arrays. Values are detached copies, so a callback cannot edit script storage through the snapshot. Capture is limited to 65,536 compiled bindings across all selected sites and one million units per step, charging one unit per hit and per copied number. HTML reports accept up to 2,000 hits and 100,000 numbers. A report needs at least one hit.

Use `BrutalScript.ParseDebug(source)` to collect fault locations only. `ScriptRuntimeException` preserves the underlying exception in `InnerException` and reports the tick and innermost statement first in `Frames`. Each caller contributes its enclosing statement, so columns point to statement starts. Ordinary `Parse` keeps the original exception types. Both modes can exchange session checkpoints when source and bindings match.

## Session checkpoints

```csharp
var source = File.ReadAllText("samples/scripts/drift.obr");
var session = BrutalScript.Parse(source).CreateSession();
for (int i = 0; i < 240; i++) session.Step([]);
byte[] checkpoint = session.Save();
var restored = BrutalScript.Parse(source).CreateSession();
restored.Restore(checkpoint);
double next = restored.Step([]); // tick 240
```

`Steps` counts successful commits. The first step uses tick zero. The session stops at 2^53 committed steps to keep tick values exact in double precision. `Reset()` clears state and the clock. `Save()` requires a successful step and returns independent bytes. `Restore` validates the complete record before swapping buffers. Concurrent and reentrant session operations are rejected.

OBC1 records start with four ASCII bytes, a 32-byte script identity and a little-endian signed 64-bit step count. Persistent values follow as little-endian doubles in declaration and element order. A final SHA-256 digest covers all preceding bytes. The identity covers the source text, including whitespace and line endings, and host names and arities in ordinal name order. A digest detects corruption but does not authenticate the sender.

Keep the same runtime, callback implementations and future inputs for repeatable playback. The checkpoint excludes temporary variables, host state, trace output and network connections. Random samples depend only on tick and seed. Restoring a checkpoint therefore needs no separate random generator state. The CLI accepts up to 10,000 steps per invocation and limits checkpoint input to 2 MiB.

## Script sessions

`CreateSession()` creates an independent instance of a parsed program. `Step` takes a span of positional inputs. `StepNamed` accepts the same names as `RunNamed`. Each step has a fresh loop and call budget. Ordinary `Run` and `RunNamed` calls are still stateless.

Declare a scalar or nonempty array using `state` before the first top-level control block. Initializers can refer to inputs and earlier declarations. A successful first step stores those values with any subsequent mutations. Later steps skip state initializers and rerun ordinary declarations. `GetState(name, index)` reads the last successful value, defaulting to index zero. `Reset` discards all stored values. Reading before a successful step is an error.

The session keeps two slot arrays. It copies committed state into the working array, executes, then swaps the arrays only on success. Early returns commit. Assertions, exceptions and budget exhaustion leave the last committed values unchanged. This does not undo external work by host callbacks. The first step after an initialization failure retries the initializers. Overlapping or reentrant operations on a session are rejected. Give concurrent entities separate sessions and ensure shared callbacks are thread-safe.

`assert(expression);` reports its script line when the expression evaluates to zero. `approach(value, target, maximumChange)` clamps the change without overshooting. `hypot(x, y)` computes a vector length. `round` rounds midpoint ties to the nearest even number, and `sign` returns −1, 0 or 1. The [steering example](../samples/scripts/steering.obr) uses all but sign. See [SDL2 integration](../tools/sdl2/README.md) for the interactive host.

## Host functions

`BrutalScript.Parse(source, bindings)` fixes the available callbacks when parsing. Each `HostFunction` names one function with 0–64 numeric arguments. Names use the same identifier rules as scripts. Duplicate names, reserved keywords, `len` and the fixed arithmetic built-ins listed in `Parser.Arity` are rejected. A host binding can override optional functions such as `radians` or `sum`. Arguments are evaluated in order. A short-circuited expression never invokes the callback. The callback sees a borrowed `ReadOnlySpan<double>` valid only for its synchronous invocation. The parser retains the callback delegate for the program lifetime.

The host must keep captured resources valid and synchronize any mutable state when running a parsed program concurrently. Exceptions propagate to the caller. Non-finite callback results raise `ArithmeticException`. The script call budget counts each invocation but cannot limit callback work or prevent a callback from starting a separate run. Keep callbacks small and avoid reentry. Expose only capabilities the script should exercise.

`--check file.obr name/arity` installs a validation-only signature. Supply multiple signatures as separate arguments. This checks names and argument counts without calling the host. `--script` has no custom bindings. Use the embedding API or the specific sample host to execute a script that needs them.

## Scalable glyphs

`FreeType.Rasterize` takes a trusted library path, font bytes, requested characters and pixel size. It returns an immutable `GlyphSet`. Call `Measure` for total horizontal advance and `Draw` for a clipped line at a given baseline. Both use Unicode scalar values. Missing requested characters in the font use the face's default glyph. Passing a character omitted from the set throws before drawing. Glyphs blend over straight-alpha RGBA8 using a packed `0xRRGGBBAA` foreground. Use a separate destination buffer for each concurrent draw. See [ABI and lifecycle details](../tools/freetype/README.md).

## Snapshots

### Ordered streams

Use `SnapshotStream` when the receiver needs each record in sequence. The [route demo](../samples/OpenBrutal.Playground/RouteDemo.cs) uses two connected TCP endpoints on loopback. Each frame begins with a four-byte little-endian payload length followed by a standard OBS1 packet. The receiver validates the length before allocating. It accepts split reads, preserves repeated or decreasing ticks and returns null for EOF between frames. The sender flushes each frame.

The caller owns the underlying stream. On a full-duplex connection, one read and one write may overlap. A second concurrent operation in the same direction is rejected. Cancellation before starting leaves the stream usable. Cancellation during I/O, a truncated frame, an invalid payload or a transport error faults the wrapper. Close and replace that connection. Supply deadlines and use trusted peers. The channel has no authentication, automatic reconnect or delivery confirmation after a disconnect.

### Latest-tick UDP

Bind two `SnapshotChannel` instances to loopback port zero. Connect each to the other’s `LocalEndpoint`. Call `Send(tick, poses)` and await `ReceiveAsync(token)` with a deadline. Each receiver tracks one peer. Start a fresh channel when the tick sequence restarts.

The OBS1 datagram contains four ASCII magic bytes, an unsigned 64-bit tick, then up to 74 records with a signed 32-bit ID and three finite 32-bit floating-point coordinates. Fields use little-endian order. The packet length determines record count. Maximum size is 1,196 bytes. Receivers discard invalid packets, duplicate IDs and updates at or below the last delivered tick. UDP can lose updates. This sample transport is for trusted peers and provides no authentication, encryption, discovery or session management.

## Forge integration

### Spring control

### Afterglow steering and playback

`ApplyAngleDrive(id, target, halfLife, maxSpeed, maxTorque, seconds)` steers along the shortest angular arc. The desired speed is capped in radians per second. Actual speed changes according to the torque budget and inertia. Call before each physics step.

`TryPlayPlanarGroup(ids, poses, clock, fraction, delay, predictionHorizon)` writes up to 74 poses in ID order. If prediction is unavailable for one actor, the group holds the newest snapshot. If any requested actor is missing, it returns false and leaves the output untouched. The live demo allows up to 150 ms for queued UDP reads at shutdown.

`ApplyTrackingDrive(id, anchor, feedForward, halfLife, maxForce, seconds)` adds a correction velocity to a moving target’s velocity. With a stationary anchor and no collisions or force saturation, the position error halves every `halfLife` seconds. The demo uses a 0.65 second half-life to keep both satellites near the camera.

`ApplyVelocityDrive(id, target, maxForce, seconds)` moves the center velocity toward a world-space target. The vector impulse is limited to force times timestep, even for diagonal movement. A zero force budget preserves momentum. The drive leaves angular velocity unchanged.

`TryPlayPlanar(id, clock, fraction, delay, out pose)` samples the sender tick minus a whole-tick delay. It uses cubic interpolation when surrounding updates exist, linear interpolation over gaps of up to three ticks, then prediction up to two ticks beyond the newest packet. It holds the newest pose after longer stalls. Supply the optional `predictionHorizon` in ticks (0–2) to freeze at the prediction endpoint during a longer stall. Afterglow uses 1.5 ticks. Missing IDs or unbridgeable gaps in recorded history return false.

| Function | Result |
| --- | --- |
| `refractX(x, y, nx, ny, eta)`, `refractY(x, y, nx, ny, eta)` | Components of the normalized refracted direction. Pass incident index divided by transmitted index in (0, 100]. Both components return zero for total internal reflection. Ray and normal must be nonzero. |
| `checker2(u, v)` | Alternates 0 and 1 on a unit grid. Negative coordinates use floor rounding. |
| `tileEdge(u, v)` | Distance to the nearest grid line, from 0 to 0.5. |
| `halton(index, radix)` | Radical inverse of a nonnegative 32-bit signed integer in base 2–65,536. Use different prime bases for different dimensions. |
| `remapClamped(value, low, high, start, end)` | Map an input interval to an output interval and clamp at the endpoints. Reversed input ranges work. Equal endpoints are invalid. |

### Photon motion and live packets

`ApplyDrag(id, linearRate, angularRate, seconds)` scales linear velocity and spin independently by exp(−rate × seconds). Rates must be finite and nonnegative. Use a positive timestep and a dynamic body. Photon combines this with local thrust, spring steering and a motor.

`SnapshotChannel.SendCompact(tick, poses)` sends one OBQ1 datagram without retries. The trusted loopback demo keeps one asynchronous receive pending. `TryPredictPlanar(id, lead, out pose)` accepts 0–2 ticks of lead and uses the two newest adjacent observations. It follows the shortest angular arc. If prediction fails, use zero lead to hold the latest pose. Live playback caps catch-up at six fixed steps after a stall.

| Script function | Meaning |
| --- | --- |
| `pingPong(time, extent)` | Triangle wave from zero to extent and back. Negative time wraps. The positive extent must have a finite doubled period. |
| `decay(value, rate, seconds)` | Exponential decay with nonnegative rate and elapsed time. |

### Radiance motion

- `world.ApplyThruster(id, force, nozzle, seconds)` converts body-local force and nozzle offset to a world impulse. Apply it before stepping a dynamic body with the same timestep. Offset nozzles also produce torque.
- `timeline.TrySampleSmoothPlanar(id, tick, fraction, out pose)` uses four adjacent samples for monotone cubic interpolation of XY and shortest-arc rotation. A missing outer neighbor selects linear interpolation. Missing bracketing poses or ticks fail without extrapolation.
- `smootherstep(low, high, x)` uses a clamped quintic transition with zero first and second derivatives at both edges. Use increasing edges.
- `hermite(start, end, initialSlope, finalSlope, t)` evaluates a cubic with slopes per unit of normalized time. A value of t outside [0,1] extrapolates.

### Motors and reordered playback

Use `world.ApplyMotor(id, speed, maxTorque, seconds)` before each step to target signed radians per second. The allowed change in angular velocity is torque × timestep × inverse inertia. A zero torque budget lets the shaft coast. Zero-mass bodies reject motor commands.

For UDP playback, `SnapshotTimeline.TryInsert(snapshot)` copies unique updates into tick order. It returns false for duplicates and for ticks older than the oldest tick of a full history. Newer accepted updates evict the oldest when full. Keep the timeline on a single owner and use `Append` for strictly ordered streams. Interpolation still requires both bounding samples and respects the configured gap limit.

| Script call | Result |
| --- | --- |
| `approachAngle(current, target, step)` | Move along the shortest arc by at most step radians, then wrap to ±π. |
| `brakeSpeed(distance, deceleration, limit)` | Lesser of limit and √(2 × distance × deceleration). All three inputs must be nonnegative. |

### Planar motion and environment scripts

Call `world.ApplyAngularSpring(id, target, hertz, dampingRatio, seconds)` before each step. Use radians and a dynamic body. A damping ratio of one gives critical damping. The implicit update takes the shortest arc and preserves linear velocity.

Encode planar snapshots as (x, y, angle) with angles wrapped to ±π. Both peers must agree on this convention. `SnapshotTimeline.TrySamplePlanar` retains the usual gap and missing-ID rules and interpolates the third component on the shortest arc. Use `TrySample` for ordinary XYZ data. Compact snapshots still use the existing OBQ1 wire format.

| Script call | Result |
| --- | --- |
| `angleWrap(radians)` | IEEE remainder modulo 2π in [−π, π] |
| `panoramaU(x, z)` | Wrapped longitude in [0, 1), with +X at 0.5 |
| `panoramaV(y)` | Latitude coordinate for a unit direction, clamping y to [−1, 1] |
| `meshMask(camera, shadow, reflection)` | Sum of bits 1, 2 and 4 for nonzero inputs |

### Linear springs

Call `world.ApplySpring(id, target, hertz, dampingRatio, seconds)` once before each `Step` using the same timestep. The target is a world-space point. The implicit spring updates center velocity without applying torque. Its frequency is mass-independent. Damping ratio 1 is critical. Smaller ratios permit oscillation. Accepted frequency is greater than zero through 10,000 Hz and damping ranges from zero to 100. Only dynamic bodies accept spring control.

### Compact UDP snapshots

`SendCompactWindowAsync` uses the existing selective receipt and retry logic with an alternative OBQ1 payload. Keep increasing ticks across both compact and full-precision windows. A connected receiver running `ReceiveWindowAsync` accepts both. Use this format only when both endpoints support it. TCP snapshot streams continue to use OBS1.

| Offset | Size | Field |
| --- | --- | --- |
| 0 | 4 bytes | ASCII OBQ1 |
| 4 | 8 bytes | Unsigned little-endian tick |
| 12 + 10i | 4 bytes | Signed little-endian pose ID |
| 16 + 10i | 6 bytes | Three signed little-endian 16-bit coordinates |

Each coordinate represents 1/1024 of a world unit. Encoding rounds to the nearest integer with ties to even. Values outside [−32, 31.9990234375], nonfinite values and duplicate IDs fail before any packet in a batch is sent. The absolute error per axis is at most 1/2048. For larger worlds use full-precision snapshots. The limit remains 74 poses per packet.

Forge sends seven poses in 82 bytes per tick compared with 124 bytes for OBS1. Counts exclude receipts, retries and network headers. The simulation keeps its full precision. The receiver uses the decoded values for rendering only. This trusted-peer demo uses loopback sockets without authentication or encryption.

## Lumen integration

### Shared collision times

The solver applies gravity once and finds the earliest approaching collision across continuous disk pairs and zero-mass geometry. It advances every continuous disk to that instant, applies a single friction and restitution constraint and searches again using the new velocities. Tangential contacts without an approaching velocity do not count. Simultaneous ties follow stable body traversal order. Dense stacks still need small steps and discrete position correction. Each search scans the obstacle list for each continuous disk and tests every continuous pair. Restrict continuous mode to bodies that need it.

### Selective UDP retries

`SnapshotChannel.SendWindowAsync(updates, retryInterval, maxAttempts, token)` takes 1–64 consecutive snapshots with increasing ticks. It encodes the entire batch before sending. Each round transmits every missing datagram, then accumulates OBA1 receipts until the window completes or the interval expires. The result counts all datagrams including retries. `SendConfirmedAsync` uses a window of one.

Use a dedicated connected sender, one outstanding window and a trusted peer. Pump `ReceiveWindowAsync(token)` continuously on the other channel. It acknowledges valid duplicates and returns each newly observed update within the receipt mask once, in arrival order. It can return a late tick after a newer one. The original `ReceiveEventAsync` retains latest-only delivery. Do not mix these receive modes on one stream.

Store returned frames by tick before appending to a `SnapshotTimeline`. Continue pumping through the final confirmation so a lost receipt can be replaced. A timeout can leave a partially delivered batch. Ticks in an attempted window remain consumed. There is no automatic session restart, congestion control or authentication. See [LumenDemo](../samples/OpenBrutal.Playground/LumenDemo.cs) for the loopback lifecycle.

### CPU lighting

`LightStudio` copies up to 64 spheres and 16 lights at construction. Coordinates are Y-up. Camera FOV is vertical in radians. The floor sits at Y = 0. Sphere color is linear RGB in [0, 1]. Use `LightStudio.LinearRgb` to decode packed script colors. Metal fraction ranges from zero to one, roughness from 0.04 to one. Emission adds radiance to a surface. Add a corresponding `StudioLight` to illuminate nearby geometry.

The direct lighting model combines a diffuse term, GGX distribution, Smith masking and Schlick Fresnel. A positive light radius broadens highlights and estimates partial visibility from projected disk overlap. Overlapping shadow coverage is approximate. Reflections use one secondary ray. This is a sphere-and-plane reference renderer with no mesh support or indirect diffuse bounce.

`Render` accepts at most 4,194,304 pixels and 4,096 per side. Use 1–128 workers and positive exposure up to 64. Bloom ranges from zero to four. Cancellation stops processing at parallel work boundaries. The returned RGBA8 texture carries the sRGB tag. CI compares one-worker and four-worker renders on each host. Cross-platform byte identity is not required.

## Relay integration

### Translating obstacles

Create a zero-mass box or circle at rest and call `world.SetKinematicVelocity(id, velocity)` before stepping. Velocity is measured in world units per second and persists until changed. Pass `Vector2.Zero` to stop. Gravity and impulses do not change the prescribed velocity. Rotated boxes keep a constant orientation.

`SetContinuous` applies to dynamic disks. For each remaining segment the solver subtracts obstacle travel from disk travel and offsets the obstacle by the time already spent in the step. It reports the contact point in world coordinates. All disks see the same starting obstacle poses. A stationary disk can be hit by an approaching obstacle. The public `CastCircle` query samples the current geometry without advancing time.

### Confirmed UDP delivery

Use a dedicated connected sender and a separate connected receiver on trusted endpoints. Each channel has one owner. Keep the receive loop active while the sender awaits confirmation, including when a receipt could be lost. See [RelayDemo](../samples/OpenBrutal.Playground/RelayDemo.cs) for cancellation and shutdown.

```csharp
int attempts = await sender.SendConfirmedAsync(
    new Snapshot(tick, poses), TimeSpan.FromMilliseconds(100), 5, token);
```

The sender encodes once and retries the same bytes after each unanswered interval. The interval accepts 1 ms through 1 minute. The attempt limit includes the initial send and ranges from 1 through 32. A receipt must include the tick in its 64-bit window. Exhaustion throws `TimeoutException`. Caller cancellation interrupts the wait. Once an attempt begins, its tick is consumed even on failure.

Use increasing, unique ticks. Avoid concurrent receives and ordinary sends on this channel. The sender consumes incoming packets while waiting and ignores unrelated messages. A receipt confirms transport delivery only. Stop-and-wait limits throughput to one outstanding update. Use ordinary `Send` when fresher state is more valuable than waiting for an older update. Restart both endpoints with fresh sockets for a new tick sequence.

### Snapshot interpolation

Append increasing snapshots to `new SnapshotTimeline(capacity: 32)`. The history owns copies of the pose arrays, retains 2–1,024 frames and accepts up to 74 unique finite poses per frame. Sample a pose using `TrySample(id, tick, fraction, out position, maxGap: 1)`. The fraction is in [0, 1). Integer ticks remain exact near the 64-bit limit.

Exact samples require only the requested pose. Interpolation requires matching IDs in both bounding frames. The method returns false outside retained history, across a missing ID or across a gap larger than `maxGap`. Raise the gap limit explicitly to bridge a dropped update. Use one owner and create a new timeline when changing sessions. Only interpolate continuous quantities. Relay carries the impact count in Z and interpolates only X and Y for display.

## Snapshot receipts

Call `ReceiveEventAsync(true, token)` to acknowledge valid OBS1 snapshots automatically. The returned event holds either a new `Update` or a peer `Receipt`. Use a single receive loop per connected peer. The original `ReceiveAsync` sends no receipts and skips incoming receipt messages. Connecting resets the local `Received` window.

Each OBA1 datagram is 20 bytes. Four ASCII magic bytes precede a little-endian unsigned 64-bit latest tick and a little-endian unsigned 64-bit mask. Bit zero confirms the latest tick. Bit n confirms the tick n steps earlier. `receipt.Contains(tick)` checks the window without unsigned wraparound. A zero bit can represent loss or delay. Older ticks outside the window cannot be confirmed from that receipt.

Duplicates and reordered updates are acknowledged while a receive loop is running, but only increasing ticks reach the application. Receipts never trigger replies. UDP can drop either packet. Use the confirmed send API for bounded retries or manage retries yourself. Applications handle reconnects. An acknowledgment confirms transport receipt only. Peers must be trusted. See [ReplayDemo](../samples/OpenBrutal.Playground/ReplayDemo.cs).

## Assets and tools

- `TracePlot.Render(samples, title)` plots 2–65,536 finite values sampled at equal intervals. It returns a 1200 × 600 RGBA texture. The horizontal axis shows the zero-based sample index. Dense data preserves the minimum and maximum in each pixel column. Titles accept up to 30 characters.
- `PixelFont.Draw` writes clipped 5 × 7 bitmap text to a supplied RGBA surface using a packed `0xRRGGBBAA` replacement color. Scale is 1–32. ASCII letters use uppercase glyphs. Digits, spaces and basic punctuation are supported. Unsupported characters display as question marks.
- `SceneAssetLoader.WritePng` writes top-down RGBA8 pixels with alpha intact, using zlib and bounded IDAT chunks. It leaves the destination stream open.

- `GlbMesh.Read(bytes, meshIndex, primitiveIndex)` extracts one local-space triangle primitive. It follows the [Khronos glTF 2.0 specification](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html) for the supported subset. Supply a JSON chunk followed by a single embedded binary chunk, float positions and normals, optional float UV0 and optional unsigned 8/16/32-bit indices. Interleaved attributes are supported. Maximum file size is 128 MiB with up to 8 MiB of JSON. Required extensions and sparse accessors are rejected. The loader does not apply scene transforms, materials, skinning or animation.
- `MeshPacking.Compact` removes unused and duplicate vertices in first-use order. Different normals and texture coordinates preserve seams.
- `CompressedBlock.Pack` stores OBZ1, two little-endian 32-bit lengths (decoded then encoded) and a zlib payload. Empty blocks consist of a header with zero lengths. `Unpack` limits decoded size to 16 MiB by default. Use for trusted local assets.
- `Utf8Builder` reserves one terminal zero in caller-owned storage. Append text or integers. Insufficient space returns false and preserves the current text. Consume the span before reusing its storage.
- `FrameHistory.Record` retains recent durations in a fixed-size ring. `Summarize` computes mean, nearest-rank p95 and maximum. `Plot` returns an ASCII trace in chronological order.
- `Overlay.Begin` accepts pointer coordinates in target pixels and the primary button state. Submit positive unique IDs to `Button` and `Slider` each frame. `Draw` writes opaque clipped rectangles into an RGBA8 span and ends the frame. Buttons activate on release inside. Sliders retain drag capture outside their bounds. Use [GLFW input](https://www.glfw.org/docs/latest/group__input.html) through `GlfwWindow.CursorPosition` and `IsMouseButtonDown(0)`. Scale logical cursor coordinates to target pixels on high-DPI displays. The overlay is a CPU utility with no font or GPU backend.

## System pipelines

Register systems in logical order. Each `Update<T>` reads and replaces one existing component. `Update<T, TRead>` also requires a second component on that entity. Entities missing a required component are skipped. An optional `ComponentFilter` restricts membership further.

```csharp
using OpenBrutal.ECS;

var world = new ArchetypeWorld();
var entity = world.Create();
world.Set(entity, 10);
world.Set(entity, 2.0);

var plan = new ArchetypeWorld.SystemPipeline()
    .Update<int>("advance", (_, count) => count + 1)
    .Update<double>("decay", (_, weight) => weight / 2)
    .Update<double, int>("score", (_, weight, count) => weight * count);

plan.Run(world, maxWorkers: 2);
world.TryGet(entity, out double score); // 11
```

`plan.Waves` exposes the scheduled names. A reader waits for the last writer of its input. A writer waits for all previous readers and writers of its target, even when filters appear disjoint. Independent systems may run together. Each system visits slots serially. Use `TransformParallel` for parallelism within a single component pass.

Changes become visible to later waves after a barrier. A failed callback or observed cancellation restores earlier waves in reverse order. Worker failures propagate through `AggregateException`. Cancel through the token passed to `Run`. Staging retains one row reference and one component value per matching row per system until the run finishes.

Use a single owner for the plan and world. Keep callbacks pure and use the supplied arguments for component data. Reads captured through a closure bypass dependency tracking. External effects such as file writes, session advances and log messages cannot be undone. Perform them after a successful run.

Run the benchmark with `-- 1000 --ecs-only` to compare one and four workers. The staged workloads time three systems plus an ordered checksum over the same entities. World creation and registration happen outside the timed region.

## Script benchmark

```sh
dotnet run --project benchmarks/OpenBrutal.Benchmarks -c Release --no-build -- 1000
```

Windows x64 build 26300, 32 logical processors, SDK 10.0.400, .NET 10.0.11. Seven measured trials after two warmups. Each trial evaluates a quadratic damage rule 1,000 times, varying impulse from 0 through 11. The script is parsed outside the timing loop and the caller creates one two-element array per trial. The benchmark checks the sum against C#.

| Implementation | Median ms per trial | Median managed bytes per trial | Checksum |
|---|---:|---:|---:|
| Initial dictionary evaluator | 0.7114 | 248,040 | 59,731 |
| Indexed evaluator | 0.1730 | 40 | 59,731 |
| Direct C# in the indexed run | 0.0058 | 0 | 59,731 |

The indexed evaluator assigns slots at parse time. Up to 64 globals and eight parameters per call use stack storage. Larger frames use managed arrays. The 40-byte figure includes the reusable input array. Timings are local observations for this workload. Allocation measurements are process-wide and may include background activity.
