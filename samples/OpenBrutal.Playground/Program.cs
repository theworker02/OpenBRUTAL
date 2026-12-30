using System.Numerics;
using OpenBrutal.Memory;
using OpenBrutal.Collections;
using OpenBrutal.Concurrency;
using OpenBrutal.ECS;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan;
using OpenBrutal.Scripting;
using OpenBrutal.Audio;
using System.Globalization;

if (args is ["--relay" or "--lumen" or "--forge" or "--solstice" or "--eclipse" or "--radiance" or "--photon" or "--afterglow", ..])
{
    try
    {
        if (args[0] is "--photon" or "--afterglow")
        {
            if (args.Length is < 3 or > 5) throw new ArgumentException($"Usage: {args[0]} file.obr new.png|--bench|--live [auto|hardware|portable] [frames]");
            var backend = (args.Length >= 4 ? args[3] : "auto") switch
            {
                "auto" => RayBackend.PreferHardware,
                "hardware" => RayBackend.RequireHardware,
                "portable" => RayBackend.Portable,
                _ => throw new ArgumentException("Expected auto, hardware or portable.")
            };
            int frames=0;
            if (args.Length == 5 && (args[2] != "--live" || !int.TryParse(args[4],out frames) || frames <= 0))
                throw new ArgumentException("Only live playback accepts a positive frame limit.");
            RadianceDemo.Run(args[1],args[2],frames,true,backend,args[0]=="--afterglow");
            return 0;
        }
        if (args[0] == "--radiance")
        {
            int frames = 0;
            if (args.Length is < 3 or > 4 || (args.Length == 4 &&
                (args[2] != "--live" || !int.TryParse(args[3],out frames) || frames <= 0)))
                throw new ArgumentException("Usage: --radiance file.obr new.png|--live [frames]|--bench");
            RadianceDemo.Run(args[1],args[2],frames);
            return 0;
        }
        if (args[0] == "--eclipse")
        {
            int tick = 118;
            if (args.Length is < 3 or > 4 || (args.Length == 4 && !int.TryParse(args[3],out tick)) || tick is < 0 or > 118)
                throw new ArgumentException("Usage: --eclipse file.obr new.png [tick 0..118]");
            await EclipseDemo.Run(args[1], args[2],(ulong)tick);
            return 0;
        }
        if (args[0] == "--solstice")
        {
            if (args.Length != 3) throw new ArgumentException("Usage: --solstice file.obr new.png");
            await SolsticeDemo.Run(args[1], args[2]);
            return 0;
        }
        if (args[0] == "--forge")
        {
            if (args.Length != 3) throw new ArgumentException("Usage: --forge file.obr new.png");
            await LumenDemo.Run(args[1], args[2], 1, vulkan: true);
            return 0;
        }
        if (args[0] == "--lumen")
        {
            if (args.Length != 4 || !int.TryParse(args[3], out int workers) || workers is < 1 or > 128)
                throw new ArgumentException("Usage: --lumen file.obr new.png workers");
            await LumenDemo.Run(args[1], args[2], workers);
            return 0;
        }
        if (args.Length is < 2 or > 3) throw new ArgumentException("Usage: --relay file.obr [new.png]");
        await RelayDemo.Run(args[1], args.Length == 3 ? args[2] : null);
        return 0;
    }
    catch (Exception error) when (error is ArgumentException or IOException or InvalidOperationException
        or FormatException or ArithmeticException or TimeoutException or OperationCanceledException
        or System.Net.Sockets.SocketException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine(error.Message);
        return 2;
    }
}

if (args is ["--passages" or "--horizon", ..])
{
    try
    {
        if (args[0] == "--horizon")
        {
            if (args.Length != 4 || !int.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out int workers))
                throw new ArgumentException("Usage: --horizon file.obr new.svg workers");
            Horizon.Render(args[1], args[2], workers);
            return 0;
        }
        if (args.Length != 3 || !int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out int risk))
            throw new ArgumentException("Usage: --passages file.obr nonnegative-integer-risk");
        Passages.Run(args[1], risk);
        return 0;
    }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
        or FormatException or InvalidOperationException or ArithmeticException)
    {
        Console.Error.WriteLine(error.Message);
        return 2;
    }
    catch (AggregateException error)
    {
        Console.Error.WriteLine(error.Flatten().InnerExceptions[0].Message);
        return 2;
    }
}

if (args is ["--bake-texture" or "--extract-texture" or "--bake-mesh" or "--render-mesh", ..])
{
    if (args.Length != 3 && !(args[0] == "--extract-texture" && args.Length == 4))
    {
        Console.Error.WriteLine("Usage: --bake-texture rule.obr directory or --extract-texture file.obt new.png [level]");
        Console.Error.WriteLine("Usage: --bake-mesh rule.obr new.obm or --render-mesh scene.obm new.png");
        return 2;
    }
    try
    {
        if (args[0] == "--bake-texture") TerrainDemo.Bake(args[1], args[2]);
        else if (args[0] == "--extract-texture")
            TerrainDemo.Extract(args[1], args[2], args.Length == 4 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 0);
        else if (args[0] == "--bake-mesh") SummitDemo.Bake(args[1], args[2]);
        else SummitDemo.Render(args[1], args[2]);
        return 0;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
        or ArithmeticException or ArgumentException or InvalidOperationException or InvalidDataException or NotSupportedException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--current", ..])
{
    int limit = Math.Min(64, Environment.ProcessorCount);
    if (args.Length is not (3 or 4) || (args.Length == 4 &&
        (!int.TryParse(args[3], out limit) || limit is < 1 or > 64)))
    {
        Console.Error.WriteLine("Usage: --current file.obr new.png [workers 1-64]");
        return 2;
    }
    try
    {
        CurrentDemo.Run(args[1], args[2], limit);
        return 0;
    }
    catch (AggregateException ex)
    {
        Console.Error.WriteLine(ex.Flatten().InnerExceptions[0].Message);
        return 1;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
        or ArithmeticException or ArgumentException or InvalidOperationException or NotSupportedException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--pendulum" or "--ricochet" or "--terrain" or "--texture", ..])
{
    bool terrain = args[0] is "--terrain" or "--texture";
    if (terrain ? args.Length is not (3 or 4) : args.Length != (args[0] == "--pendulum" ? 4 : 3))
    {
        Console.Error.WriteLine("Usage: --pendulum file.obr new-data.csv new-plot.png or --ricochet file.obr new-plot.png or --terrain/--texture file.obr new.png [level]");
        return 2;
    }
    try
    {
        if (terrain)
        {
            int? level = args.Length == 4 ? int.Parse(args[3], CultureInfo.InvariantCulture) : null;
            TerrainDemo.Run(args[1], args[2], level, args[0] == "--texture");
        }
        else if (args[0] == "--ricochet") RicochetDemo.Run(args[1], args[2]);
        else PendulumDemo.Run(args[1], args[2], args[3]);
        return 0;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
        or ArithmeticException or ArgumentException or InvalidOperationException or NotSupportedException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--steer" or "--steer-preview", ..])
{
    bool preview = args[0] == "--steer-preview";
    if (args.Length != (preview ? 3 : 2))
    {
        Console.Error.WriteLine("Usage: --steer steering.obr or --steer-preview steering.obr new-image.png");
        return 2;
    }
    try
    {
        var demo = new SteeringDemo(args[1]);
        if (preview) demo.Preview(args[2]);
        else demo.Run();
        return 0;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
        or ArithmeticException or ArgumentException or InvalidOperationException or NotSupportedException
        or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or KeyNotFoundException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--type" or "--paragraph", ..])
{
    if (args.Length != 4)
    {
        Console.Error.WriteLine("Usage: --type or --paragraph rule.obr font.ttf new-image.png");
        return 2;
    }
    try { TypeDemo.Run(args[1], args[2], args[3], args[0] == "--paragraph"); return 0; }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
        or ArithmeticException or ArgumentException or InvalidOperationException or NotSupportedException
        or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or InvalidDataException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--route", ..])
{
    if (args.Length is not (3 or 4))
    {
        Console.Error.WriteLine("Usage: --route file.obr new-route.csv [new-plot.png]");
        return 2;
    }
    try { await RouteDemo.RunAsync(args[1], args[2], args.Length == 4 ? args[3] : null); return 0; }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
        or ArithmeticException or ArgumentException or InvalidOperationException or NotSupportedException
        or OperationCanceledException or System.Net.Sockets.SocketException or InvalidDataException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--wave-info" or "--play-wave", ..])
{
    if (args.Length != 2)
    {
        Console.Error.WriteLine("Usage: --wave-info file.wav or --play-wave file.wav");
        return 2;
    }
    try
    {
        using var file = File.OpenRead(args[1]);
        if (file.Length > 32 * 1024 * 1024) throw new InvalidDataException("WAVE limit is 32 MiB.");
        byte[] bytes = new byte[(int)file.Length];
        file.ReadExactly(bytes);
        var clip = PcmClip.ReadWave(bytes);
        Console.WriteLine($"{clip.FrameCount} frames at {clip.SampleRate} Hz");
        if (args[0] == "--wave-info")
        {
            Console.WriteLine($"Windows PCM16 stereo support: {WindowsAudio.Supports(clip.SampleRate)}");
            return 0;
        }
        if (WindowsAudio.TryPlay(clip.Stereo, clip.SampleRate)) return 0;
        Console.Error.WriteLine("Windows playback unavailable or busy.");
        return 1;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
        or ArgumentException or NotSupportedException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--recover", ..])
{
    if (args.Length != 4)
    {
        Console.Error.WriteLine("Usage: --recover rule.obr culture new-log.jsonl");
        return 2;
    }
    try { RecoveryDemo.Run(args[1], args[2], args[3]); return 0; }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
        or InvalidOperationException or ArithmeticException or NotSupportedException or FormatException
        or System.Text.Json.JsonException or KeyNotFoundException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--rigid", ..])
{
    if (args.Length != 2)
    {
        Console.Error.WriteLine("Usage: --rigid replay.html");
        return 2;
    }
    try { RigidDemo.Export(args[1]); return 0; }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
        or InvalidOperationException or ArithmeticException or NotSupportedException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--impact" or "--replay", ..])
{
    if (args.Length != 3)
    {
        Console.Error.WriteLine("Usage: --impact rule.obr output.wav or --replay rule.obr new.png");
        return 2;
    }
    try
    {
        if (args[0] == "--impact") return await ImpactDemo.RunAsync(args[1], args[2]);
        await ReplayDemo.RunAsync(args[1], args[2]);
        return 0;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
        or ArithmeticException or ArgumentException or InvalidOperationException or NotSupportedException
        or OperationCanceledException or System.Net.Sockets.SocketException or InvalidDataException)
    {
        Console.Error.WriteLine(ex.Message);
        return 1;
    }
}

if (args is ["--script" or "--debug" or "--inspect" or "--trace" or "--check" or "--steps" or "--save-steps" or "--resume-steps", ..])
{
    int inputStart = args[0] switch { "--inspect" => 5, "--debug" => 4, "--steps" => 3, "--save-steps" => 4, "--resume-steps" => 5, _ => 2 };
    if (args.Length < inputStart)
    {
        Console.Error.WriteLine("Usage: --inspect file.obr lines|all count new.html [inputs]");
        Console.Error.WriteLine("Usage: --debug file.obr lines|all count [inputs] (line 0 reports faults only)");
        Console.Error.WriteLine("Usage: --save-steps file.obr count new.obc [inputs] or --resume-steps file.obr count old.obc new.obc [inputs]");
        Console.Error.WriteLine("Usage: --script or --trace file.obr [number ...], --steps file.obr count [number ...] or --check file.obr [name/arity ...]");
        return 2;
    }
    try
    {
        var source = File.ReadAllText(args[1]);
        if (args[0] == "--check")
        {
            var signatures = args.Skip(2).Select(signature =>
            {
                var parts = signature.Split('/');
                if (parts.Length != 2 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int count))
                    throw new FormatException("Expected host signature name/arity.");
                return new HostFunction(parts[0], count, _ => throw new InvalidOperationException("Validation only."));
            }).ToArray();
            var parsed = BrutalScript.Parse(source, signatures);
            Console.WriteLine($"Valid script. Inputs ({parsed.InputNames.Count}): {string.Join(", ", parsed.InputNames)}");
            return 0;
        }
        bool debug = args[0] is "--debug" or "--inspect";
        var report = args[0] == "--inspect" ? new InspectionReport() : null;
        void Capture(ScriptPause pause)
        {
            if (report != null) report.Add(pause);
            else Console.Error.WriteLine(System.Text.Json.JsonSerializer.Serialize(pause));
        }
        var script = !debug ? BrutalScript.Parse(source) : args[2] switch
        {
            "all" => BrutalScript.ParseStepping(source, Capture),
            "0" => BrutalScript.ParseDebug(source),
            _ => BrutalScript.ParseBreakpoints(source, args[2].Split(',')
                .Select(line => int.Parse(line, CultureInfo.InvariantCulture)).ToArray(), Capture)
        };
        bool step = inputStart > 2;
        var inputs = args.Skip(inputStart).Select(s => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
        if (step)
        {
            if (!int.TryParse(args[debug ? 3 : 2], NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count is < 1 or > 10000)
                throw new ArgumentException("Step count must be between 1 and 10000.");
            var instance = script.CreateSession();
            if (args[0] == "--resume-steps")
            {
                using var saved = File.OpenRead(args[3]);
                if (saved.Length > 2 * 1024 * 1024) throw new InvalidDataException("Oversized checkpoint.");
                byte[] bytes = new byte[(int)saved.Length];
                saved.ReadExactly(bytes);
                instance.Restore(bytes);
            }
            for (int i = 0; i < count; i++)
            {
                double result = instance.Step(inputs);
                if (report == null) Console.WriteLine(result.ToString("R", CultureInfo.InvariantCulture));
            }
            if (report != null)
            {
                report.Write(args[4], Path.GetFileName(args[1]), source);
                Console.WriteLine($"Recorded {report.Count} breakpoint hits.");
            }
            if (args[0] is "--save-steps" or "--resume-steps")
            {
                using var output = File.Open(args[inputStart - 1], FileMode.CreateNew, FileAccess.Write);
                output.Write(instance.Save());
            }
        }
        else if (args[0] == "--trace")
        {
            double result = script.RunTraced(inputs, entry =>
                Console.Error.WriteLine(System.Text.Json.JsonSerializer.Serialize(entry)));
            Console.WriteLine(result.ToString("R", CultureInfo.InvariantCulture));
        }
        else Console.WriteLine(script.Run(inputs).ToString("R", CultureInfo.InvariantCulture));
        return 0;
    }
    catch (ScriptRuntimeException fault)
    {
        Console.Error.WriteLine($"Tick {fault.Tick}: {fault.Message}");
        foreach (var site in fault.Frames)
            Console.Error.WriteLine($"  at {site.Function} ({args[1]}:{site.Line}:{site.Column})");
        return 1;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException
        or ArithmeticException or ArgumentException or InvalidOperationException or NotSupportedException or InvalidDataException)
    {
        Console.Error.WriteLine($"{args[1]}: {ex.Message}");
        return 1;
    }
}

if(args.Contains("--scene")||args.Contains("--scene-output"))
{
    bool desktop=args.Contains("--scene");
    GlfwWindow? sceneWindow=null;
    if(desktop)
    {
        sceneWindow=GlfwWindow.TryCreate(960,720,"OpenBRUTAL persistent 3D scene",out string? windowError);
        if(sceneWindow is null){Console.Error.WriteLine(windowError);return 1;}
    }
    using(sceneWindow)
    {
        const int width=640,height=480;
        var status=VulkanRuntime.SceneRenderer.TryCreate(width,height,[MeshData.Cube(),MeshData.Quad()],
            [TextureData.Checker(128,16).WithMipmaps(),TextureData.Solid(185,203,218)],out var renderer,out string? error,window:sceneWindow);
        if(status!=VulkanSmokeStatus.Succeeded||renderer is null)
        {
            Console.WriteLine($"Persistent scene: {status}: {error}");
            return desktop||status==VulkanSmokeStatus.Failed||Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")=="1"?1:0;
        }
        using(renderer)
        {
            var vp=SceneCamera.Perspective(new(2.65f,2,3.5f),new(0,-.1f,0),MathF.PI/3,width/(float)height);
            SceneFrame Frame(float time)=>new(vp,Vector3.Normalize(new Vector3(1,2,3)),.15f,new MeshDraw[]{
                new(0,0,Matrix4x4.CreateScale(1.15f)*Matrix4x4.CreateRotationY(time)),
                new(0,1,Matrix4x4.CreateScale(.55f)*Matrix4x4.CreateRotationY(-time)*Matrix4x4.CreateTranslation(-1.1f,-.29f,.15f)),
                new(1,1,Matrix4x4.CreateScale(5)*Matrix4x4.CreateRotationX(-MathF.PI/2)*Matrix4x4.CreateTranslation(0,-.6f,0))});
            if(desktop)
            {
                var clock=System.Diagnostics.Stopwatch.StartNew();
                while(!sceneWindow!.ShouldClose&&!sceneWindow.IsKeyDown(256))
                {
                    sceneWindow.PollEvents();var result=renderer.PresentFrame(Frame((float)clock.Elapsed.TotalSeconds*.6f));
                    if(result.Status is VulkanPresentStatus.Failed or VulkanPresentStatus.Unavailable){Console.Error.WriteLine(result.Error);return 1;}
                    if(result.Status==VulkanPresentStatus.RecreateRequired)Thread.Sleep(16);
                }
            }
            else
            {
                var a=renderer.SubmitFrame(Frame(.65f));var b=renderer.SubmitFrame(Frame(.9f));
                var first=renderer.Collect(a);var second=renderer.Collect(b);
                if(first.Rgba.Span.SequenceEqual(second.Rgba.Span)){Console.Error.WriteLine("Scene motion did not change the rendered pixels.");return 1;}
                var pathIndex=Array.IndexOf(args,"--scene-output");
                if(pathIndex<0||pathIndex+1>=args.Length){Console.Error.WriteLine("Provide a PPM output path.");return 1;}
                using var file=File.Create(args[pathIndex+1]);first.WritePpm(file);
                Console.WriteLine($"Persistent 3D scene: {renderer.DeviceName}; {first.Width}x{first.Height}, {renderer.Stats.SubmittedFrames} frames; GPU ms={first.GpuMilliseconds:F3}; {args[pathIndex+1]}");
            }
        }
    }
    return 0;
}
if (args.Contains("--present"))
{
    using var window=GlfwWindow.TryCreate(640,480,"OpenBRUTAL Vulkan triangle",out string? error);
    if(window is null){Console.Error.WriteLine(error);return 1;}
    // Rebuilds the scoped reference swapchain for each frame; not a production frame loop.
    while(!window.ShouldClose && !window.IsKeyDown(256))
    {
        window.PollEvents();
        var frame=VulkanRuntime.PresentTriangle(window);
        if(frame.Status is VulkanPresentStatus.Failed or VulkanPresentStatus.Unavailable)
        { Console.Error.WriteLine(frame.Error);return 1; }
        Thread.Sleep(16);
    }
    return 0;
}
using var arena=new NativeArena(4096);
var positions=arena.Allocate<Vector3>(10);
for(int i=0;i<positions.Length;i++)positions[i]=new Vector3(i,0,0);
using var visible=new NativeVector<int>();
var world=new World();
foreach(var p in positions)world.Set(world.Create(),p);
var jobs=new JobGraph([
    new Job("simulate",_=>{foreach(var e in world.Query<Vector3>()){world.TryGet<Vector3>(e,out var p);world.Set(e,p+Vector3.UnitY);}return ValueTask.CompletedTask;}),
    new Job("extract",_=>{foreach(var e in world.Query<Vector3>())visible.Add(e.Index);return ValueTask.CompletedTask;},"simulate")
]);
await jobs.RunAsync(2);
var graph=ResourceSynchronization.Compile([
    new("scene",ResourceKind.Buffer,ResourceUsage.HostWrite),
    new("depth",ResourceKind.Image),new("color",ResourceKind.Image)
],[
    new("lighting",new ResourceUse("depth",ResourceUsage.FragmentSampled),new ResourceUse("color",ResourceUsage.ColorAttachmentWrite)),
    new("geometry",new ResourceUse("scene",ResourceUsage.VertexInput),new ResourceUse("depth",ResourceUsage.DepthAttachmentWrite)),
    new("present",new ResourceUse("color",ResourceUsage.Present))
]);
Console.WriteLine($"Entities: {world.Count}; extracted: {visible.Count}; arena used: {arena.Used} bytes");
Console.WriteLine($"Render graph: {string.Join(" -> ",graph.Graph.Order)} (CPU-side plan only)");
foreach(var b in graph.Barriers)Console.WriteLine($"  {b.BeforePass}: {b.Resource}, {b.OldLayout} -> {b.NewLayout}, {b.Hazard}");
var vk=VulkanRuntime.Inspect();
Console.WriteLine($"Vulkan: loader={vk.LoaderAvailable}; API={vk.ApiVersion}; devices={vk.Devices.Count}; error={vk.Error??"none"}");
Console.WriteLine($"  Extensions: {vk.InstanceExtensions.Count}; layers: {vk.InstanceLayers.Count}");
foreach(var d in vk.Devices)Console.WriteLine($"  {d.Name}: {d.Type}, API {d.ApiVersion}, queues={d.QueueFamilies.Count}");
var smoke=VulkanRuntime.RunBufferFill();
Console.WriteLine($"Vulkan transfer: {smoke.Status}; device={smoke.DeviceName}; verified={smoke.VerifiedWords} words; {smoke.Error??"no error"}");
var triangle=VulkanRuntime.RenderTriangle(320,240);
Console.WriteLine($"Vulkan triangle: {triangle.Status}; {triangle.Width}x{triangle.Height}; coverage={triangle.TrianglePixels}; {triangle.Error??"no error"}");
if (triangle.Status==VulkanSmokeStatus.Succeeded && args.Length==2 && args[0]=="--triangle-output")
{
    using var output=File.Create(args[1]); triangle.WritePpm(output);
    Console.WriteLine($"Screenshot: {args[1]}");
}
bool strict=Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")=="1";
return smoke.Status==VulkanSmokeStatus.Failed || triangle.Status==VulkanSmokeStatus.Failed ||
    (strict && (smoke.Status!=VulkanSmokeStatus.Succeeded || triangle.Status!=VulkanSmokeStatus.Succeeded)) ? 1 : 0;
