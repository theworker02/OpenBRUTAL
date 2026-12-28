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
    ("Vulkan swapchain policy clamps and handles minimized surfaces", Sync(()=>{
        var caps=new SwapchainCapabilities(2,3,new(uint.MaxValue,uint.MaxValue),new(32,32),new(1024,768),6);
        Eq<SwapchainChoice?>(new(3,new(1024,32),2),SwapchainPolicy.Choose(caps,new(2000,16)));
        Eq<SwapchainChoice?>(null,SwapchainPolicy.Choose(caps,new(0,32)));
        Eq<SwapchainChoice?>(new(2,new(640,480),1),SwapchainPolicy.Choose(caps with {MaxImages=2,Current=new(640,480),CompositeAlphaFlags=1},new(1,1)));
        Throws<ArgumentException>(()=>SwapchainPolicy.Choose(caps with {MaxImages=1},new(100,100)));
    })),
    ("Vulkan validation layer available when required", Sync(()=>{
        if(Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VALIDATION")!="1")return;
        var inspection=VulkanRuntime.Inspect();True(inspection.InstanceLayers.Contains("VK_LAYER_KHRONOS_validation"));
        True((Environment.GetEnvironmentVariable("VK_INSTANCE_LAYERS")??"").Contains("VK_LAYER_KHRONOS_validation",StringComparison.Ordinal));
    })),
    ("Vulkan native window surface and swapchain presentation", Sync(()=>{
        if(Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_WSI")!="1"){Console.WriteLine("  WSI opt-in: set OPENBRUTAL_REQUIRE_WSI=1 with a desktop display.");return;}
        using var window=GlfwWindow.TryCreate(200,160,"OpenBRUTAL WSI test",out string? error);
        if(window is null)throw new Exception(error);
        window.PollEvents();True(!window.ShouldClose);
        var result=VulkanRuntime.PresentTriangle(window);
        if(result.Status!=VulkanPresentStatus.Presented)throw new Exception($"WSI {result.Status}: {result.Error}");
        Eq(new SurfaceExtent(200,160),result.Extent);
        Throws<ArgumentOutOfRangeException>(()=>window.Resize(0,160));
        window.Resize(256,192);
        var deadline=System.Diagnostics.Stopwatch.StartNew();
        do {window.PollEvents();if(window.FramebufferSize==(256,192))break;Thread.Sleep(5);}while(deadline.Elapsed<TimeSpan.FromSeconds(3));
        Eq((256,192),window.FramebufferSize);
        var repeat=VulkanRuntime.PresentTriangle(window);
        Eq(VulkanPresentStatus.Presented,repeat.Status);Eq(new SurfaceExtent(256,192),repeat.Extent);
        window.Dispose();Throws<ObjectDisposedException>(()=>window.PollEvents());
        using var reopened=GlfwWindow.TryCreate(96,64,"OpenBRUTAL WSI teardown test",out error);
        if(reopened is null)throw new Exception(error);
        var final=VulkanRuntime.PresentTriangle(reopened);Eq(VulkanPresentStatus.Presented,final.Status);
        Eq(new SurfaceExtent(96,64),final.Extent);
        Console.WriteLine($"  Presented three native triangle frames (including resize and reopen) on {result.DeviceName}");
    })),
    ("guarded allocation alignment, accounting and disposal", Sync(()=>{
        var tracker=new AllocationTracker();
        using(var a=new GuardedNativeBuffer<int>(tracker,17,"test",128))
        {
            Eq(0L,(long)a.Address%128);True(a.Span.ToArray().All(x=>x==0));a.Span[16]=88;a.Validate();
            using var b=new GuardedNativeBuffer<byte>(tracker,3,"second");
            var snap=tracker.Snapshot();Eq(2,snap.LiveAllocations);Eq(71ul,snap.LiveRequestedBytes);
            True(snap.LiveReservedBytes>=71);Eq(snap.LiveReservedBytes,snap.PeakReservedBytes);
            Sequence(new[]{"test","second"},snap.Outstanding.Select(x=>x.Tag));
        }
        var end=tracker.Snapshot();Eq(0,end.LiveAllocations);Eq(0ul,end.LiveReservedBytes);Eq(2ul,end.ReleasedAllocations);
    })),
    ("guarded buffer detects prefix and suffix damage and still frees", Sync(()=>{
        var tracker=new AllocationTracker();
        var a=new GuardedNativeBuffer<int>(tracker,4);Marshal.WriteByte(a.Address-1,0);
        Throws<InvalidOperationException>(a.Validate);Throws<InvalidOperationException>(a.Dispose);a.Dispose();
        Throws<ObjectDisposedException>(()=>{_=a.Address;});
        var b=new GuardedNativeBuffer<int>(tracker,4);Marshal.WriteByte(b.Address+16,0);
        True(!b.GuardsIntact);Throws<InvalidOperationException>(b.Dispose);
        var snap=tracker.Snapshot();Eq(0,snap.LiveAllocations);Eq(2ul,snap.CorruptedAllocations);
    })),
    ("guarded allocation concurrent ledger stress", Sync(()=>{
        var ledger=new AllocationTracker();Parallel.For(0,1000,i=>{using var buffer=new GuardedNativeBuffer<int>(ledger,10);buffer.Span[0]=i;});
        var result=ledger.Snapshot();Eq(0,result.LiveAllocations);Eq(1000ul,result.TotalAllocations);Eq(1000ul,result.ReleasedAllocations);
    })),
    ("deferred GPU destruction follows serial and FIFO ties", Sync(()=>{
        var queue=new DeferredDisposalQueue();var sequence=new List<int>();
        queue.Retire(3,()=>sequence.Add(3));queue.Retire(1,()=>sequence.Add(1));queue.Retire(3,()=>sequence.Add(4));
        queue.AdvanceCompleted(2);Sequence(new[]{1},sequence);Eq(2,queue.PendingCount);
        queue.Retire(2,()=>sequence.Add(2));queue.AdvanceCompleted(3);Sequence(new[]{1,2,3,4},sequence);
        Eq(0,queue.PendingCount);Throws<ArgumentOutOfRangeException>(()=>queue.AdvanceCompleted(2));
    })),
    ("deferred destruction drains after callback failure", Sync(()=>{
        var queue=new DeferredDisposalQueue();int completed=0;
        queue.Retire(1,()=>throw new IOException());queue.Retire(1,()=>completed++);
        Throws<AggregateException>(()=>queue.AdvanceCompleted(1));Eq(1,completed);Eq(0,queue.PendingCount);
        queue.AdvanceCompleted(1);Eq(1,completed);
    })),
    ("chunk archetype visits contiguous arrays and swap-removes", Sync(()=>{
        var world=new ChunkWorld<int,long>(8);
        var handles=Enumerable.Range(0,19).Select(i=>world.Create(i,i*2L)).ToArray();
        Eq(3,world.ChunkCount);world.Destroy(handles[3]);Eq((18,36L),world.Get(handles[18]));
        var n=world.Create(100,200L);Eq(handles[3].Slot,n.Slot);True(!world.IsAlive(handles[3]));
        int count=0;world.VisitChunks((entities,first,second)=>{Eq(entities.Length,first.Length);for(int i=0;i<first.Length;i++){Eq(first[i]*2L,second[i]);first[i]++;count++;}});
        Eq(19,count);Eq((101,200L),world.Get(n));Throws<InvalidOperationException>(()=>world.Destroy(handles[3]));
        Throws<InvalidOperationException>(()=>world.VisitChunks((_,_,_)=>world.Create(1,2)));Eq(19,world.Count);
        True(!world.IsAlive(new ChunkWorld<int,long>().Create(0,0)));
    })),
    ("chunk archetype randomized dictionary model", Sync(()=>{
        var world=new ChunkWorld<int,long>(7);var expected=new Dictionary<ChunkWorld<int,long>.Handle,(int,long)>();var random=new Random(145);
        for(int i=0;i<6000;i++){
            if(expected.Count==0||(expected.Count<100&&random.Next(2)==0)){var h=world.Create(i,i*3L);expected.Add(h,(i,i*3L));}
            else {var h=expected.Keys.ElementAt(random.Next(expected.Count));Eq(expected[h],world.Get(h));world.Destroy(h);expected.Remove(h);True(!world.IsAlive(h));}
            Eq(expected.Count,world.Count);Eq((expected.Count+6)/7,world.ChunkCount);
        }
        var actual=new Dictionary<ChunkWorld<int,long>.Handle,(int,long)>();world.VisitChunks((e,a,b)=>{for(int i=0;i<e.Length;i++)actual.Add(e[i],(a[i],b[i]));});
        Eq(expected.Count,actual.Count);foreach(var e in expected)Eq(e.Value,actual[e.Key]);
    })),
    ("Vulkan graph barriers map real stage/access/layout flags", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("color",ResourceKind.Image)],[new("draw",new ResourceUse("color",ResourceUsage.ColorAttachmentWrite)),
            new("copy",new ResourceUse("color",ResourceUsage.TransferSource))]);
        var a=VulkanSynchronization.Translate(g.Barriers[0]);Eq(1u,a.SourceStages);Eq(0,a.OldImageLayout);Eq(2,a.NewImageLayout);
        var b=VulkanSynchronization.Translate(g.Barriers[1]);Eq(0x400u,b.SourceStages);Eq(0x100u,b.SourceAccess);
        Eq(0x1000u,b.DestinationStages);Eq(0x800u,b.DestinationAccess);Eq(6,b.NewImageLayout);
        Throws<NotSupportedException>(()=>VulkanSynchronization.Translate(g.Barriers[1] with {DestinationStages=PipelineStages.Present,NewLayout=ResourceLayout.Present}));
    })),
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
    ("scheduler releases successor before unrelated slow job", async () =>
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var graph = new JobGraph([
            new Job("slow", async ct => await gate.Task.WaitAsync(ct)),
            new Job("quick", Noop),
            new Job("successor", _ => { started.TrySetResult(); return ValueTask.CompletedTask; }, "quick")
        ]);
        Task run = graph.RunAsync(2);
        try { await started.Task.WaitAsync(TimeSpan.FromSeconds(5)); True(!run.IsCompleted); }
        finally { gate.TrySetResult(); await run.WaitAsync(TimeSpan.FromSeconds(5)); }
    }),
    ("scheduler fan-in releases exactly once", async () =>
    {
        int done = 0, child = 0;
        var roots = Enumerable.Range(0, 128).Select(i => new Job($"root{i}", _ => { Interlocked.Increment(ref done); return ValueTask.CompletedTask; })).ToArray();
        var graph = new JobGraph(roots.Append(new Job("join", _ => { Eq(128, Volatile.Read(ref done)); Interlocked.Increment(ref child); return ValueTask.CompletedTask; }, roots.Select(r => r.Id).ToArray())));
        await graph.RunAsync(16).WaitAsync(TimeSpan.FromSeconds(5));
        Eq(1, child);
    }),
    ("scheduler parallel graph reuse", async () =>
    {
        int count = 0;
        var graph = new JobGraph(Enumerable.Range(0, 128).Select(i => new Job(i.ToString(), _ => { Interlocked.Increment(ref count); return ValueTask.CompletedTask; }, i == 0 ? [] : [(i-1).ToString()])));
        await Task.WhenAll(graph.RunAsync(4), graph.RunAsync(2), graph.RunAsync(1)).WaitAsync(TimeSpan.FromSeconds(5));
        Eq(384, count);
    }),
    ("scheduler deterministic single-worker order", async () =>
    {
        var order = new List<string>();
        Job JobFor(string name, params string[] deps) => new(name, _ => { order.Add(name); return ValueTask.CompletedTask; }, deps);
        var graph = new JobGraph([JobFor("a"), JobFor("b"), JobFor("c", "a"), JobFor("d", "b"), JobFor("e","c","d")]);
        await graph.RunAsync(1); Sequence(new[]{"a","b","c","d","e"}, order);
        order.Clear(); await graph.RunAsync(1); Sequence(new[]{"a","b","c","d","e"},order);
    }),
    ("scheduler cancellation drains running job and skips dependent", async () =>
    {
        using var cts = new CancellationTokenSource();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ended = 0, dependent = 0;
        var graph = new JobGraph([
            new Job("root", async ct => { started.SetResult(); try { await Task.Delay(Timeout.Infinite, ct); } finally { Interlocked.Increment(ref ended); } }),
            new Job("child", _ => { Interlocked.Increment(ref dependent); return ValueTask.CompletedTask; }, "root")]);
        var run = graph.RunAsync(2, cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5)); cts.Cancel();
        await ThrowsAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(5)));
        Eq(1, ended); Eq(0, dependent);
    }),
    ("scheduler first failure preserved and active worker drained", async () =>
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ended = 0, child = 0;
        var graph = new JobGraph([
            new Job("active", async ct => { started.SetResult(); try { await Task.Delay(Timeout.Infinite, ct); } finally { Interlocked.Increment(ref ended); } }),
            new Job("fail", async ct => { await started.Task.WaitAsync(ct); throw new IOException("original failure"); }),
            new Job("child", _ => { Interlocked.Increment(ref child); return ValueTask.CompletedTask; }, "fail")]);
        await ThrowsAsync<IOException>(() => graph.RunAsync(2).WaitAsync(TimeSpan.FromSeconds(5)));
        Eq(1, ended); Eq(0, child);
    }),
    ("scheduler empty and wave baseline", async () =>
    {
        await new JobGraph([]).RunAsync(1); int complete=0;
        var g=new JobGraph([new Job("a", _=>{complete=1;return ValueTask.CompletedTask;}),new Job("b", _=>{Eq(1,complete);complete=2;return ValueTask.CompletedTask;},"a")]);
        await g.RunWavesAsync(2); Eq(2,complete);
    }),
    ("scheduler seeded random DAG stress", async () =>
    {
        var r = new Random(205); const int size=300;
        int[][] deps = Enumerable.Range(0,size).Select(i=>Enumerable.Range(0,i).Where(_=>r.Next(20)==0).ToArray()).ToArray();
        for (int trial=0;trial<8;trial++)
        {
            int[] seen = new int[size];
            var jobs=Enumerable.Range(0,size).Select(i=>new Job(i.ToString(),_=>{
                foreach(int d in deps[i])Eq(1,Volatile.Read(ref seen[d]));
                Eq(1,Interlocked.Increment(ref seen[i]));return ValueTask.CompletedTask;
            },deps[i].Select(x=>x.ToString()).ToArray())).Reverse().ToArray();
            await new JobGraph(jobs).RunAsync(8).WaitAsync(TimeSpan.FromSeconds(5));
            True(seen.All(x=>x==1));
        }
    }),
    ("ECS spawn and query", Sync(()=>{var w=new World();var a=w.Create();var b=w.Create();w.Set(a,1);w.Set(b,2);w.Set(a,1.0f);Sequence(new[]{a},w.Query<int,float>());True(w.TryGet<int>(b,out int v));Eq(2,v);Eq(2,w.Count);})),
    ("ECS destroy retires handles and removes components", Sync(()=>{var w=new World();var a=w.Create();w.Set(a,3);w.Destroy(a);var b=w.Create();Eq(a.Index,b.Index);True(!w.IsAlive(a));True(!w.TryGet<int>(b,out _));Throws<InvalidOperationException>(()=>w.Set(a,3));})),
    ("ECS sparse swap and foreign entity", Sync(()=>{var a=new World();var b=new World();var e=a.Create();var f=a.Create();a.Set(e,1);a.Set(f,2);a.Remove<int>(e);True(a.TryGet<int>(f,out int v));Eq(2,v);Throws<InvalidOperationException>(()=>a.Set(b.Create(),1));})),
    ("render graph sorts and records lifetimes", Sync(()=>{var g=RenderGraph.Compile([new RenderPass("lighting",["depth"],["color"]),new RenderPass("geometry",["vertices"],["depth"]),new RenderPass("present",["color"],[])],["vertices"]);Sequence(new[]{"geometry","lighting","present"},g.Order);Eq(new ResourceLifetime("depth",0,1,false),g.Lifetimes.Single(x=>x.Resource=="depth"));})),
    ("render graph rejects ambiguous/cyclic dependencies", Sync(()=>{Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",["x"],[])]));Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",["x"],["y"]),new RenderPass("q",["y"],["x"])]));Throws<ArgumentException>(()=>RenderGraph.Compile([new RenderPass("p",[],["x"]),new RenderPass("q",[],["x"])]));})),
    ("sync graph initial image and RAW layout transition", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("image",ResourceKind.Image)],
            [new("read",new ResourceUse("image",ResourceUsage.FragmentSampled)),new("write",new ResourceUse("image",ResourceUsage.ColorAttachmentWrite))]);
        Sequence(new[]{"write","read"},g.Graph.Order); Eq(2,g.Barriers.Count);
        var a=g.Barriers[0]; Eq(ResourceLayout.Undefined,a.OldLayout); Eq(ResourceLayout.ColorAttachment,a.NewLayout); Eq(ResourceHazard.LayoutTransition,a.Hazard);
        var b=g.Barriers[1]; Eq(ResourceHazard.ReadAfterWrite|ResourceHazard.LayoutTransition,b.Hazard); Eq(ResourceAccess.ColorWrite,b.SourceAccess); Eq(ResourceAccess.SampledRead,b.DestinationAccess);
    })),
    ("sync graph later readers retain earlier write scope", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("img",ResourceKind.Image)],[
            new("produce",new ResourceUse("img",ResourceUsage.TransferDestination)),
            new("fragment",new ResourceUse("img",ResourceUsage.FragmentSampled)),
            new("compute",new ResourceUse("img",ResourceUsage.ComputeSampled))]);
        var last=g.Barriers[^1]; Eq(ResourceHazard.ReadAfterWrite,last.Hazard);
        True(last.SourceAccess.HasFlag(ResourceAccess.TransferWrite)); True(last.SourceStages.HasFlag(PipelineStages.FragmentShader)); Eq(PipelineStages.ComputeShader,last.DestinationStages);
    })),
    ("sync graph imported host-written buffer", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("upload",ResourceKind.Buffer,ResourceUsage.HostWrite)],
            [new("draw",new ResourceUse("upload",ResourceUsage.VertexInput))]);
        Eq(1,g.Barriers.Count); var b=g.Barriers[0]; Eq(ResourceHazard.ReadAfterWrite,b.Hazard);
        Eq(ResourceLayout.NotApplicable,b.NewLayout); Eq(PipelineStages.Host,b.SourceStages); Eq(ResourceAccess.VertexRead,b.DestinationAccess);
    })),
    ("sync graph imported read-read same layout no hazard", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("vertices",ResourceKind.Buffer,ResourceUsage.VertexInput)],
            [new("drawA",new ResourceUse("vertices",ResourceUsage.VertexInput)),new("drawB",new ResourceUse("vertices",ResourceUsage.VertexInput))]);
        Eq(0,g.Barriers.Count);
    })),
    ("sync graph transient buffer write needs no layout transition", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("buffer",ResourceKind.Buffer)],
            [new("copy",new ResourceUse("buffer",ResourceUsage.TransferDestination)),new("map",new ResourceUse("buffer",ResourceUsage.HostRead))]);
        Eq(1,g.Barriers.Count); Eq(ResourceAccess.HostRead,g.Barriers[0].DestinationAccess);
    })),
    ("sync graph invalid usage and declarations", Sync(()=>{
        Throws<ArgumentException>(()=>ResourceSynchronization.Describe(ResourceKind.Buffer,ResourceUsage.ColorAttachmentWrite));
        Throws<ArgumentException>(()=>ResourceSynchronization.Describe(ResourceKind.Image,ResourceUsage.VertexInput));
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([new("x",ResourceKind.Buffer),new("x",ResourceKind.Buffer)],[]));
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([],[new("read",new ResourceUse("missing",ResourceUsage.VertexInput))]));
    })),
    ("sync graph rejects missing writers and duplicate usage", Sync(()=>{
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([new("x",ResourceKind.Buffer)],[new("read",new ResourceUse("x",ResourceUsage.VertexInput))]));
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([new("x",ResourceKind.Buffer)],[new("pass",new ResourceUse("x",ResourceUsage.TransferDestination),new ResourceUse("x",ResourceUsage.VertexInput))]));
        Throws<ArgumentException>(()=>ResourceSynchronization.Compile([new("x",ResourceKind.Buffer,ResourceUsage.HostWrite)],[new("write",new ResourceUse("x",ResourceUsage.TransferDestination))]));
    })),
    ("sync graph present transition retains old writers", Sync(()=>{
        var g=ResourceSynchronization.Compile([new("frame",ResourceKind.Image)],[new("draw",new ResourceUse("frame",ResourceUsage.ColorAttachmentWrite)),new("present",new ResourceUse("frame",ResourceUsage.Present))]);
        var b=g.Barriers[^1];Eq(ResourceLayout.Present,b.NewLayout);Eq(ResourceAccess.ColorWrite,b.SourceAccess);
    })),
    ("Vulkan queue selection and implicit transfer support", Sync(()=>{
        var devices=new[]{new VulkanDeviceInfo(0,"cpu",VulkanDeviceType.Cpu,new(1,0,0),0,0,[new(0,VulkanQueueCapabilities.Graphics,1)]),
        new VulkanDeviceInfo(1,"gpu",VulkanDeviceType.DiscreteGpu,new(1,0,0),1,2,[new(0,VulkanQueueCapabilities.Graphics|VulkanQueueCapabilities.Compute,1),new(1,VulkanQueueCapabilities.Transfer,1),new(2,VulkanQueueCapabilities.Compute,0)])};
        Eq<VulkanDeviceSelection?>(new(1,1),VulkanDeviceSelector.Select(devices,VulkanQueueCapabilities.Transfer));
        Eq<VulkanDeviceSelection?>(new(1,0),VulkanDeviceSelector.Select(devices,VulkanQueueCapabilities.Graphics|VulkanQueueCapabilities.Transfer));
        Eq<VulkanDeviceSelection?>(null,VulkanDeviceSelector.Select(devices[..1],VulkanQueueCapabilities.Compute));
        Throws<ArgumentOutOfRangeException>(()=>VulkanDeviceSelector.Select(devices,VulkanQueueCapabilities.None));
    })),
    ("Vulkan ABI structure sizes and member offsets", Sync(VerifyVulkanAbi)),
    ("Vulkan native buffer fill and readback", Sync(()=>{
        Throws<ArgumentOutOfRangeException>(()=>VulkanRuntime.RunBufferFill(wordCount:0));
        var result=VulkanRuntime.RunBufferFill(0xA1B2C3D4,4096);
        if(result.Status==VulkanSmokeStatus.Unavailable && Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1")
        { Console.WriteLine($"  Vulkan integration skipped: {result.Error}"); return; }
        if(result.Status!=VulkanSmokeStatus.Succeeded)throw new Exception($"Vulkan smoke {result.Status}: {result.Error}");
        Eq(4096,result.VerifiedWords);Eq(0xA1B2C3D4u,result.Pattern);True(result.DeviceName is not null);
        Console.WriteLine($"  Verified {result.VerifiedWords} GPU-written words on {result.DeviceName}");
        var repeat=VulkanRuntime.RunBufferFill(0x12345678,257);
        Eq(VulkanSmokeStatus.Succeeded,repeat.Status);Eq(257,repeat.VerifiedWords);
    })),
    ("Vulkan graphics triangle and screenshot readback", Sync(()=>{
        Throws<ArgumentOutOfRangeException>(()=>VulkanRuntime.RenderTriangle(0,64));
        Throws<ArgumentOutOfRangeException>(()=>VulkanRuntime.RenderTriangle(64,4096));
        var result=VulkanRuntime.RenderTriangle(127,93);
        if(result.Status==VulkanSmokeStatus.Unavailable && Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_VULKAN")!="1")
        { Console.WriteLine($"  Vulkan graphics skipped: {result.Error}"); return; }
        if(result.Status!=VulkanSmokeStatus.Succeeded)throw new Exception($"Vulkan graphics {result.Status}: {result.Error}");
        Eq(127*93*4,result.Rgba.Length);
        True(result.TrianglePixels>2800 && result.TrianglePixels<3400);
        Sequence(new byte[]{0,0,255,255},result.Rgba.Span[..4].ToArray());
        Sequence(new byte[]{255,64,0,255},result.Rgba.Span.Slice((46*127+63)*4,4).ToArray());
        using var ppm=new MemoryStream(); result.WritePpm(ppm); Eq(127*93*3+14,(int)ppm.Length);
        var repeat=VulkanRuntime.RenderTriangle(127,93);
        Eq(VulkanSmokeStatus.Succeeded,repeat.Status); Sequence(result.Rgba.ToArray(),repeat.Rgba.ToArray());
        Console.WriteLine($"  Verified {result.Width*result.Height} RGBA pixels, {result.TrianglePixels} triangle pixels on {result.DeviceName}");
    })),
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
static void VerifyVulkanAbi()
{
    string? fixture=Environment.GetEnvironmentVariable("OPENBRUTAL_VULKAN_ABI_FIXTURE");
    if(fixture is null && OperatingSystem.IsLinux() && RuntimeInformation.ProcessArchitecture==Architecture.X64)
        fixture=Path.Combine(AppContext.BaseDirectory,"layout-linux-x64.txt");
    if(fixture is null){Console.WriteLine("  No native layout fixture for this platform; skipped.");return;}
    int checks=0;
    var assembly=typeof(VulkanRuntime).Assembly;
    foreach(string line in File.ReadLines(fixture))
    {
        string[] parts=line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length!=3)throw new Exception("Invalid ABI fixture row: "+line);
        string[] member=parts[0].Split('.');
        Type t=assembly.GetType("OpenBrutal.Vulkan.Generated."+member[0],throwOnError:true)!;
        long actual=parts[1]=="size"?Marshal.SizeOf(t):Marshal.OffsetOf(t,member[1]).ToInt64();
        long expected=long.Parse(parts[2],System.Globalization.CultureInfo.InvariantCulture);
        if(actual!=expected)throw new Exception($"{parts[0]} {parts[1]}: C {expected}, managed {actual}");
        checks++;
    }
    True(checks>=605);Console.WriteLine($"  Verified {checks} native C layout values.");
}
static string CLibrary()=>OperatingSystem.IsWindows()?"ucrtbase.dll":"libc.so.6";

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int AbsFn(int value);

readonly record struct CollisionKey(int Value) { public override int GetHashCode() => 1; }
