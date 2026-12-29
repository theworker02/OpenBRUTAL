using System.Net;
using OpenBrutal.Graphics;
using OpenBrutal.Networking;
using OpenBrutal.Scripting;

internal static class ReplayDemo
{
    public static async Task RunAsync(string scriptPath, string output)
    {
        const int frames = 480, midpoint = frames / 2;
        string source = File.ReadAllText(scriptPath);
        var session = BrutalScript.Parse(source).CreateSession();
        var samples = new float[frames];
        var expected = new double[frames];
        for (int i = 0; i < midpoint; i++) expected[i] = session.Step([]);
        byte[] checkpoint = session.Save();
        for (int i = midpoint; i < frames; i++) expected[i] = session.Step([]);

        var replay = BrutalScript.Parse(source).CreateSession();
        replay.Restore(checkpoint);
        using var sender = new SnapshotChannel(new(IPAddress.Loopback, 0));
        using var receiver = new SnapshotChannel(new(IPAddress.Loopback, 0));
        sender.Connect(receiver.LocalEndpoint);
        receiver.Connect(sender.LocalEndpoint);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        for (int i = 0; i < frames; i++)
        {
            double value = i < midpoint ? expected[i] : replay.Step([]);
            if (BitConverter.DoubleToInt64Bits(value) != BitConverter.DoubleToInt64Bits(expected[i]))
                throw new InvalidOperationException($"Replay diverged at tick {i}.");
            sender.Send((ulong)i, [new Pose(1, new(i, (float)value, 0))]);
            var received = await receiver.ReceiveEventAsync(true, deadline.Token);
            var reply = await sender.ReceiveEventAsync(false, deadline.Token);
            if (received.Update is not { } snapshot || snapshot.Tick != (ulong)i ||
                snapshot.Poses.Length != 1 || snapshot.Poses[0].Position.Y != (float)value ||
                reply.Receipt is not { } ack || !ack.Contains((ulong)i))
                throw new InvalidOperationException($"Snapshot mismatch at tick {i}.");
            samples[i] = snapshot.Poses[0].Position.Y;
        }
        using var file = File.Open(output, FileMode.CreateNew, FileAccess.Write);
        SceneAssetLoader.WritePng(file, TracePlot.Render(samples, "BUOY HEIGHT"));
        Console.WriteLine("480 snapshots acknowledged. Restored steps 240 through 479 matched exactly.");
    }
}
