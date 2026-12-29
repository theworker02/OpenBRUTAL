using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using OpenBrutal.Collections;
using OpenBrutal.Memory;
using OpenBrutal.ECS;
using OpenBrutal.Concurrency;
using OpenBrutal.Graphics;
using OpenBrutal.Scripting;

int n=args.Length==0?100_000:int.Parse(args[0]);
if(n<1||n>1_000_000)throw new ArgumentOutOfRangeException(nameof(n));
bool ecsOnly=args.Length==2&&args[1]=="--ecs-only";
if(args.Length>2||(args.Length==2&&!ecsOnly))throw new ArgumentException("Usage: [entity count] [--ecs-only]");
const int trials=7;
long checksum=0;
var results=new List<object>();
if(!ecsOnly){
var studio = new LightStudio(
    [new(new(0,1,0),1,new(.8f,.25f,.1f)),new(new(2,.5f,0),.5f,Vector3.One,Emission:new(2,0,0))],
    [new(new(1,4,1),new(20),.5f)]);
foreach (int workers in new[] { 1, 4 })
{
    Measure($"studio-160x96-{workers}", () =>
    {
        var image = studio.Render(160,96,new(0,2,6),new(0,1,0),.7f,workers);
        long sum = 0;
        foreach (byte channel in image.Rgba) sum += channel;
        checksum = sum;
    },160*96);
}
using var frontier = new NativePriorityQueue<int>(n);
Measure("native-priority-roundtrip", () =>
{
    for (int i = 0; i < n; i++) frontier.TryEnqueue(i, i % 127);
    long total = 0;
    while (frontier.TryDequeue(out int value, out _)) total += value;
    checksum = total;
});
var query = BrutalScript.Parse("input x; let a=[1,2,3,4]; return fold(a,x,s,v:s+v);");
Measure("script-fold-four", () =>
{
    long total = 0;
    for (int i = 0; i < n; i++) total += (long)query.Run(i);
    checksum = total;
});
var rule = BrutalScript.Parse("input hp; input force; return force < 1 ? hp : max(0, hp - force * force);");
Measure("impact-csharp", () =>
{
    long sum = 0;
    for (int i = 0; i < n; i++)
    {
        double force = i % 12;
        sum += (long)(force < 1 ? 100 : Math.Max(0, 100 - force * force));
    }
    checksum = sum;
});
long expected = checksum;
Measure("impact-script-parsed", () =>
{
    long sum = 0;
    double[] inputs = [100, 0];
    for (int i = 0; i < n; i++)
    {
        inputs[1] = i % 12;
        sum += (long)rule.Run(inputs);
    }
    if (sum != expected) throw new InvalidOperationException("Script checksum mismatch.");
    checksum = sum;
});
Measure("managed-list-add-sum",()=>{var v=new List<int>(n);for(int i=0;i<n;i++)v.Add(i);long sum=0;foreach(int i in v)sum+=i;checksum=sum;});
Measure("native-vector-add-sum",()=>{using var v=new NativeVector<int>(n);for(int i=0;i<n;i++)v.Add(i);long sum=0;foreach(int i in v.Span)sum+=i;checksum=sum;});
Measure("arena-allocate-write",()=>{using var a=new NativeArena(checked(n*64));long sum=0;for(int i=0;i<n;i++){var s=a.Allocate<int>(1);s[0]=i;sum+=s[0];}checksum=sum;});
Measure("pool-rent-return",()=>{using var p=new NativePool<int>(n);var handles=new PoolHandle[n];for(int i=0;i<n;i++)handles[i]=p.Rent(i);long sum=0;foreach(var h in handles){sum+=p.Get(h);p.Return(h);}checksum=sum;});
Measure("managed-dictionary",()=>{var m=new Dictionary<int,int>(n);for(int i=0;i<n;i++)m[i]=i;long sum=0;for(int i=0;i<n;i++)sum+=m[i];checksum=sum;});
Measure("native-hash-map",()=>{using var m=new NativeHashMap<int,int>(n);for(int i=0;i<n;i++)m.Set(i,i);long sum=0;for(int i=0;i<n;i++){m.TryGetValue(i,out int x);sum+=x;}checksum=sum;});
{
    var world = new ArchetypeWorld();
    for (int i = 0; i < n; i++)
    {
        var entity = world.Create();
        world.Set(entity, i);
        world.Set(entity, 0L);
    }
    var plan = new ArchetypeWorld.SystemPipeline()
        .Update<int>("index", (e, _) => e.Slot)
        .Update<long>("clear", (_, _) => 0)
        .Update<long, int>("accumulate", (_, value, index) => value + index);
    foreach (int workers in new[] { 1, 4 })
    {
        Measure($"ecs-staged-three-systems-{workers}", () =>
        {
            plan.Run(world, workers);
            long sum = 0;
            world.VisitOrdered<long>((ArchetypeWorld.Entity _, ref long value) => sum += value);
            if (sum != (long)n * (n - 1) / 2) throw new InvalidOperationException("Staged checksum mismatch.");
            checksum = sum;
        });
    }
}
Measure("ecs-create-set-read",()=>{var w=new World();for(int i=0;i<n;i++)w.Set(w.Create(),i);long sum=0;foreach(var e in w.Query<int>()){w.TryGet<int>(e,out int x);sum+=x;}checksum=sum;});
}
Measure("ecs-sparse-two-components",()=>{var w=new World();for(int i=0;i<n;i++){var e=w.Create();w.Set(e,i);w.Set(e,i*2L);}long sum=0;foreach(var e in w.Query<int,long>()){w.TryGet<int>(e,out int a);w.TryGet<long>(e,out long b);sum+=a+b;}checksum=sum;});
Measure("ecs-chunk-two-components",()=>{var w=new ChunkWorld<int,long>();for(int i=0;i<n;i++)w.Create(i,i*2L);long sum=0;w.VisitChunks((_,a,b)=>{for(int i=0;i<a.Length;i++)sum+=a[i]+b[i];});checksum=sum;});
if(!ecsOnly){
Measure("native-buffer-small-allocations",()=>{long sum=0;for(int i=0;i<n;i++){using var b=new NativeBuffer<int>(16);b.Span[0]=i;sum+=b.Span[0];}checksum=sum;});
Measure("guarded-native-buffer-small-allocations",()=>{var tracker=new AllocationTracker();long sum=0;for(int i=0;i<n;i++){using var b=new GuardedNativeBuffer<int>(tracker,16);b.Span[0]=i;sum+=b.Span[0];}checksum=sum;});
int jobs=Math.Min(n,10_000);
Measure("independent-job-graph",()=>{int done=0;var g=new JobGraph(Enumerable.Range(0,jobs).Select(i=>new Job(i.ToString(),_=>{Interlocked.Increment(ref done);return ValueTask.CompletedTask;})));g.RunAsync(Math.Max(1,Environment.ProcessorCount)).GetAwaiter().GetResult();checksum=done;},jobs);
Measure("independent-job-graph-waves",()=>{int done=0;var g=new JobGraph(Enumerable.Range(0,jobs).Select(i=>new Job(i.ToString(),_=>{Interlocked.Increment(ref done);return ValueTask.CompletedTask;})));g.RunWavesAsync(Math.Max(1,Environment.ProcessorCount)).GetAwaiter().GetResult();checksum=done;},jobs);
Measure("skewed-dag-ready-queue",()=>RunSkewed(false),14);
Measure("skewed-dag-waves",()=>RunSkewed(true),14);
int passes=Math.Min(n,2000);
Measure("typed-render-graph-chain",()=>{
    var resources=Enumerable.Range(0,passes).Select(i=>new ResourceDescription(i.ToString(),ResourceKind.Buffer)).ToArray();
    var graph=ResourceSynchronization.Compile(resources,Enumerable.Range(0,passes).Select(i=>new SynchronizationPass(i.ToString(),
        i==0?[new(i.ToString(),ResourceUsage.ComputeStorageWrite)]:[new((i-1).ToString(),ResourceUsage.ComputeStorageRead),new(i.ToString(),ResourceUsage.ComputeStorageWrite)])));
    checksum=graph.Barriers.Count;
},passes);
}
Console.WriteLine(JsonSerializer.Serialize(new {runtime=RuntimeInformation.FrameworkDescription,os=RuntimeInformation.OSDescription,architecture=RuntimeInformation.ProcessArchitecture.ToString(),logicalProcessors=Environment.ProcessorCount,n,trials,results},new JsonSerializerOptions{WriteIndented=true}));

void RunSkewed(bool waves)
{
    int done=0;
    var jobs=new List<Job>{new("slow",async token=>{await Task.Delay(25,token);Interlocked.Increment(ref done);})};
    for(int i=0;i<13;i++)
    {
        int id=i;
        jobs.Add(new Job("path"+id,async token=>{await Task.Delay(2,token);Interlocked.Increment(ref done);},id==0?[]:["path"+(id-1)]));
    }
    var graph=new JobGraph(jobs);
    (waves?graph.RunWavesAsync(2):graph.RunAsync(2)).GetAwaiter().GetResult();checksum=done;
}

void Measure(string name,Action work,int? operationCount=null)
{
    work();work();
    double[] timings=new double[trials];
    long[] managedBytes=new long[trials];
    for(int trial=0;trial<trials;trial++)
    {
        long before=GC.GetTotalAllocatedBytes(precise:true);
        long start=Stopwatch.GetTimestamp();
        work();
        timings[trial]=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        managedBytes[trial]=GC.GetTotalAllocatedBytes(precise:true)-before;
    }
    Array.Sort(timings);Array.Sort(managedBytes);
    results.Add(new {name,operations=operationCount??n,medianMs=timings[trials/2],minMs=timings[0],maxMs=timings[^1],medianManagedBytes=managedBytes[trials/2],checksum});
}
