using System.Numerics;
using System.Runtime.InteropServices;
using OpenBrutal.Core;
using OpenBrutal.Memory;
using OpenBrutal.Collections;
using OpenBrutal.Interop;
using OpenBrutal.Mathematics;
using OpenBrutal.Concurrency;
using OpenBrutal.ECS;
using OpenBrutal.Graphics;
using OpenBrutal.Vulkan;

var tests = new (string Name, Func<Task> Run)[]
{
    ("alignment power-of-two and overflow", Sync(() => { Eq((nuint)64, Guard.AlignUp(33,64)); Throws<ArgumentOutOfRangeException>(() => Guard.AlignUp(1,3)); Throws<OverflowException>(() => Guard.AlignUp(nuint.MaxValue,64)); })),
    ("fixed step preserves backlog", Sync(() => { var c = new FixedStepClock(TimeSpan.FromMilliseconds(10),2); var frames = new List<ulong>(); Eq(2,c.Advance(TimeSpan.FromMilliseconds(35),f=>frames.Add(f.Frame))); Eq(15.0,c.Pending.TotalMilliseconds); Eq(1,c.Advance(TimeSpan.Zero,f=>frames.Add(f.Frame))); Sequence(new ulong[]{1,2,3},frames); })),
    ("buffer alignment, zeroing, mutation", Sync(() => { using var b = new NativeBuffer<long>(17,128); Eq(0L,(long)b.Address%128); True(b.Span.ToArray().All(v=>v==0)); b.Span[16]=42; Eq(42L,b.Span[16]); })),
    ("buffer zero length", Sync(() => { using var b=new NativeBuffer<byte>(0); Eq(0,b.Span.Length); Eq((nint)0,b.Address); })),
    ("buffer disposed", Sync(() => { var b=new NativeBuffer<int>(2); b.Dispose(); b.Dispose(); Throws<ObjectDisposedException>(()=>{ _=b.Span.Length; }); })),
    ("arena alignment and high-water", Sync(() => { using var a=new NativeArena(256); a.Allocate<byte>(3).Fill(7); a.Allocate<long>(2,16).Fill(11); Eq((nuint)32,a.Used); a.Reset(); Eq((nuint)0,a.Used); Eq((nuint)32,a.HighWatermark); })),
    ("arena failure preserves offset", Sync(() => { using var a=new NativeArena(64); a.Allocate<int>(4); Throws<OutOfMemoryException>(()=>a.Allocate<byte>(100)); Eq((nuint)16,a.Used); Throws<ArgumentOutOfRangeException>(()=>a.Allocate<int>(1,128)); })),
    ("arena reset clearing", Sync(() => { using var a=new NativeArena(64); a.Allocate<int>(4).Fill(5); a.Reset(clear:true); True(a.Allocate<int>(4,clear:false).ToArray().All(x=>x==0)); })),
    ("pool full and recycle", Sync(() => { using var p=new NativePool<int>(2); var a=p.Rent(3); var b=p.Rent(4); Throws<InvalidOperationException>(()=>p.Rent()); p.Return(a); var c=p.Rent(5); Eq(a.Slot,c.Slot); True(a.Generation!=c.Generation); Eq(5,p.Get(c)); Eq(4,p.Get(b)); Throws<InvalidOperationException>(()=>p.Return(a)); })),
    ("pool foreign handles and type identity", Sync(() => { using var p=new NativePool<int>(1); using var q=new NativePool<int>(1); using var r=new NativePool<long>(1); var a=p.Rent(); var b=q.Rent(); var c=r.Rent(); True(!p.IsAlive(b)); True(!p.IsAlive(c)); p.Set(a,99); Eq(99,p.Get(a)); })),
    ("pool randomized model", Sync(() => { using var p=new NativePool<int>(64); var r=new Random(420); var live=new Dictionary<PoolHandle,int>(); for(int i=0;i<10000;i++){ if(live.Count==0||(live.Count<64&&r.Next(2)==0)){int v=r.Next();live.Add(p.Rent(v),v);}else{var key=live.Keys.ElementAt(r.Next(live.Count));Eq(live[key],p.Get(key));p.Return(key);True(!p.IsAlive(key));live.Remove(key);} Eq(live.Count,p.Count); } })),
    ("vector growth and bounds", Sync(() => { using var v=new NativeVector<int>(0); for(int i=0;i<1000;i++)v.Add(i); Eq(1000,v.Count); Eq(999,v.Pop()); Eq(0,v.RemoveAtSwapBack(0)); Eq(998,v[0]); Throws<ArgumentOutOfRangeException>(()=>{_=v[-1];}); v.Clear(); Throws<InvalidOperationException>(()=>v.Pop()); })),
    ("vector randomized list model", Sync(() => { using var v=new NativeVector<int>(1); var l=new List<int>(); var r=new Random(73); for(int k=0;k<15000;k++){if(l.Count==0||r.Next(2)==0){int x=r.Next();l.Add(x);v.Add(x);}else{int i=r.Next(l.Count);Eq(l[i],v.RemoveAtSwapBack(i));l[i]=l[^1];l.RemoveAt(l.Count-1);} Sequence(l,v.Span.ToArray());} })),
    ("ring wraps and rejects overflow", Sync(() => { using var q=new NativeRingQueue<int>(2);True(q.TryEnqueue(1));True(q.TryEnqueue(2));True(!q.TryEnqueue(3));True(q.TryDequeue(out int a));Eq(1,a);True(q.TryEnqueue(3));True(q.TryDequeue(out a));Eq(2,a);True(q.TryDequeue(out a));Eq(3,a);True(!q.TryDequeue(out _)); })),
    ("ring randomized FIFO model", Sync(() => { using var q=new NativeRingQueue<int>(17);var m=new Queue<int>();var r=new Random(21);for(int i=0;i<10000;i++){if(r.Next(2)==0){bool ok=q.TryEnqueue(i);Eq(m.Count<17,ok);if(ok)m.Enqueue(i);}else{bool ok=q.TryDequeue(out int x);Eq(m.TryDequeue(out int y),ok);Eq(y,x);}Eq(m.Count,q.Count);} })),
    ("hash map growth, update and deletion", Sync(()=>{using var m=new NativeHashMap<int,long>(4);for(int i=0;i<1000;i++)True(m.Set(i,i*2L));Eq(1000,m.Count);True(!m.Set(400,77));True(m.TryGetValue(400,out long v));Eq(77L,v);for(int i=0;i<500;i++)True(m.Remove(i));True(!m.TryGetValue(400,out _));for(int i=500;i<1000;i++){True(m.TryGetValue(i,out v));Eq(i*2L,v);}m.Clear();Eq(0,m.Count);})),
    ("hash map constant hash collision and tombstones", Sync(()=>{using var m=new NativeHashMap<CollisionKey,int>(4);for(int i=0;i<50;i++)m.Set(new(i),i);for(int i=0;i<50;i+=2)m.Remove(new(i));for(int i=1;i<50;i+=2){True(m.TryGetValue(new(i),out int v));Eq(i,v);}for(int i=50;i<250;i++)m.Set(new(i),i);Eq(225,m.Count);})),
    ("hash map randomized dictionary model", Sync(()=>{using var m=new NativeHashMap<int,int>(4);var d=new Dictionary<int,int>();var r=new Random(93);for(int i=0;i<20000;i++){int k=r.Next(-200,200);switch(r.Next(3)){case 0:int v=r.Next();Eq(!d.ContainsKey(k),m.Set(k,v));d[k]=v;break;case 1:Eq(d.Remove(k),m.Remove(k));break;default:Eq(d.TryGetValue(k,out int a),m.TryGetValue(k,out int b));Eq(a,b);break;}Eq(d.Count,m.Count);}foreach(var pair in d){True(m.TryGetValue(pair.Key,out int v));Eq(pair.Value,v);}})),
    ("native loading missing library", Sync(() => True(!NativeModule.TryLoad("openbrutal-test-does-not-exist-017",out _)))),
    ("native C ABI call", Sync(() => { using var m=NativeModule.Load(CLibrary()); True(m.HasExport("abs")); True(!m.HasExport("openbrutal_missing_abc")); Eq(42,m.Invoke<AbsFn,int>("abs",f=>f(-42))); })),
    ("native dispose while borrowed", Sync(() => { var m=NativeModule.Load(CLibrary()); Eq(7,m.Invoke<AbsFn,int>("abs",f=>{m.Dispose();return f(-7);}));Throws<ObjectDisposedException>(()=>m.HasExport("abs")); })),
    ("SRT and quaternion convention", Sync(() => { var t=new Transform(new Vector3(10,0,0),Quaternion.CreateFromAxisAngle(Vector3.UnitZ,MathF.PI/2),new Vector3(2));var v=t.TransformPoint(Vector3.UnitX);Near(10,v.X);Near(2,v.Y); })),
    ("invalid quaternion", Sync(() => Throws<InvalidOperationException>(()=>new Transform(Vector3.Zero,default,Vector3.One).ToMatrix()))),
    ("AABB intersects and tangent", Sync(() => { var a=new Aabb(Vector3.Zero,Vector3.One);True(a.Contains(Vector3.One));True(a.Intersects(new Aabb(Vector3.One,new Vector3(2))));True(!a.Intersects(new Aabb(new Vector3(2),new Vector3(3))));True(a.IntersectRay(new Vector3(-1,1,0),Vector3.UnitX,out float distance));Near(1,distance); })),
    ("AABB parallel, inside, zero and negative rays", Sync(() => { var a=new Aabb(Vector3.Zero,Vector3.One);True(!a.IntersectRay(new Vector3(2,2,0),Vector3.UnitX,out _));True(a.IntersectRay(new Vector3(.5f),Vector3.UnitX,out float d));Near(0,d);True(a.IntersectRay(new Vector3(2,.5f,.5f),-Vector3.UnitX,out d));Near(1,d);True(!a.IntersectRay(Vector3.Zero,Vector3.Zero,out _)); })),
    ("AABB rejects NaN", Sync(()=>Throws<ArgumentException>(()=>new Aabb(new Vector3(float.NaN),Vector3.One)))),
    ("job dependency order", async () => { int a=0,b=0; var graph=new JobGraph([new Job("child",_=>{Eq(1,a);Eq(1,b);return ValueTask.CompletedTask;},"a","b"), new Job("a",_=>{a=1;return ValueTask.CompletedTask;}),new Job("b",_=>{b=1;return ValueTask.CompletedTask;})]); Eq(2,graph.Levels.Count);await graph.RunAsync(2); }),
    ("job cycles and missing dependencies", Sync(()=>{Throws<ArgumentException>(()=>new JobGraph([new Job("x",Noop,"y"),new Job("y",Noop,"x")]));Throws<ArgumentException>(()=>new JobGraph([new Job("x",Noop,"absent")]));Throws<ArgumentException>(()=>new JobGraph([new Job("x",Noop),new Job("x",Noop)]));})),
    ("job failure skips dependent", async () => { bool ran=false;var g=new JobGraph([new Job("a",_=>throw new InvalidOperationException()),new Job("b",_=>{ran=true;return ValueTask.CompletedTask;},"a")]);await ThrowsAsync<InvalidOperationException>(()=>g.RunAsync(2));True(!ran); }),
    ("job pre-cancelled", async () => { using var c=new CancellationTokenSource();c.Cancel();var g=new JobGraph([new Job("a",_=>throw new Exception("must not run"))]);await ThrowsAsync<OperationCanceledException>(()=>g.RunAsync(2,c.Token)); }),
    ("job bounded workers", async () => { int active=0,peak=0,complete=0;object gate=new();var g=new JobGraph(Enumerable.Range(0,20).Select(i=>new Job(i.ToString(),async token=>{lock(gate){active++;peak=Math.Max(peak,active);}await Task.Delay(5,token);lock(gate){active--;complete++;}})));await g.RunAsync(3);Eq(20,complete);True(peak<=3&&peak>=1); }),
    ("job graph snapshots dependencies", Sync(()=>{string[] deps=["a"];var g=new JobGraph([new Job("a",Noop),new Job("b",Noop,deps)]);deps[0]="bad";Sequence(new[]{"b"},g.Levels[1]);})),
    ("ECS spawn and query", Sync(()=>{var w=new World();var a=w.Create();var b=w.Create();w.Set(a,1);w.Set(b,2);w.Set(a,1.0f);Sequence(new[]{a},w.Query<int,float>());True(w.TryGet<int>(b,out int v));Eq(2,v);Eq(2,w.Count);})),
    ("ECS destroy retires handles and removes components", Sync(()=>{var w=new World();var a=w.Create();w.Set(a,3);w.Destroy(a);var b=w.Create();Eq(a.Index,b.Index);True(!w.IsAlive(a));True(!w.TryGet<int>(b,out _));Throws<InvalidOperationException>(()=>w.Set(a,3));})),
    ("ECS sparse swap and foreign entity", Sync(()=>{var a=new World();var b=new World();var e=a.Create();var f=a.Create();a.Set(e,1);a.Set(f,2);a.Remove<int>(e);True(a.TryGet<int>(f,out int v));Eq(2,v);Throws<InvalidOperationException>(()=>a.Set(b.Create(),1));})),
    ("render graph sorts and records lifetimes", Sync(()=>{var g=RenderGraph.Compile([new RenderPass("lighting",["depth"],["color"]),new RenderPass("geometry",["vertices"],["depth"]),new RenderPass("present",["color"],[])],["vertices"]);Sequence(new[]{"geometry","lighting","present"},g.Order);Eq(new ResourceLifetime("depth",0,1,false),g.Lifetimes.Single(x=>x.Resource=="depth"));})),
    ("render graph rejects ambiguous/cyclic dependencies", Sync(()=>{Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",["x"],[])]));Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",["x"],["y"]),new RenderPass("q",["y"],["x"])]));Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",[],["x"]),new RenderPass("q",[],["x"])]));})),
    ("Vulkan version decoding", Sync(()=>Eq(new VulkanVersion(1,3,280),VulkanVersion.Decode((1u<<22)|(3u<<12)|280u)))),
    ("Vulkan optional loader probe", Sync(()=>{var result=VulkanProbe.Probe();if(result.PhysicalDeviceCount is not null){True(result.LoaderAvailable);True(result.ApiVersion is not null);Eq<string?>(null,result.Error);}else{True(result.Error is not null);Console.WriteLine($"  Vulkan integration unavailable: {result.Error}");}}))
};

int failures=0;
foreach(var test in tests)
{
    try { await test.Run(); Console.WriteLine($"PASS {test.Name}"); }
    catch(Exception e) { failures++; Console.Error.WriteLine($"FAIL {test.Name}: {e}"); }
}
Console.WriteLine($"{tests.Length-failures}/{tests.Length} tests passed.");
return failures==0?0:1;

static Func<Task> Sync(Action action)=>()=>{action();return Task.CompletedTask;};
static ValueTask Noop(CancellationToken _)=>ValueTask.CompletedTask;
static void Eq<T>(T expected,T actual){if(!EqualityComparer<T>.Default.Equals(expected,actual))throw new Exception($"Expected {expected}, got {actual}.");}
static void True(bool value){if(!value)throw new Exception("Condition was false.");}
static void Near(float a,float b){if(!float.IsFinite(b)||MathF.Abs(a-b)>1e-4f)throw new Exception($"Expected {a}, got {b}.");}
static void Sequence<T>(IEnumerable<T> a,IEnumerable<T> b){if(!a.SequenceEqual(b))throw new Exception("Sequences differ.");}
static void Throws<T>(Action a) where T:Exception {try{a();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
static async Task ThrowsAsync<T>(Func<Task> a) where T:Exception {try{await a();}catch(T){return;}throw new Exception($"Expected {typeof(T).Name}.");}
static string CLibrary()=>OperatingSystem.IsWindows()?"ucrtbase.dll":"libc.so.6";

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int AbsFn(int value);

readonly record struct CollisionKey(int Value) { public override int GetHashCode() => 1; }
