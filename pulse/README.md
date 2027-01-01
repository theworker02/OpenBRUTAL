# Pulse · A shared Vulkan scene

![Three simulated spheres over a reflective stage](preview.png)

Run these commands from the repository root. Use Rust 1.87+ and Cargo. The example uses only the standard library and this crate. The first command runs without graphics or audio hardware. It uses two ephemeral UDP sockets on IPv4 loopback. A local firewall or sandbox must allow these packets.

```sh
cargo run --release --offline --locked --example pulse -- 192
cargo run --release --offline --locked --example pulse -- 80 --render
cargo run --release --offline --locked --example pulse -- --video
```

The optional render commands require FFmpeg on PATH with Vulkan, the libplacebo filter and a Vulkan driver. The video command also requires the libx264 and AAC encoders. Check `ffmpeg -hide_banner -filters` for libplacebo. Use a trusted build. The renderer runs the shared [GLSL hook](pulse.glsl) through FFmpeg. It is an offscreen shader backend. It does not create a native window, load arbitrary meshes or implement the main edition’s Vulkan path tracer.

## Outputs

Running Pulse overwrites the following files in the current directory. Existing PNG and MP4 files are updated only by the corresponding flag.

| File | Contents |
|---|---|
| `pulse.obq` | 300 consecutive 42-byte OBQ1 packets, including tick and three poses |
| `pulse.wav` | 60,000 stereo sample frames at 24 kHz, signed PCM16 |
| `pulse.hook` | Shader for one tick from 1 to 300, default 192 |
| `pulse-motion.hook` | Shader containing the even ticks for a 60 fps replay |
| `pulse.png` | 960 × 540 frame when using `--render` |
| `pulse.mp4` | 2.5 seconds of H.264 video and AAC audio when using `--video` |

## From script to frame

1. Three independent sessions run [pulse.obr](pulse.obr) with initial vertical impulses of 2, 4 and 6 m/s. A persistent array holds height and vertical velocity. Each tick uses two semi-implicit steps of 1/240 second under gravity. Reflecting the overshoot at ground level and multiplying speed by 0.78 models a lossy bounce.
2. Each 120 Hz tick is sent over local UDP and decoded before recording. The log stores positions in units of 1/1024 metre. A missing or unexpected frame fails the run. This demo provides neither retransmission nor authentication.
3. A change from falling to rising in the received positions triggers a panned triangle-wave impact with a 200 ms decay. The mixer sums channels and clips to 16 bits. Contact time is quantized to the first rising sample.
4. The fragment shader intersects camera rays with spheres and a ground plane. It computes directional highlights, soft shadows and one reflected ray. Changing the selected frame affects the still image only.

## Reproduce the checks

Run `cargo run --release --offline --locked --example pulse -- 192` followed by `sha256sum -c pulse/checksums.txt` in a shell with GNU coreutils. The [reference checksums](checksums.txt) cover the uncompressed audio, packet log and both shader inputs. If you change the script or shader, the reference checksums should change. The stock scene produces six impacts.

CI compares these bytes on every edition. Linux CI also requests a Vulkan frame when its FFmpeg build exposes libplacebo. PNG and video bytes can differ across drivers and encoder versions. Inspect the exported streams with `ffprobe -hide_banner pulse.mp4`.
