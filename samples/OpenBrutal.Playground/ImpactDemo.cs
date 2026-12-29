using System.Diagnostics;
using System.Net;
using System.Numerics;
using OpenBrutal.Audio;
using OpenBrutal.Diagnostics;
using OpenBrutal.ECS;
using OpenBrutal.Networking;
using OpenBrutal.Physics;
using OpenBrutal.Scripting;

internal static class ImpactDemo
{
    private readonly record struct Health(double Value);

    public static async Task<int> RunAsync(string scriptPath, string wavePath)
    {
        var rule = BrutalScript.Parse(File.ReadAllText(scriptPath));
        var entities = new ArchetypeWorld();
        var player = entities.Create();
        entities.Set(player, new Health(100));
        var world = new ParticleWorld(planar: true);
        int body = world.Add(new(new(-2, 0, 0), new(2, 0, 0), .5f, Restitution: 1));
        world.Add(new(Vector3.Zero, Vector3.Zero, .5f, 0, 1));

        var timings = new FrameHistory(60);
        var mixer = new StereoMixer();
        const int rate = 48000, steps = 60, samplesPerStep = rate / steps;
        var stereo = new float[rate * 2];
        var noise = new Random(42);
        var hit = new float[2400];
        for (int i = 0; i < hit.Length; i++)
            hit[i] = (noise.NextSingle() - .5f) * MathF.Exp(-6f * i / hit.Length);

        int impacts = 0;
        for (int tick = 0; tick < steps; tick++)
        {
            long start = Stopwatch.GetTimestamp();
            world.Step(1f / steps, Vector3.Zero);
            entities.Set(player, world[body].Position);
            foreach (var contact in world.Contacts)
            {
                if (contact.Impulse <= 0) continue;
                impacts++;
                entities.Visit<Health>((_, health) =>
                {
                    for (int i = 0; i < health.Length; i++)
                        health[i] = new Health(rule.Run(health[i].Value, contact.Impulse));
                });
                mixer.Play(hit, gain: .5f);
            }
            mixer.Mix(stereo.AsSpan(tick * samplesPerStep * 2, samplesPerStep * 2));
            timings.Record(Stopwatch.GetElapsedTime(start));
        }

        entities.TryGet<Health>(player, out var remaining);
        entities.TryGet<Vector3>(player, out var position);
        using var sender = new SnapshotChannel(new(IPAddress.Loopback, 0));
        using var receiver = new SnapshotChannel(new(IPAddress.Loopback, 0));
        sender.Connect(receiver.LocalEndpoint);
        receiver.Connect(sender.LocalEndpoint);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        sender.Send(steps, [new Pose(player.Slot, position)]);
        var snapshot = await receiver.ReceiveAsync(timeout.Token);
        if (snapshot.Tick != steps || snapshot.Poses.Length != 1 || snapshot.Poses[0] != new Pose(player.Slot, position))
            throw new InvalidDataException("Loopback snapshot mismatch.");
        using var output = File.Open(wavePath, FileMode.CreateNew, FileAccess.Write);
        StereoMixer.WriteWave(output, stereo, rate);
        Console.WriteLine($"Tick {snapshot.Tick} | impacts {impacts} | health {remaining.Value} | UDP verified");
        Console.WriteLine($"Simulation p95 {timings.Summarize().P95Ms:F4} ms | stereo PCM {wavePath}");
        return 0;
    }
}
