using System.Buffers.Binary;
using System.Net;
using System.Numerics;
using OpenBrutal.Graphics;
using OpenBrutal.Networking;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;
using OpenBrutal.Vulkan;

internal static class RelayDemo
{
    private const int Frames = 240;
    private const float Dt = 1f / 60;
    private const float Radius = .24f;
    private readonly record struct Sample(Vector2 Disk, Vector2 Paddle, bool Hit, Vector2? Midpoint);

    public static async Task Run(string file, string? output)
    {
        var rule = BrutalScript.Parse(File.ReadAllText(file));
        if (!rule.InputNames.SequenceEqual(new[] { "mode", "x", "y" }))
            throw new ArgumentException("Expected inputs mode, x, y.");
        var world = new RigidWorld2D();
        foreach (int side in new[] { -1, 1 })
        {
            world.AddBox(new(new(side * 8.1f, 0)), new(.2f, 9), 0, 0, 1);
            world.AddBox(new(new(0, side * 4.1f)), new(17, .2f), 0, 0, 1);
        }
        float Target(int tick)
        {
            double value = rule.Run(0, tick * Dt, 0);
            if (Math.Abs(value) > 2.5) throw new ArgumentException("Paddle target outside the arena.");
            return (float)value;
        }
        int paddle = world.AddBox(new(new(5.5f, Target(0))), new(.4f, 2.8f), 0, 0, 1);
        int disk = world.AddCircle(new(new(-6,-2.7f), new(13,4.2f)), Radius, 1, 0, 1);
        world.SetContinuous(disk);
        using var tx = new SnapshotChannel(new(IPAddress.Loopback, 0));
        using var rx = new SnapshotChannel(new(IPAddress.Loopback, 0));
        tx.Connect(rx.LocalEndpoint);
        rx.Connect(tx.LocalEndpoint);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var samples = new List<Sample>(Frames);
        var timeline = new SnapshotTimeline(4);
        async Task Pump()
        {
            try
            {
                while (true)
                {
                    var message = await rx.ReceiveEventAsync(true, stop.Token);
                    if (message.Update is not { } update) continue;
                    if (update.Tick != (ulong)samples.Count || update.Poses.Length != 2 ||
                        update.Poses[0].Id != disk || update.Poses[1].Id != paddle)
                        throw new InvalidDataException("Missing or reordered relay update.");
                    var d = update.Poses[0].Position;
                    var p = update.Poses[1].Position;
                    timeline.Append(update);
                    Vector2? midpoint = null;
                    if (update.Tick > 0 && d.Z == 0 &&
                        timeline.TrySample(disk, update.Tick - 1, .5, out var halfway))
                        midpoint = new(halfway.X, halfway.Y);
                    samples.Add(new(new(d.X, d.Y), new(p.X, p.Y), d.Z != 0, midpoint));
                }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        }

        var receiver = Pump();
        int retries = 0, returns = 0;
        try
        {
            for (int tick = 0; tick < Frames; tick++)
            {
                world.SetKinematicVelocity(paddle, new(0, (Target(tick+1) - world[paddle].Position.Y) / Dt));
                world.Step(Dt, default);
                if (world.SweepLimitReached) throw new InvalidOperationException("Sweep budget exceeded.");
                returns += world.Impacts.Count(hit => hit.Obstacle == paddle);
                Pose[] poses = [new(disk, new(world[disk].Position, world.Impacts.Count)),
                    new(paddle, new(world[paddle].Position, 0))];
                retries += await tx.SendConfirmedAsync(new((ulong)tick, poses), TimeSpan.FromMilliseconds(100),
                    5, stop.Token) - 1;
            }
        }
        finally
        {
            stop.Cancel();
            await receiver;
        }
        if (samples.Count != Frames || samples[^1].Disk != world[disk].Position ||
            samples[^1].Paddle != world[paddle].Position) throw new InvalidDataException("Relay mismatch.");
        Console.WriteLine($"{samples.Count} confirmed frames, {returns} paddle hits, {retries} retries.");
        if (output != null) Render(output, samples, rule);
    }

    private static TextureData Table(BrutalScript rule)
    {
        const int w = 1024, h = 512;
        var pixels = new byte[w*h*4];
        double[] args = [1,0,0];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            args[1] = (x+.5)/64 - 8;
            args[2] = (y+.5)/64 - 4;
            double value = rule.Run(args);
            if (value != Math.Truncate(value) || value < 0 || value > uint.MaxValue)
                throw new ArgumentException("Expected a packed RGBA color.");
            BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan((y*w+x)*4), (uint)value);
        }
        return new TextureData(w,h,pixels).WithMipmaps();
    }

    private static void Render(string output, List<Sample> samples, BrutalScript rule)
    {
        const int w = 1280, h = 800;
        TextureData[] textures = [Table(rule), TextureData.Solid(36,56,80), TextureData.Solid(94,247,221),
            TextureData.Solid(255,91,37), TextureData.Solid(254,236,171), TextureData.Solid(58,157,181)];
        var status = VulkanRuntime.SceneRenderer.TryCreate(w*2,h*2,[MeshData.Cube(), MeshData.Cylinder(48)],
            textures, TextureFilter.Trilinear, out var renderer, out var error);
        if (status != VulkanSmokeStatus.Succeeded || renderer == null)
            throw new InvalidOperationException(error ?? "Vulkan renderer unavailable.");
        using (renderer)
        {
            var draws = new List<MeshDraw>();
            void Place(int mesh, int material, Vector3 position, Vector3 scale) =>
                draws.Add(new(mesh, material, Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(position)));
            Place(0,1,new(0,-.48f,0),new(16.6f,.84f,8.6f));
            Place(0,0,new(0,-.03f,0),new(16,.06f,8));
            foreach(int s in new[]{ -1, 1 })
            {
                Place(0,2,new(s*8.1f,.09f,0),new(.14f,.18f,8.25f));
                Place(0,1,new(0,.09f,s*4.1f),new(16,.18f,.2f));
                for(int i=-7;i<=7;i++) Place(0,2,new(i,.19f,s*4.1f),new(.27f,.02f,.08f));
            }
            for (int i=0;i<samples.Count;i++)
            {
                var sample=samples[i];
                float size = sample.Hit ? .3f : .078f + .056f*i/Frames;
                if (sample.Midpoint is Vector2 mid)
                    Place(1,i<120 ? 5 : 2,new(mid.X,.04f,mid.Y),new(size,.06f,size));
                Place(1,sample.Hit ? 3 : i<120 ? 5 : 2,new(sample.Disk.X,.04f,sample.Disk.Y),new(size,.06f,size));
            }
            var end = samples[^1];
            Place(0,3,new(end.Paddle.X,.24f,end.Paddle.Y),new(.4f,.48f,2.8f));
            Place(0,4,new(end.Paddle.X,.49f,end.Paddle.Y),new(.1f,.02f,2.45f));
            Place(1,3,new(end.Disk.X,.22f,end.Disk.Y),new(2*Radius,.44f,2*Radius));
            Place(1,4,new(end.Disk.X,.45f,end.Disk.Y),new(.32f,.02f,.32f));
            var vp = SceneCamera.Perspective(new(4,14,16),Vector3.Zero,.66f,(float)w/h);
            var frame = renderer.Render(new(vp,new(-.45f,1,.25f),.32f,draws.ToArray()));
            // Resolve four linear-light samples per output pixel before drawing the HUD.
            var pixels = new TextureData(w*2,h*2,frame.Rgba.Span).WithMipmaps().GetMipLevel(1).Rgba.ToArray();
            PixelFont.Draw(pixels,w,h,52,44,"OPENBRUTAL  /  RELAY",0xf4f7faff,4);
            PixelFont.Draw(pixels,w,h,52,91,"KINEMATIC ARENA     60 HZ",0x62e4d4ff,2);
            PixelFont.Draw(pixels,w,h,52,746,$"UDP   {samples.Count} ACK     /     {samples.Count(s=>s.Hit)} IMPACT FRAMES",0xff996aff,2);
            PixelFont.Draw(pixels,w,h,935,746,"VULKAN   /   TRILINEAR",0x92a9c4ff,2);
            using var stream = File.Open(output,FileMode.CreateNew,FileAccess.Write);
            SceneAssetLoader.WritePng(stream,new TextureData(w,h,pixels));
        }
    }
}
