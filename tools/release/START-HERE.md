# OpenBRUTAL Playground

Extract the entire archive into a writable folder. Open a terminal there and run `dotnet --list-runtimes`. Look for `Microsoft.NETCore.App 10.`. Install the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) if it is missing.

## Try three examples

```sh
dotnet OpenBrutal.Playground.dll --script samples/scripts/health.obr 100 40 0.25
dotnet OpenBrutal.Playground.dll --inspect samples/scripts/docking.obr 14 6 docking.html 6
dotnet OpenBrutal.Playground.dll --texture samples/scripts/sundown.obr lake.png
```

Expect `70` in the terminal. Open `docking.html` in a browser to explore the recorded steps and `lake.png` in an image viewer. Change the armor argument to `0.5` and run the first command again for `80`.

## Render the banner

Run `dotnet OpenBrutal.Playground.dll --horizon samples/scripts/horizon.obr horizon.svg 4`. Open the SVG in a browser. The included `CITATION.cff` and `CITATION.bib` identify this build for research use.

## Render a Vulkan material study

Run `dotnet OpenBrutal.Playground.dll --afterglow samples/scripts/afterglow.obr afterglow.png auto` with Vulkan compute support and local UDP. Replace the new PNG filename with --bench or --live. The latter requires GLFW 3. Set channels 6 and 7 in afterglow.obr to 1 and 0 to inspect a single unfiltered frame.

Run `dotnet OpenBrutal.Playground.dll --photon samples/scripts/photon.obr --bench auto` with Vulkan and local UDP. Replace auto with hardware to require KHR ray queries or portable to use shader traversal. Replace --bench with photon.png for a still or --live for GLFW 3 playback.

Run `dotnet OpenBrutal.Playground.dll --radiance samples/scripts/radiance.obr --bench` for 60 frames with indirect lighting and readback. Vulkan and local UDP are required. Replace --bench with --live for a GLFW 3 window or a new PNG filename for a still.

Run `dotnet OpenBrutal.Playground.dll --eclipse samples/scripts/eclipse.obr eclipse.png` for three reflection bounces and dynamic area shadows on Vulkan. Use a second output name and append 30 to compare an earlier pose. Both renders need UDP loopback.

For triangle shadows and a scripted panorama, run `dotnet OpenBrutal.Playground.dll --solstice samples/scripts/solstice.obr solstice.png`. This needs Vulkan and UDP loopback. Choose a fresh filename on each run.

With a Vulkan driver installed, run `dotnet OpenBrutal.Playground.dll --forge samples/scripts/forge.obr forge.png`. Change a gloss value or the spring period in the script and try another output filename. Forge uses compact UDP updates on loopback.

## Light a scene from received positions

Run `dotnet OpenBrutal.Playground.dll --lumen samples/scripts/lumen.obr lumen.png 4` in the extracted folder. Open the PNG and change the hue of the cyan light in the script. Run again with a new filename to compare the reflections. This example uses the CPU and UDP loopback.

## Replay a networked arena

Run `dotnet OpenBrutal.Playground.dll --relay samples/scripts/relay.obr` to simulate the paddle and confirm 240 frames over UDP loopback. Append `relay.png` to render the received path with Vulkan. This optional graphics step requires a Vulkan driver.

## Keep exploring

Run `dotnet OpenBrutal.Playground.dll --passages samples/scripts/passages.obr 3` to plot a sheltered route. Compare with risk `0`.

The [sample catalog](https://github.com/theworker02/OpenBRUTAL/blob/main/samples/README.md) lists all scripts. In the [full guide](https://github.com/theworker02/OpenBRUTAL/tree/main#readme), replace `dotnet run --project samples/OpenBrutal.Playground -c Release --no-build --` with `dotnet OpenBrutal.Playground.dll`. Keep the flag that follows it.

Keep the DLLs, JSON files and samples directory together. The managed examples above need no GPU. See the guide for native dependencies before trying windowed, font or Vulkan examples.
