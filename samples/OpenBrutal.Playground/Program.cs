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
var graph=RenderGraph.Compile([
    new RenderPass("lighting",["depth"],["color"]),
    new RenderPass("geometry",["scene"],["depth"]),
    new RenderPass("present",["color"],[])
],["scene"]);
Console.WriteLine($"Entities: {world.Count}; extracted: {visible.Count}; arena used: {arena.Used} bytes");
Console.WriteLine($"Render graph: {string.Join(" -> ",graph.Order)} (CPU-side plan only)");
var vk=VulkanProbe.Probe();
Console.WriteLine($"Vulkan: loader={vk.LoaderAvailable}; API={vk.ApiVersion}; devices={vk.PhysicalDeviceCount}; error={vk.Error??"none"}");
