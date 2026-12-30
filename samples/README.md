# Playground sample catalog

Run commands from the repository root or the extracted Playground folder. Each row gives the arguments to append to the appropriate command below. Output paths are relative to your working directory. The inspector and texture commands refuse to overwrite an existing file. Choose fresh filenames when repeating those examples.

**From source**, [build once](../README.md#get-started), then use this form.

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release --no-build -- --script samples/scripts/health.obr 100 40 0.25
```

**From the [binary download](../README.md#downloads)**, use the shorter form.

```sh
dotnet OpenBrutal.Playground.dll --script samples/scripts/health.obr 100 40 0.25
```

## Game rules and state

| Script | Arguments | Experiment |
| --- | --- | --- |
| [Health](scripts/health.obr) | `--script samples/scripts/health.obr 100 40 0.25` | Double armor to 0.5 and compare health |
| [Camera](scripts/camera.obr) | `--script samples/scripts/camera.obr 1 2` | Vary elapsed time while keeping duration fixed |
| [Regeneration](scripts/regeneration.obr) | `--script samples/scripts/regeneration.obr 42 3 1` | Set the poison flag to zero |
| [Docking](scripts/docking.obr) | `--inspect samples/scripts/docking.obr 14 6 docking.html 6` | Open the HTML and compare hits 4 and 5 |
| [Drift](scripts/drift.obr) | `--replay samples/scripts/drift.obr buoy.png` | Follow the [checkpoint tutorial](../README.md#save-a-simulation-and-replay-it) |
| [Steering](scripts/steering.obr) | `--steps samples/scripts/steering.obr 3 1 0 0` | Set the final brake input to 1 |

## Simulations and sound

On `main`, run [Relay](scripts/relay.obr) with `--relay samples/scripts/relay.obr` for the loopback simulation or append `relay.png` for the [Vulkan arena](../README.md#relay-networked-physics).

On the development build, try [Passages](scripts/passages.obr) with `--passages samples/scripts/passages.obr 3`. Compare with risk `0`. See the [map legend and cost rules](../README.md#scripted-pathfinding). This eighteenth script requires a build newer than alpha.4.

| Script | Arguments | Result |
| --- | --- | --- |
| [Route](scripts/route.obr) | `--route samples/scripts/route.obr route.csv route.png` | Compare coordinates with a plotted route |
| [Pendulum](scripts/pendulum.obr) | `--pendulum samples/scripts/pendulum.obr pendulum.csv pendulum.png` | Inspect the swing in a spreadsheet |
| [Current](scripts/current.obr) | `--current samples/scripts/current.obr trails.png 4` | Compare four workers with one |
| [Ricochet](scripts/ricochet.obr) | `--ricochet samples/scripts/ricochet.obr arena.png` | Follow the rebounds |
| [Impact](scripts/impact.obr) | `--impact samples/scripts/impact.obr impact.wav` | Listen to the collision |

## Images, meshes and type

Run [Afterglow](scripts/afterglow.obr) with `--afterglow samples/scripts/afterglow.obr afterglow.png auto` to accumulate 32 camera-traced frames into a denoised still. Replace the filename with --live for GLFW 3 or --bench for a 60-frame measurement.

Run [Photon](scripts/photon.obr) with `--photon samples/scripts/photon.obr photon.png auto` for a path-traced still. Substitute --bench for the filename to time offscreen rendering or --live for a GLFW 3 window driven by live loopback UDP. Choose hardware to require KHR queries or portable for shader BVH traversal.

Run [Radiance](scripts/radiance.obr) with `--radiance samples/scripts/radiance.obr radiance.png` for diffuse lighting on Vulkan. Replace the output filename with --bench to time 60 frames or --live to play the captured UDP stream using GLFW 3.

Run [Eclipse](scripts/eclipse.obr) with `--eclipse samples/scripts/eclipse.obr eclipse.png` on Vulkan with local UDP enabled. Append a tick from 0 to 118 to sample the motor-driven rings and moving key light at a different time.

Run [Solstice](scripts/solstice.obr) with `--solstice samples/scripts/solstice.obr solstice.png` on a Vulkan machine with UDP loopback. Inspect the pillars in the floor reflection, then change the script's visibility mask and render to another filename.

Run [Forge](scripts/forge.obr) with `--forge samples/scripts/forge.obr forge.png` using the development build and a Vulkan driver. The [material guide](../README.md#forge-vulkan-lighting) explains the light colors, spring target and per-sphere gloss controls.

Run [Lumen](scripts/lumen.obr) with `--lumen samples/scripts/lumen.obr lumen.png 4` from the development build. The [lighting tutorial](../README.md#lumen-lighting-studio) shows how to adjust the scene. This sample needs UDP loopback and runs without a GPU.

The [Horizon](scripts/horizon.obr) development sample uses `--horizon samples/scripts/horizon.obr horizon.svg 4`. Open the result in a browser. See the [banner walkthrough](../README.md#render-the-repository-banner) to adjust the ridges.

| Script | Arguments | Result |
| --- | --- | --- |
| [Sundown](scripts/sundown.obr) | `--texture samples/scripts/sundown.obr lake.png` | Lake at sunset |
| [Prism](scripts/prism.obr) | `--texture samples/scripts/prism.obr prism.png` | Sampled color ribbons |
| [Terrain](scripts/terrain.obr) | `--terrain samples/scripts/terrain.obr preview.png` | Texture preview |
| [Summit](scripts/summit.obr) | `--bake-mesh samples/scripts/summit.obr summit.obm` | [Render the mesh with Vulkan](../README.md#build-a-3d-island-from-a-script) |
| [Lettering](scripts/lettering.obr) | `--check samples/scripts/lettering.obr advance/1` | Validate the required function |
| [Paragraph](scripts/paragraph.obr) | `--trace samples/scripts/paragraph.obr 0.12 0.04 0.09` | Inspect spacing calculations |

The final two commands exercise typography rules without a font. Follow [Render scalable type](../README.md#render-scalable-type) to produce images using FreeType and a local font.
