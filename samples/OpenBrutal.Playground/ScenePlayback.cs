using System.Net;
using OpenBrutal.Graphics;
using OpenBrutal.Networking;
using OpenBrutal.Scripting;

internal static class ScenePlayback
{
    internal const int Frames = 120, Batch = 24;

    internal static async Task<(SnapshotTimeline Timeline,int Sent)> Simulate(Func<int,Snapshot> simulate, bool compact)
    {
        using var tx = new SnapshotChannel(new(IPAddress.Loopback,0));
        using var rx = new SnapshotChannel(new(IPAddress.Loopback,0));
        tx.Connect(rx.LocalEndpoint);
        rx.Connect(tx.LocalEndpoint);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var timeline = new SnapshotTimeline(Frames);
        async Task Receive()
        {
            try
            {
                while (true)
                {
                    var message = await rx.ReceiveWindowAsync(stop.Token);
                    if (message.Update is { } frame) timeline.TryInsert(frame);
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
        if (timeline.Count != Frames) throw new InvalidDataException("Missing frame.");
        return (timeline,sent);
    }

    internal static TextureData Panorama(BrutalScript script)
    {
        const int w=1536,h=w/2;
        var bytes = new byte[w*h*4];
        for (int y=0; y<h; y++)
        for (int x=0; x<w; x++)
        {
            double value = script.Run((x+.5)/w,(y+.5)/h);
            if (!(value >= 0 && value <= uint.MaxValue && double.IsInteger(value)))
                throw new ArgumentException("Expected packed RGBA.");
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4*(y*w+x)),(uint)value);
        }
        return new TextureData(w,h,bytes,true).WithMipmaps();
    }
}
