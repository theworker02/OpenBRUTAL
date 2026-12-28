using System.Numerics;
using OpenBrutal.Memory;
using OpenBrutal.Collections;
using OpenBrutal.Concurrency;
using OpenBrutal.ECS;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan;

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
return smoke.Status==VulkanSmokeStatus.Failed || (Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")=="1" && smoke.Status!=VulkanSmokeStatus.Succeeded) ? 1 : 0;
