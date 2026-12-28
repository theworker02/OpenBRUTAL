namespace OpenBrutal.ECS;

/// <summary>Fixed two-component archetype. Dense chunks hold separate arrays for each component
/// and opaque generation-checked IDs. Structural mutation is forbidden during chunk iteration.</summary>
public sealed class ChunkWorld<T1,T2> where T1:unmanaged where T2:unmanaged
{
    public readonly record struct Handle(long Owner,int Slot,ulong Generation);
    public delegate void ChunkVisitor(ReadOnlySpan<Handle> entities,Span<T1> first,Span<T2> second);
    private sealed class Chunk(int capacity)
    {
        internal readonly Handle[] Entities=new Handle[capacity];
        internal readonly T1[] First=new T1[capacity];
        internal readonly T2[] Second=new T2[capacity];
    }
    private struct Slot {internal int Row;internal ulong Generation;internal bool Active;}
    private static long nextOwner;
    private readonly long owner=Interlocked.Increment(ref nextOwner);
    private readonly int capacity;
    private readonly List<Chunk> chunks=[];
    private readonly List<Slot> slots=[];
    private readonly Stack<int> free=new();
    private bool visiting;
    public int Count {get;private set;}
    public int ChunkCount=>chunks.Count;
    public ChunkWorld(int chunkCapacity=256)
    {
        if(chunkCapacity<=0||chunkCapacity>65536)throw new ArgumentOutOfRangeException(nameof(chunkCapacity));
        if(typeof(T1)==typeof(T2))throw new ArgumentException("An archetype requires distinct component types.");
        capacity=chunkCapacity;
    }
    public Handle Create(T1 first,T2 second)
    {
        EnsureMutable();
        if(Count==int.MaxValue)throw new InvalidOperationException("Entity capacity exhausted.");
        // Reserve all potentially allocating collections before changing entity state.
        if(free.Count==0)slots.EnsureCapacity(checked(slots.Count+1));
        if(Count%capacity==0){chunks.EnsureCapacity(checked(chunks.Count+1));chunks.Add(new(capacity));}
        int slot;
        if(!free.TryPop(out slot)){slot=slots.Count;slots.Add(new(){Generation=1});}
        var info=slots[slot];info.Active=true;info.Row=Count;slots[slot]=info;
        var handle=new Handle(owner,slot,info.Generation);
        var chunk=chunks[Count/capacity];int row=Count%capacity;
        chunk.Entities[row]=handle;chunk.First[row]=first;chunk.Second[row]=second;
        Count++;
        return handle;
    }
    public bool IsAlive(Handle handle)=>handle.Owner==owner&&(uint)handle.Slot<(uint)slots.Count&&
        slots[handle.Slot].Active&&slots[handle.Slot].Generation==handle.Generation;
    public (T1 First,T2 Second) Get(Handle handle)
    {
        int row=Row(handle);var chunk=chunks[row/capacity];return(chunk.First[row%capacity],chunk.Second[row%capacity]);
    }
    public void Set(Handle handle,T1 first,T2 second)
    {
        int row=Row(handle);var chunk=chunks[row/capacity];chunk.First[row%capacity]=first;chunk.Second[row%capacity]=second;
    }
    public void Destroy(Handle handle)
    {
        EnsureMutable();
        int row=Row(handle),last=Count-1;
        if(slots[handle.Slot].Generation<ulong.MaxValue)free.EnsureCapacity(checked(free.Count+1));
        var source=chunks[last/capacity];int src=last%capacity;
        if(row!=last)
        {
            var target=chunks[row/capacity];int dst=row%capacity;
            Handle moved=source.Entities[src];target.Entities[dst]=moved;
            target.First[dst]=source.First[src];target.Second[dst]=source.Second[src];
            var movedSlot=slots[moved.Slot];movedSlot.Row=row;slots[moved.Slot]=movedSlot;
        }
        source.Entities[src]=default;source.First[src]=default;source.Second[src]=default;
        var info=slots[handle.Slot];info.Active=false;
        if(info.Generation<ulong.MaxValue){info.Generation++;free.Push(handle.Slot);}
        slots[handle.Slot]=info;
        Count--;
        if(Count%capacity==0)chunks.RemoveAt(chunks.Count-1);
    }
    /// <summary>Allocation-free, contiguous iteration of the active rows; spans cannot escape callback.
    /// Order changes after swap-removal. Not thread-safe and no structural change inside callback.</summary>
    public void VisitChunks(ChunkVisitor visit)
    {
        ArgumentNullException.ThrowIfNull(visit);
        if(visiting)throw new InvalidOperationException("Nested chunk iteration is not supported.");
        visiting=true;
        try
        {
            int remaining=Count;
            foreach(var chunk in chunks)
            {
                int count=Math.Min(remaining,capacity);
                visit(chunk.Entities.AsSpan(0,count),chunk.First.AsSpan(0,count),chunk.Second.AsSpan(0,count));
                remaining-=count;
            }
        }
        finally{visiting=false;}
    }
    private int Row(Handle handle)=>IsAlive(handle)?slots[handle.Slot].Row:throw new InvalidOperationException("Invalid, foreign or stale entity.");
    private void EnsureMutable(){if(visiting)throw new InvalidOperationException("Structural mutation during chunk iteration.");}
}
