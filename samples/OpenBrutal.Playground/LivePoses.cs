using System.Net;
using OpenBrutal.Networking;

/// <summary>Fixed-step loopback sender and a single outstanding asynchronous receive.</summary>
internal sealed class LivePoses : IDisposable
{
    private readonly SnapshotChannel sender = new(new(IPAddress.Loopback,0));
    private readonly SnapshotChannel receiver = new(new(IPAddress.Loopback,0));
    private readonly CancellationTokenSource stop = new();
    private readonly SnapshotTimeline history;
    private readonly Func<int,Snapshot> simulate;
    private Task<Snapshot>? pending;
    private double last, remainder;
    private ulong newest;
    public double Lead => Math.Min(2,Sent-1-(double)newest+remainder);
    public int Sent { get; private set; }
    public int Received { get; private set; }

    public LivePoses(SnapshotTimeline history, Func<int,Snapshot> simulate)
    {
        this.history = history;
        this.simulate = simulate;
        try
        {
            sender.Connect(receiver.LocalEndpoint);
            receiver.Connect(sender.LocalEndpoint);
            Send();
            stop.CancelAfter(TimeSpan.FromSeconds(3));
            Accept(receiver.ReceiveAsync(stop.Token).AsTask().GetAwaiter().GetResult());
            stop.CancelAfter(Timeout.Infinite);
        }
        catch { Dispose(); throw; }
    }

    private void Send()
    {
        var update = simulate(Sent);
        sender.SendCompact(update.Tick,update.Poses);
        Sent++;
    }

    private void Accept(Snapshot update)
    {
        history.Append(update);
        newest = update.Tick;
        Received++;
        pending = receiver.ReceiveAsync(stop.Token).AsTask();
    }

    public double Advance(double seconds)
    {
        // Limit catch-up after a window stall. Physics always receives a 1/60 s step.
        remainder += Math.Min(6,(seconds-last)*60);
        last = seconds;
        while (remainder >= 1) { Send(); remainder--; }
        while (pending is { IsCompleted:true }) Accept(pending.GetAwaiter().GetResult());
        return (Sent-1)+remainder;
    }

    // At shutdown only, let queued datagrams finish without delaying the presentation loop.
    public void Drain()
    {
        using var deadline=new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        try
        {
            while (Received<Sent && pending!=null && !deadline.IsCancellationRequested)
                Accept(pending.WaitAsync(deadline.Token).GetAwaiter().GetResult());
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
    }

    public void Dispose()
    {
        stop.Cancel();
        try { pending?.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        finally { sender.Dispose(); receiver.Dispose(); stop.Dispose(); }
    }
}
