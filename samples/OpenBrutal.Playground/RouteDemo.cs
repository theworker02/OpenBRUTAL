using System.Net;
using System.Net.Sockets;
using OpenBrutal.Networking;
using OpenBrutal.Graphics;
using OpenBrutal.Scripting;

internal static class RouteDemo
{
    public static async Task RunAsync(string scriptPath, string csvPath, string? imagePath)
    {
        const int duration = 120;
        var script = BrutalScript.Parse(File.ReadAllText(scriptPath));
        var inputs = new Dictionary<string, double> { ["duration"] = duration, ["tick"] = 0 };
        var expected = new Pose[duration + 1];
        for (int i = 0; i <= duration; i++)
        {
            inputs["tick"] = i;
            float height = (float)script.RunNamed(inputs);
            if (!float.IsFinite(height)) throw new ArithmeticException("Height exceeds float range.");
            expected[i] = new Pose(1, new(i / 10f, height, 0));
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var token = timeout.Token;
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start(1);
        using var client = new TcpClient(AddressFamily.InterNetwork);
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
        using var server = await listener.AcceptTcpClientAsync(token);
        listener.Stop();
        var sender = new SnapshotStream(client.GetStream());
        var receiver = new SnapshotStream(server.GetStream());
        var lines = new List<string> { "tick,id,x,y,z" };
        var received = new float[duration + 1];
        for (int i = 0; i <= duration; i++)
        {
            await sender.SendAsync((ulong)i, expected.AsMemory(i, 1), token);
            var update = await receiver.ReceiveAsync(token) ?? throw new EndOfStreamException();
            if (update.Tick != (ulong)i || update.Poses.Length != 1 || update.Poses[0] != expected[i])
                throw new InvalidDataException($"Unexpected snapshot at tick {i}.");
            var pose = update.Poses[0];
            var p = pose.Position;
            received[i] = p.Y;
            lines.Add(FormattableString.Invariant($"{i},{pose.Id},{p.X:R},{p.Y:R},{p.Z:R}"));
        }
        client.Client.Shutdown(SocketShutdown.Send);
        if (await receiver.ReceiveAsync(token) is not null) throw new InvalidDataException("Unexpected trailing snapshot.");
        using var output = new StreamWriter(File.Open(csvPath, FileMode.CreateNew, FileAccess.Write));
        foreach (var line in lines) output.WriteLine(line);
        output.Flush();
        Console.WriteLine($"Verified {expected.Length} TCP snapshots. Route saved to {csvPath}");
        if (imagePath is not null)
        {
            using var image = File.Open(imagePath, FileMode.CreateNew, FileAccess.Write);
            SceneAssetLoader.WritePng(image, TracePlot.Render(received, "ROUTE HEIGHT"));
            Console.WriteLine($"Plot saved to {imagePath}");
        }
    }
}
