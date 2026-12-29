# SDL2 platform adapter

OpenBrutal.Platform dynamically loads a trusted SDL2 library on Windows or Linux x64. No native binaries ship with the project. Use SDL2 version 2.0.22 or newer and matching headers. SDL3 is a different ABI.

Create and dispose the single `SdlVideo` owner on the application main thread. It owns the SDL video subsystem and drains the process event queue. Avoid combining it with another SDL event consumer. Create multiple independent software windows with `CreateWindow(title, width, height)`. Use `Id` to route events. Closing a window releases its streaming texture, renderer and window in order. Disposing the owner closes remaining windows before releasing the subsystem and library. Explicit disposal on the creating thread is required.

## Input and rendering

Drain `TryPoll` until it returns false each frame. [SDL_PollEvent](https://wiki.libsdl.org/SDL2/SDL_PollEvent) supplies keyboard scancodes, key repeat flags, mouse coordinates and button codes, focus loss, size changes, window close requests and global quit. Ignore the output value when polling returns false. The adapter discards unsupported events and releases associated drop and extended text buffers. The host decides when to close windows. Clear held keys on focus loss.

`Window.Present` accepts a tightly packed RGBA8 span at the original window dimensions, from 1 to 4,096 on each axis. The source is pinned only during [SDL_UpdateTexture](https://wiki.libsdl.org/SDL2/SDL_UpdateTexture). A software renderer copies the texture to the entire output before [SDL_RenderPresent](https://wiki.libsdl.org/SDL2/SDL_RenderPresent). This path has no GPU requirement or automatic frame pacing. It does not implement text input, controller events or high-DPI coordinate conversion.

The [steering demo](../../samples/OpenBrutal.Playground/SteeringDemo.cs) uses a fixed 60 Hz update, limits catch-up after stalls, and draws the last 240 positions. The [script](../../samples/scripts/steering.obr) sets acceleration, braking and velocity reflection at the playfield boundaries.

## Native verification

Compile the layout checks against the installed SDL2 headers. For automated tests, set `SDL_VIDEODRIVER=dummy` in the test process only. Use a fresh environment for desktop play. The integration test creates two hidden windows, verifies all RGBA bytes before presenting, sends synthetic key events through SDL, tests disposal and opens a third window after reinitialization.

Windows PowerShell with MSYS2 UCRT64:

```powershell
$env:PATH = "C:\msys64\ucrt64\bin;$env:PATH"
gcc -std=c11 -IC:/msys64/ucrt64/include/SDL2 -fsyntax-only tools/sdl2/abi-layout.c
$env:OPENBRUTAL_SDL2_TEST = 'C:\msys64\ucrt64\bin\SDL2.dll'
$env:SDL_VIDEODRIVER = 'dummy'
dotnet run --project tests/OpenBrutal.Tests -c Release
```

Linux x64 with SDL2 development files:

```sh
gcc -std=c11 $(sdl2-config --cflags) -fsyntax-only tools/sdl2/abi-layout.c
SDL_VIDEODRIVER=dummy OPENBRUTAL_SDL2_TEST=libSDL2-2.0.so.0 dotnet run --project tests/OpenBrutal.Tests -c Release
```

Leaving `OPENBRUTAL_SDL2_TEST` unset skips the native portion. The event decoder and script tests are always enabled.
