using System.Numerics;
using OpenBrutal.Memory;
using OpenBrutal.Collections;
using OpenBrutal.Concurrency;
using OpenBrutal.ECS;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan;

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
