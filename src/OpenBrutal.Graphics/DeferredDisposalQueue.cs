namespace OpenBrutal.Graphics;

/// <summary>Single-owner queue for resources that remain GPU-visible until a known submission completes.
/// A serial must refer to an actual submission; the caller advances completion only after observing its fence.
/// Callbacks are removed before invocation and attempted exactly once even if another callback fails.</summary>
public sealed class DeferredDisposalQueue
{
    private readonly PriorityQueue<Action,(ulong Serial,ulong Order)> pending=new();
    private ulong sequence;
    private bool draining;
    public ulong CompletedSerial { get; private set; }
    public int PendingCount => pending.Count;

    public void Retire(ulong lastUseSerial, Action destroy)
    {
        ArgumentNullException.ThrowIfNull(destroy);
        if(draining)throw new InvalidOperationException("Cannot mutate retirement queue from a callback.");
        if(lastUseSerial<=CompletedSerial)
        {
            draining=true;
            try {destroy();} finally {draining=false;}
        }
        else pending.Enqueue(destroy,(lastUseSerial,checked(++sequence)));
    }

    public void AdvanceCompleted(ulong serial)
    {
        if(draining)throw new InvalidOperationException("Cannot advance retirement queue from a callback.");
        if(serial<CompletedSerial)throw new ArgumentOutOfRangeException(nameof(serial),"Completion cannot move backward.");
        CompletedSerial=serial;
        List<Exception>? errors=null;
        draining=true;
        try
        {
            while(pending.TryPeek(out _,out var priority)&&priority.Serial<=serial)
            {
                var callback=pending.Dequeue();
                try {callback();}
                catch(Exception error){(errors??=[]).Add(error);}
            }
        }
        finally{draining=false;}
        if(errors is not null)throw new AggregateException("Deferred destruction failed.",errors);
    }
}
