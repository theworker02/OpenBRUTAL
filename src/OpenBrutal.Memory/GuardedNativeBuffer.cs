using System.Runtime.InteropServices;
using OpenBrutal.Core;

namespace OpenBrutal.Memory;

public sealed record AllocationRecord(long Id, string Tag, nuint RequestedBytes, nuint ReservedBytes);
public sealed record AllocationSnapshot(int LiveAllocations, ulong LiveRequestedBytes, ulong LiveReservedBytes,
    ulong PeakReservedBytes, ulong TotalAllocations, ulong ReleasedAllocations, ulong AbandonedAllocations,
    ulong CorruptedAllocations, IReadOnlyList<AllocationRecord> Outstanding);

/// <summary>Opt-in native allocation ledger. Thread-safe snapshots and counters; not a process-wide allocator.</summary>
public sealed class AllocationTracker
{
    private readonly object gate=new();
    private readonly Dictionary<long,AllocationRecord> live=new();
    private long id;
    private ulong requested,reserved,peak,total,released,abandoned,corrupted;

    internal long Add(string tag,nuint payload,nuint allocation)
    {
        lock(gate)
        {
            long next=checked(id+1);
            ulong newRequested=checked(requested+(ulong)payload),newReserved=checked(reserved+(ulong)allocation);
            ulong newTotal=checked(total+1);
            live.Add(next,new(next,tag,payload,allocation));
            id=next;requested=newRequested;reserved=newReserved;peak=Math.Max(peak,reserved);total=newTotal;
            return next;
        }
    }
    internal void Release(long key,bool forgotten,bool corrupt)
    {
        lock(gate)
        {
            if(!live.Remove(key,out var record))return;
            requested-=(ulong)record.RequestedBytes;reserved-=(ulong)record.ReservedBytes;released++;
            if(forgotten)abandoned++;
            if(corrupt)corrupted++;
        }
    }
    public AllocationSnapshot Snapshot()
    {
        lock(gate)return new(live.Count,requested,reserved,peak,total,released,abandoned,corrupted,
            Array.AsReadOnly(live.Values.OrderBy(x=>x.Id).ToArray()));
    }
}

/// <summary>Diagnostic-only buffer with aligned payload and prefix/suffix canaries.
/// This detects nearby overwrites on Validate/Dispose, not arbitrary memory corruption or use after free.
/// Borrowed spans and addresses are invalid after disposal. No concurrent access/disposal.</summary>
public sealed unsafe class GuardedNativeBuffer<T> : IDisposable where T:unmanaged
{
    private const byte Canary=0xA7;
    private readonly NativeBuffer<byte> storage;
    private readonly AllocationTracker tracker;
    private readonly long id;
    private readonly int prefix,payload;
    private bool disposed;
    public int Length { get; }

    public GuardedNativeBuffer(AllocationTracker tracker,int length,string tag="buffer",nuint alignment=64)
    {
        ArgumentNullException.ThrowIfNull(tracker);ArgumentException.ThrowIfNullOrWhiteSpace(tag);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if(alignment<(nuint)IntPtr.Size)throw new ArgumentOutOfRangeException(nameof(alignment));
        prefix=checked((int)Guard.AlignUp(32,alignment));
        payload=checked(length*sizeof(T));
        Length=length;this.tracker=tracker;
        storage=new(checked(prefix+payload+32),alignment);
        try
        {
            storage.Span[..prefix].Fill(Canary);
            storage.Span[(prefix+payload)..].Fill(Canary);
            id=tracker.Add(tag,(nuint)payload,storage.AllocationBytes);
        }
        catch{storage.Dispose();throw;}
    }
    public Span<T> Span
    {
        get {ObjectDisposedException.ThrowIf(disposed,this);return MemoryMarshal.Cast<byte,T>(storage.Span.Slice(prefix,payload));}
    }
    public nint Address { get{ObjectDisposedException.ThrowIf(disposed,this);return storage.Address+prefix;} }
    public bool GuardsIntact
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            return storage.Span[..prefix].IndexOfAnyExcept(Canary)<0 && storage.Span[(prefix+payload)..].IndexOfAnyExcept(Canary)<0;
        }
    }
    public void Validate()
    {
        if(!GuardsIntact)throw new InvalidOperationException($"Guarded allocation {id} has damaged canaries.");
    }
    public void Dispose()
    {
        if(disposed)return;
        bool damaged=!GuardsIntact;
        Release(false,damaged);GC.SuppressFinalize(this);
        if(damaged)throw new InvalidOperationException($"Guarded allocation {id} has damaged canaries.");
    }
    private void Release(bool abandoned,bool damaged)
    {
        if(disposed)return;
        disposed=true;
        // A partially constructed object may be finalized after a constructor failure.
        storage?.Dispose();
        if(id!=0)tracker.Release(id,abandoned,damaged);
    }
    ~GuardedNativeBuffer() => Release(true,false);
}
