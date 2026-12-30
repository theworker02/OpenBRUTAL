using System.Net;
using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Networking;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;

internal static class LumenDemo
{
    private const int Frames = 120, Batch = 24;
    private static readonly float[] Radii = [.48f,.56f,.36f,1.04f,1.26f,.74f,.62f];

    internal static async Task<(SnapshotTimeline Timeline,int Sent)> Simulate(Func<int,Snapshot> simulate, bool compact)
    {
        using var tx = new SnapshotChannel(new(IPAddress.Loopback,0));
        using var rx = new SnapshotChannel(new(IPAddress.Loopback,0));
        tx.Connect(rx.LocalEndpoint);
        rx.Connect(tx.LocalEndpoint);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var inbox = new Snapshot?[Frames];
        async Task Receive()
        {
            try
            {
                while (true)
                {
                    var message = await rx.ReceiveWindowAsync(stop.Token);
                    if (message.Update is { } frame) inbox[frame.Tick] = frame;
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }

        int sent = 0;
        var receiver = Receive();
        try
        {
            for (int start=0;start<Frames;start+=Batch)
            {
                var batch = new Snapshot[Batch];
                for (int j=0;j<Batch;j++)
                {
                    batch[j] = simulate(start+j);
                }
                var interval = TimeSpan.FromMilliseconds(150);
                sent += compact ? await tx.SendCompactWindowAsync(batch,interval,8,stop.Token)
                    : await tx.SendWindowAsync(batch,interval,8,stop.Token);
            }
        }
        finally
        {
            stop.Cancel();
            await receiver;
        }
        var timeline = new SnapshotTimeline();
        foreach (var item in inbox)
            timeline.Append(item ?? throw new InvalidDataException("Missing frame."));
        return (timeline,sent);
    }

    public static async Task Run(string file, string output, int workers, bool vulkan = false)
    {
        var rule = BrutalScript.Parse(File.ReadAllText(file));
        if (!rule.InputNames.SequenceEqual(new[] { "index", "time" }))
            throw new ArgumentException("Expected inputs index, time.");
        var world = new RigidWorld2D();
        Vector2[] starts = [new(-4,1),new(4,-1),new(0,-3),new(-2,-.6f),new(.5f,0),new(3,1),new(-2.6f,2)];
        Vector2[] velocities = [new(5,-1),new(-4,.8f),new(.5f,3),new(.2f,0),new(-.4f,.2f),new(0,-1),new(0,-.5f)];
        for (int i=0;i<Radii.Length;i++)
        {
            float r = Radii[i];
            int disk = world.AddCircle(new(starts[i],velocities[i]),r,r*r,0,.94f);
            world.SetContinuous(disk);
        }
        foreach (int side in new[]{-1,1})
        {
            world.AddBox(new(new(side*5.1f,0)),new(.2f,9),0,0,1);
            world.AddBox(new(new(0,side*3.9f)),new(11,.2f),0,0,1);
        }

        int pairs = 0;
        var (timeline,sent) = await Simulate(start =>
        {
            if (vulkan)
            {
                double target = rule.Run(8,start/60d);
                if (Math.Abs(target)>4) throw new ArgumentException("Spring target outside arena.");
                world.ApplySpring(2,new((float)target,-2.6f),1.2f,.76f,1f/60);
            }
            world.Step(1f/60,default);
            if (world.SweepLimitReached) throw new InvalidOperationException("Impact budget exceeded.");
            pairs += world.Impacts.Count(hit=>hit.Obstacle<Radii.Length);
            var poses = new Pose[Radii.Length];
            for (int i=0;i<poses.Length;i++)
            {
                var p = world[i].Position;
                poses[i] = new(i,new(p.X,Radii[i],p.Y));
            }
            return new((ulong)(start),poses);
        },vulkan);
        Console.WriteLine($"{Frames} frames, {Frames/Batch} windows, {pairs} disk collisions, {sent-Frames} retries.");

        const double time = (Frames-.5)/60;
        var spheres = new LitSphere[Radii.Length];
        var lights = new List<StudioLight> { new(new(-3,7,2),new(68,80,106),1.5f), new(new(4,5,-5),new(70,52,44),1) };
        for (int i=0;i<spheres.Length;i++)
        {
            if (!timeline.TrySample(i,Frames-2,.5,out var p)) throw new InvalidDataException("Missing pose.");
            double value = rule.Run(i,time);
            if (value < 0 || value > uint.MaxValue || value != Math.Truncate(value))
                throw new ArgumentException("Expected packed RGBA.");
            var color = LightStudio.LinearRgb((uint)value);
            if (i<3)
            {
                spheres[i] = new(p,Radii[i],color,.24f,0,color*6);
                lights.Add(new(p,color*30,Radii[i]*.8f));
            }
            else spheres[i] = new(p,Radii[i],color,i==4 ? .15f : .27f,i==5 ? .25f : .82f);
        }
        if (vulkan)
        {
            ForgeDemo.Render(output,rule,time,spheres,lights.ToArray());
            return;
        }
        var studio = new LightStudio(spheres,lights.ToArray());
        var image = studio.Render(1200,720,new(3.5f,7.6f,10),new(.32f,.6f,0),.57f,workers,(float)rule.Run(7,time),.42f);
        using var stream = File.Open(output,FileMode.CreateNew,FileAccess.Write);
        SceneAssetLoader.WritePng(stream,image);
    }
}
