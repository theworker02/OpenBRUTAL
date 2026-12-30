# Persistent Vulkan scene renderer (alpha.5 development)

## Material lighting

Attach `SceneLighting` to a `SceneFrame` to select the material shader. The example assumes `vp` and `eye` describe the same camera and the renderer has a unit sphere mesh and a white texture at index zero.

```csharp
var proxy = new LitSphere(Vector3.Zero, 1, Vector3.One);
var lighting = new SceneLighting(eye, new Vector3(0.04f), 1.2f,
    [new StudioLight(new Vector3(1, 3, 2), new Vector3(24, 18, 12), 0.4f)],
    [proxy]);
var draw = new MeshDraw(0, 0, Matrix4x4.Identity)
{
    Material = new SurfaceMaterial(0.22f, 0.8f, 0, 1)
};
var frame = new SceneFrame(vp, default, 0, new[] { draw }) { Lighting = lighting };
var image = renderer.Render(frame);
```

- `SceneLighting` copies up to eight lights and sixteen sphere proxies. Power, ambient, proxy color and emission use linear RGB. Exposure is a positive multiplier up to 64.
- `SurfaceMaterial` accepts roughness from 0.04 to 1, metallic fraction from 0 to 1 and emission from 0 to 1,000. The optional one-based proxy index suppresses self-intersections. Zero means no associated proxy. Omitted materials use roughness 0.5 and zero metallic fraction and emission.
- The sampled texture supplies base color. An emissive surface needs an explicit light to illuminate nearby objects. Use a matching emissive proxy to make it appear in reflections. Proxy color and emission are independent of the draw texture.
- Direct lighting uses GGX highlights, Smith masking and Schlick Fresnel. Light radius controls sphere penumbra and highlight spread. The shader compares sphere and triangle distances at each reflection bounce. Sphere hits approximate diffuse illumination.
- The frame uses a growable std430 storage buffer per slot. Descriptor sets pair each texture with a slot buffer. Slot fences protect uploads across simultaneous frames. The 128-byte push block retains the MVP, stores translation in the normal matrix padding and reuses the final vector for material controls. The vertex shader recovers world positions from the inverse-transpose normal transform.
- The fragment shader tone maps into linear UNORM. For PNG export, resolve supersampling in linear space before `TextureData.ToSrgb()`. It preserves alpha and mip levels and leaves tagged textures unchanged.

## Triangle visibility and environments

```csharp
var panel = new MeshDraw(panelMesh, albedoTexture, model)
{
    Visibility = MeshVisibility.All,
    ReflectionColor = new Vector3(0.12f, 0.32f, 0.8f)
};
var lit = new SceneFrame(vp, default, 0, new[] { panel })
{
    Lighting = lighting,
    EnvironmentTexture = sunsetTexture,
    ReflectionBounces = 3,
    ShadowSamples = 8,
    EnvironmentRotation = MathF.PI / 4
};
var result = renderer.Render(lit);
```

Use texture and mesh indices from renderer creation. Change flags or matrices on each submission. Camera visibility defaults on. The CPU tests eight transformed bounds corners against the Vulkan clip volume and skips fully outside camera draws. Shadow and reflection membership survive camera culling. Use `None` to suppress all three paths.

With `SceneLighting`, combine `Camera` (1), `Shadow` (2) and `Reflection` (4). A shadow-only draw can supply simplified geometry for a detailed camera draw. Each instance with either ray flag contributes its indexed triangles once. Camera-only meshes consume no ray storage.

### Camera paths

A non-null `SceneFrame.CameraPaths` selects primary visibility in a compute shader. Leave it null for the mesh rasterizer. Check `renderer.SupportsCameraPaths` first. Supply a perspective matrix and a matching eye in `SceneLighting`. For example, with a lit frame and an offscreen renderer:

```csharp
var shot = frame with
{
    CameraPaths = new CameraPathOptions(Samples: 2, HistoryFrames: 32, DenoiseRadius: 2),
    PathDepth = 5,
    SampleSeed = 7
};
var image = renderer.RenderAccumulated(shot, 32);
```

A jittered pixel is unprojected through the inverse view projection. Camera rays use the camera mask, continuation rays use the reflection mask and direct shadow rays use the shadow mask. A fullscreen triangle displays resolved pixels only. The scene geometry never supplies rasterized primary hits in this mode.

- `Samples` accepts 1–16 rays per pixel per frame. `PathDepth` counts 1–8 total surface visits, including the first hit. The path uses explicit light sampling, diffuse or glossy continuation and Russian roulette after the third hit. `IndirectStrength` scales secondary energy. `IndirectSamples` and `ReflectionBounces` belong to the hybrid renderer.
- Opaque triangle hits default to geometric normals and linear `ReflectionColor`. Set `MeshDraw.PathMaterial` to modulate that color on primary and secondary hits. Spheres supplied in `SceneLighting` are visible analytically. A camera-only draw with a proxy index uses the proxy instead of inserting a duplicate mesh. Misses sample the panorama or sky gradient.
- `HistoryFrames` accepts 1–256. The color history stores a running mean of linear radiance. At the cap, each new frame has weight 1 divided by the cap. Static shots accumulate subpixel coverage at silhouettes. Motion limits the cap to five frames. Moving spheres use their previous centers and the previous view projection. Mesh hits transform through the inverse current model and the previous model before projection. The closest compatible sample among four neighboring pixels wins. Instance identity, position, normal and albedo gate reuse. Strong radiance changes limit history to two frames. Fast moving triangles and changing reflections can still leave short trails.
- Keep mesh and proxy order stable. Use `ResetHistory = true` for one frame at camera cuts or when reassigning identities. Changes in path depth, lighting power, materials and environments also invalidate history. Switching to rasterization breaks accumulation.
- `DenoiseRadius` accepts 0–3. Zero disables the filter. The cross-bilateral resolve weighs distance, surface normal, distance from the tangent plane, color and accumulated frame count. It preserves unfiltered history. Low sample counts can still show noise.
- Two device buffers each require 48 bytes per pixel and must fit the storage range individually. The queue orders history reads and writes independently of the CPU collection order. `RenderAccumulated` starts a fresh offscreen history and accepts 1 through the configured history length. It submits intermediate compute passes without resolving or reading back pixels. `CameraFrames` counts compute passes.

#### Textured surfaces

```csharp
var floor = new MeshDraw(meshIndex, textureIndex, model) {
    Visibility = MeshVisibility.All,
    ReflectionColor = Vector3.One,
    Material = new SurfaceMaterial(.25f, .57f),
    PathMaterial = new PathSurface(new Vector2(6, 7), Clearcoat: .82f,
        RoughnessFromAlpha: true, LodBias: 1)
};
```

Both backends interpolate the three vertex UVs at the intersection. The sampler repeats on both axes. Supply positive repeat factors. A shared read-only storage buffer replaces the fixed array of eight samplers. Each texture uses a 16-byte header plus four bytes per texel across all mip levels. The table is allocated on the first camera render and duplicates the sampled image data used by rasterization. It must fit both the 256 MiB texture upload budget and `MaxRayBufferBytes`. Texture count also depends on available image memory and descriptors. The hardware path needs five storage buffer bindings, the portable path four. `PreferHardware` can fall back to portable traversal. The environment uses its own sampler. The optional map uses the renderer's texture filter and color space. Use `WithMipmaps()` to supply a mip chain. Mip selection adds the bounce index to the bias (−16 through 16), then clamps to available levels. This is a heuristic for indirect rays.

RGB multiplies the linear tint, including emission. With `RoughnessFromAlpha`, alpha replaces roughness with a minimum of 0.04. It does not control transparency. Clearcoat from 0 to 1 blends in a neutral glossy highlight and samples a mirror reflection using a Fresnel weight with 4% normal-incidence reflectance at full strength. Raster draws and analytic proxies ignore `PathMaterial`.

#### Normal maps and glass

```csharp
var tiles = new PathSurface(new Vector2(6, 7), Clearcoat: .82f,
    RoughnessFromAlpha: true, NormalTexture: normalIndex, NormalStrength: .65f);
var glass = new MeshDraw(sphereIndex, tintIndex, model) {
    Visibility = MeshVisibility.Camera | MeshVisibility.Reflection,
    PathMaterial = new PathSurface(Vector2.One, Transmission: .96f, Ior: 1.46f)
};
```

Use linear RGB for tangent-space normals. Encode XYZ from −1…1 into 0…255 with green pointing along increasing V. The shader derives tangent and handedness from world-space triangle edges and UVs. Degenerate UVs skip the map. Strength 0 disables perturbation and 8 is the maximum.

Transmission from 0 to 1 sets the probability of choosing the dielectric path on entry. The shader uses interpolated vertex normals, Snell’s law, a Schlick Fresnel approximation and total internal reflection. RGB tints the transmitted path once at entry. The index of refraction accepts 1 through 4 relative to air. Include reflection visibility so secondary rays can reach the exit surface. At least three visits are needed to see a background through a closed mesh.

Start the camera outside the glass. The path tracks one closed volume at a time. Nested media, absorption over distance and caustics are unsupported. Shadow rays treat shadow-visible glass as opaque. The example omits the shadow flag. The portable backend packs each transmitted vertex normal into three 10-bit components, so the two backends may differ slightly near grazing angles.

### Ray query backend

Pass `backend: RayBackend.PreferHardware` to the `TryCreate` overload that takes a texture filter. Existing callers default to `RayBackend.Portable`. Choose `RayBackend.RequireHardware` to report unavailable capabilities instead of falling back. Read `HardwareQueries` and `DeviceName` after creation. A software Vulkan implementation can also expose KHR ray queries.

The KHR path requires a Vulkan 1.2 device, a graphics queue supporting compute, buffer device addresses, acceleration structures, ray queries and deferred host operations. A second fragment shader uses inline ray queries for indexed triangles and the existing analytic sphere intersections. No separate ray generation pipeline or shader binding table is required.

The immutable vertex and index buffer doubles as acceleration input and shader storage. The renderer creates a bottom-level structure on first use of each mesh. Per-slot instance buffers store transforms, material indices, visibility masks and mesh addresses. Build barriers order mesh construction before instance construction and instance construction before fragment queries. Material-only changes update shader data without rebuilding instance geometry. Inspect `BottomLevelBuilds` and `TopLevelBuilds` for actual build counts.

Ray materials occupy two vec4 records per instance after the 1,216-byte header. The geometry storage range, hardware primitive and instance limits, memory and existing mesh and draw limits apply.

### Portable storage and traversal

The first lit submission builds a world-space BVH. Identical ray draws reuse it. For matching mesh IDs in the same order, changed transforms or materials update the affected triangles and refit bounds from the leaves up. The renderer rebuilds after 120 consecutive refits or a topology change. A frame slot that already holds the current geometry revision receives only the lighting header. `TreeBuilds`, `TreeRefits` and `TreeReuses` count preparation work. Each split sorts triangle centers along the longest bounds axis and divides at the median. Leaves hold up to six triangles. An escape offset points beyond each subtree so a missed bounding box skips all its descendants without a GPU traversal stack. The shader accepts two-sided intersections farther than 0.001 world units.

The frame uses a 1,248-byte header, 32 bytes per node, 112 bytes per triangle and 96 bytes per instance for material parameters and motion. The former 32-group and 288-triangle caps are gone. `renderer.MaxRayBufferBytes` reports the smaller of the device storage range and the managed span byte limit. A frame exceeding this range fails during preparation. Available host and device memory, mesh import limits and the existing 16,384-draw limit still apply. The renderer keeps CPU mesh data and temporary build arrays. Each slot grows its own buffer as needed and reuses it after its fence completes.

### Indirect lighting

Set `SceneFrame.IndirectSamples` to 1–16 and supply `SceneLighting`. Zero disables diffuse tracing by default. `IndirectStrength` scales the contribution from zero to eight and defaults to one.

Each nonmetallic receiver traces cosine-weighted hemisphere rays. The first hit uses the same BVH and sphere proxies as reflections. Triangle hits use linear `ReflectionColor` as their diffuse color and the material's emission multiplier. The secondary surface receives direct illumination with one shadow query per front-facing light. Misses sample the environment. The shader combines the result with diffuse albedo and Fresnel weighting.

The default `PathDepth = 1` evaluates a single diffuse bounce. Select 2–8 secondary surface visits for hybrid path tracing. The primary camera hit remains rasterized. Subsequent samples combine direct illumination, emission, cosine-weighted diffuse scattering and ideal mirror scattering. After the second hit, Russian roulette terminates low-energy paths with surviving contributions reweighted. The finite depth and simplified secondary colors make this an approximation. `ReflectionBounces` separately controls the primary specular branch. Set `SampleSeed` to vary a multi-visit sampling pattern. There is no cross-frame accumulation. Samples rotate per screen pixel to break up banding. Low counts can leave grain in motion. There is no temporal denoiser. Large moving scenes can benefit from simpler reflection meshes.

For offscreen playback, allocate a byte array of at least `Width * Height * 4` once. Call `renderer.CollectInto(ticket, pixels)` to reuse it after submission. A short destination fails before consuming the ticket. A successful call returns optional GPU milliseconds and frees the slot.

### Controlling quality

- `ShadowSamples` accepts 1–16. One casts a hard center ray. Higher counts distribute triangle rays across a disk facing the shaded point. Zero-radius lights always use one ray. Sphere proxies retain analytic penumbrae.
- `ReflectionBounces` accepts 1–8. At each hit the shader chooses the nearest sphere or triangle. Triangle hits use linear `ReflectionColor` for local color. Metallic fraction times one minus roughness controls how much energy continues along the reflected ray. The path stops on an environment miss, low remaining weight or the requested depth. This is an approximation without secondary texture lookup or indirect diffuse lighting.
- Both settings default to 1. Larger values cost more fragment work. For a dense scene, first reduce shadow samples, then restrict ray membership with visibility flags.

Supply an equirectangular texture with mipmaps for rough reflections. Longitude wraps horizontally, +Y is at the top, and positive rotation adds radians to sampled longitude. A missing map selects the sky gradient. For a visible background, draw a camera-centered sphere inside the far plane with `Sky = true` and camera-only flags. The background displays the map directly. Reflections pass through the material and tone mapper. Each slot switches its environment descriptor only after its previous work completes.

See [SolsticeDemo](../../samples/OpenBrutal.Playground/SolsticeDemo.cs) for the combined path.

See [ForgeDemo](../../samples/OpenBrutal.Playground/ForgeDemo.cs) for a complete render.

## API and resource ownership

`VulkanRuntime.SceneRenderer.TryCreate` accepts an internal extent (16–4096 pixels on each axis), bounded immutable mesh/texture collections, one to three frame slots (default two), and an optional caller-owned GLFW window. The owner thread creates, submits and disposes the renderer; dispose the renderer before the window. Missing Vulkan capability is reported separately from failed initialization. The renderer snapshots assets and uploads them once; changing the asset set currently requires a new renderer.

A single vertex/index buffer packs meshes into aligned ranges; each indexed draw selects the appropriate offsets. Optimal-tiling RGBA8 images receive uploads through staging buffers. Compatible images are placed in one memory block at offsets respecting each image's alignment and the intersection of its memory-type bits; otherwise allocations are individual. This is not a general-purpose Vulkan allocator (explicit dedicated-allocation requirements, freeing individual assets and streamed allocation are not supported). Descriptor sets select immutable texture images and a shared sampler.

## Drawing and synchronization

Each slot owns a command pool/buffer, fence, color and depth attachments, framebuffer, host-visible readback and, where supported, timestamp query pool. Explicit external render-pass dependencies order attachment transitions after earlier copy/blit reads and attachment writes, and order color writes before copy/blit reads. The pipeline is created once. A frame contains a view-projection matrix, light direction, ambient fraction and a list of mesh/texture/model selections. The vertex format is position/normal/UV (32 bytes), with 32-bit index values; the 128-byte push constant payload carries MVP, inverse-transpose normal matrix and light. The shader performs directional Lambert diffuse lighting with ambient, sampled texture color, and depth testing. The color attachment is RGBA8 UNORM, and supported D32 or D16 depth formats are selected during initialization. This directional path remains the default for existing callers.

`SceneCamera.Perspective` uses System.Numerics row-vector conventions, a 0–1 clip depth and Vulkan Y inversion. Compose model transforms in that same convention. Draws are opaque and matrices must be finite and affine with invertible normal transforms.

`SubmitFrame` records and submits without waiting for GPU completion; `Collect` waits on that frame's fence, reads its independent slot and releases the slot. Tickets encode renderer identity, serial and slot. Stale, foreign and double-collected tickets are rejected; submitting when all slots are occupied requires the caller to collect first. `Render` is the synchronous convenience path. The optional query result measures GPU command execution in the slot where queue timestamp support is available; it is not CPU frame latency or a performance guarantee.

Desktop presentation uses a graphics family supporting presentation, FIFO swapchain and a per-image render-finished semaphore. Acquiring an image before reusing its semaphore avoids reuse while presentation is still waiting. Acquire synchronization is slot-local; frame fences protect command resources. Resize/out-of-date handling rebuilds swapchain resources, not the device, descriptors or pipeline. Internal rendering resolution is fixed and the final color image is blitted to a supported swapchain format/extent. Minimized windows can defer drawing. Rebuilding and shutdown drain device work; Vulkan 1.0 device idle alone does not formally guarantee retirement of all presentation resources. Portable explicit present-fence retirement via swapchain maintenance is a follow-up, as described by the [Khronos semaphore reuse guide](https://docs.vulkan.org/guide/latest/swapchain_semaphore_reuse.html). Separate graphics/present queue families, surface-loss recovery remain follow-up work. Photon presented 150 frames on Windows with GLFW 3 and KHR queries on a Radeon RX 7800 XT.

## Asset input

`MeshData` validates finite vertices and normals, triangle indices and bounds; built-in indexed quad and cube meshes are provided. `TextureData` owns RGBA8 pixels. `SceneAssetLoader.ReadObj` reads triangulated position/UV/normal data with positive or relative negative indices, generating flat normals if absent and converting OBJ texture V coordinates. It does not resolve material libraries, triangulate general polygons or access files implicitly. `ReadPng` supports bounded noninterlaced 8-bit RGB or RGBA input, CRC checks, zlib and all five PNG filters. Palette, interlace, RGB transparency metadata and gamma/ICC conversion are outside this subset.

## Texture storage and sampling

`TextureData.WithMipmaps()` shares the immutable base pixels and computes smaller images through 1 × 1. Each step halves both dimensions, rounding down with a minimum of one. The area filter weights partial texel overlaps on odd edges. It weights RGB by alpha before averaging, then restores straight-alpha RGBA8. The original constructor treats channels as linear. Use `new TextureData(width, height, bytes, srgb: true)` for sRGB input. Tagged levels decode RGB before filtering and encode it again on output. Alpha is always linear.

`ReadPng` recognizes the sRGB chunk, preserves its rendering intent on export and treats untagged input as linear. `WritePng` tags new sRGB textures with perceptual intent. This metadata does not trigger ICC conversion. Raw RGBA bytes retain their input encoding.

`MipCount` includes level zero. `GetMipLevel(i)` returns the requested level and its smaller descendants. `Rgba` exposes only that level, while `ByteLength` counts the entire remaining chain. PNG export writes one level. Original textures without an explicit chain still use a single level.

The Vulkan renderer checks all levels against the 256 MiB upload budget. Both packed and individually allocated images use the requested mip count. One staging buffer per texture holds the tightly packed levels. A single transfer command copies all regions and both layout transitions cover the complete view. The original `TryCreate` overload selects the nearest level and texel. The overload taking `TextureFilter` before the output arguments also supports `Bilinear` (linear texels, nearest level) and `Trilinear` (linear texels and linear mip interpolation). Call `WithMipmaps()` before upload to supply the full chain. A one-level image has no adjacent mip to blend. Device selection checks linear filtering support on each sampled format when required. Tagged textures use `VK_FORMAT_R8G8B8A8_SRGB` for the sampled image and its view, so shaders receive linear RGB. The offscreen target remains linear UNORM. Display color management remains the application’s responsibility.

## Validation

Run the strict environment described in [the validation guide](../VALIDATION.md). A simple complete scene can be rendered with:

```sh
dotnet run --project samples/OpenBrutal.Playground -c Release -- --scene-output scene.ppm
dotnet run --project samples/OpenBrutal.Playground -c Release -- --scene
```

The software-driver test submits 19 frames, checks backpressure and ticket ownership, texture color, checkerboard minification, sRGB decoding and depth occlusion in both draw orders, ambient/directional lighting and nonuniform 3D output. Desktop integration presents 12 frames with two swapchain builds (initial and resize) on one device. CI publishes a real PPM image and validation logs. Physical GPU testing, robust present retirement, resource graph execution, general resource streaming, and advanced materials remain experimental milestones.
