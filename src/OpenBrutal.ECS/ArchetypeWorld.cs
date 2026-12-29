namespace OpenBrutal.ECS;

/// <summary>Single-owner generalized archetype ECS. A component-set signature determines an archetype;
/// fixed-capacity chunks store typed arrays in SoA form. Adding/removing components migrates the row,
/// keeping entity generations stable. Iteration forbids structural changes.</summary>
public sealed partial class ArchetypeWorld
{
    public readonly record struct Entity(long Owner,int Slot,ulong Generation);
    public delegate void Visitor<T>(ReadOnlySpan<Entity> entities,Span<T> values) where T:unmanaged;
    public delegate void Visitor<T,U>(ReadOnlySpan<Entity> entities,Span<T> first,Span<U> second) where T:unmanaged where U:unmanaged;
    private interface IColumn{void Copy(int source,IColumn destination,int target);void Clear(int row);}
    private sealed class Column<T>(int capacity):IColumn where T:unmanaged
    {
        internal readonly T[] Values=new T[capacity];
        public void Copy(int source,IColumn destination,int target)=>((Column<T>)destination).Values[target]=Values[source];
        public void Clear(int row)=>Values[row]=default;
    }
    private sealed record Component(int Id,Func<int,IColumn> Factory);
    private sealed class Chunk(int capacity,Component[] components)
    {
        internal readonly Entity[] Entities=new Entity[capacity];
        internal readonly IColumn[] Columns=components.Select(c=>c.Factory(capacity)).ToArray();
    }
    private sealed class Archetype(Component[] components,int capacity)
    {
        internal readonly Component[] Components=components;
        internal readonly Dictionary<int,int> Columns=components.Select((c,i)=>(c.Id,i)).ToDictionary(x=>x.Id,x=>x.i);
        internal readonly List<Chunk> Chunks=[];
        internal int Count;
        internal Chunk At(int row)=>Chunks[row/capacity];
        internal int Local(int row)=>row%capacity;
        internal int Reserve()
        {
            if(Count==int.MaxValue)throw new InvalidOperationException("Archetype full.");
            if(Count%capacity==0)Chunks.Add(new(capacity,Components));
            return Count++;
        }
        internal void Trim(){Count--;if(Count%capacity==0)Chunks.RemoveAt(Chunks.Count-1);}
    }
    private struct Slot{internal Archetype? Archetype;internal int Row;internal ulong Generation;}
    private static long nextOwner;
    private readonly long owner=Interlocked.Increment(ref nextOwner);
    private readonly int capacity;
    private readonly Dictionary<Type,Component> components=[];
    private readonly Dictionary<string,Archetype> archetypes=[];
    private readonly List<Slot> slots=[];
    private readonly Stack<int> free=[];
    private bool visiting;
    public int Count{get;private set;}
    public int ArchetypeCount=>archetypes.Count;
    public ArchetypeWorld(int chunkCapacity=256)
    {
        if(chunkCapacity is <1 or >65536)throw new ArgumentOutOfRangeException(nameof(chunkCapacity));capacity=chunkCapacity;GetArchetype([]);
    }
    private Component Register<T>() where T:unmanaged
    {
        if(components.TryGetValue(typeof(T),out var c))return c;
        EnsureMutable();c=new(components.Count,n=>new Column<T>(n));components.Add(typeof(T),c);return c;
    }
    private Archetype GetArchetype(Component[] set)
    {
        string signature=string.Join(",",set.Select(c=>c.Id));
        if(!archetypes.TryGetValue(signature,out var archetype)){archetype=new(set,capacity);archetypes.Add(signature,archetype);}
        return archetype;
    }
    public Entity Create()
    {
        EnsureMutable();if(Count==int.MaxValue)throw new InvalidOperationException("World full.");
        if(free.Count==0)slots.EnsureCapacity(checked(slots.Count+1));
        var a=archetypes[""];int row=a.Reserve();
        if(!free.TryPop(out int id)){id=slots.Count;slots.Add(new(){Generation=1});}
        var slot=slots[id];slot.Archetype=a;slot.Row=row;slots[id]=slot;var entity=new Entity(owner,id,slot.Generation);
        a.At(row).Entities[a.Local(row)]=entity;Count++;return entity;
    }
    public bool IsAlive(Entity entity)=>entity.Owner==owner&&(uint)entity.Slot<(uint)slots.Count&&slots[entity.Slot].Archetype is not null&&slots[entity.Slot].Generation==entity.Generation;
    private Slot GetSlot(Entity entity)=>IsAlive(entity)?slots[entity.Slot]:throw new InvalidOperationException("Invalid, foreign or stale entity.");
    public bool TryGet<T>(Entity entity,out T value) where T:unmanaged
    {
        var slot=GetSlot(entity);var a=slot.Archetype!;
        if(components.TryGetValue(typeof(T),out var c)&&a.Columns.TryGetValue(c.Id,out int column))
        {value=((Column<T>)a.At(slot.Row).Columns[column]).Values[a.Local(slot.Row)];return true;}
        value=default;return false;
    }
    public void Set<T>(Entity entity,T value) where T:unmanaged
    {
        if (transforming) throw new InvalidOperationException("Cannot write during parallel computation.");
        var slot=GetSlot(entity);var a=slot.Archetype!;var c=Register<T>();
        if(!a.Columns.ContainsKey(c.Id))
        {
            EnsureMutable();var target=GetArchetype(a.Components.Append(c).OrderBy(x=>x.Id).ToArray());Migrate(entity,slot,target);slot=GetSlot(entity);a=target;
        }
        ((Column<T>)a.At(slot.Row).Columns[a.Columns[c.Id]]).Values[a.Local(slot.Row)]=value;
    }
    public bool Remove<T>(Entity entity) where T:unmanaged
    {
        EnsureMutable();var slot=GetSlot(entity);var a=slot.Archetype!;
        if(!components.TryGetValue(typeof(T),out var c)||!a.Columns.ContainsKey(c.Id))return false;
        Migrate(entity,slot,GetArchetype(a.Components.Where(x=>x.Id!=c.Id).ToArray()));return true;
    }
    private void Migrate(Entity entity,Slot slot,Archetype target)
    {
        var source=slot.Archetype!;int row=target.Reserve();var src=source.At(slot.Row);var dst=target.At(row);
        int sourceLocal=source.Local(slot.Row),targetLocal=target.Local(row);
        dst.Entities[targetLocal]=entity;
        foreach(var c in source.Components)if(target.Columns.TryGetValue(c.Id,out int column))src.Columns[source.Columns[c.Id]].Copy(sourceLocal,dst.Columns[column],targetLocal);
        RemoveRow(source,slot.Row);slot.Archetype=target;slot.Row=row;slots[entity.Slot]=slot;
    }
    private void RemoveRow(Archetype a,int row)
    {
        int last=a.Count-1;var src=a.At(last);int sourceLocal=a.Local(last);
        if(row!=last)
        {
            var dst=a.At(row);int targetLocal=a.Local(row);var moved=src.Entities[sourceLocal];dst.Entities[targetLocal]=moved;
            for(int i=0;i<src.Columns.Length;i++)src.Columns[i].Copy(sourceLocal,dst.Columns[i],targetLocal);
            var slot=slots[moved.Slot];slot.Row=row;slots[moved.Slot]=slot;
        }
        src.Entities[sourceLocal]=default;foreach(var c in src.Columns)c.Clear(sourceLocal);a.Trim();
    }
    public void Destroy(Entity entity)
    {
        EnsureMutable();var slot=GetSlot(entity);
        if(slot.Generation<ulong.MaxValue)free.EnsureCapacity(checked(free.Count+1));
        RemoveRow(slot.Archetype!,slot.Row);slot.Archetype=null;
        if(slot.Generation<ulong.MaxValue){slot.Generation++;free.Push(entity.Slot);}
        slots[entity.Slot]=slot;Count--;
    }
    public void Visit<T>(Visitor<T> visitor) where T:unmanaged => Visit(null, visitor);
    public void Visit<T>(ComponentFilter? filter, Visitor<T> visitor) where T:unmanaged
    {
        ArgumentNullException.ThrowIfNull(visitor);EnsureMutable();
        if(!components.TryGetValue(typeof(T),out var c))return;
        visiting=true;try
        {
            foreach(var a in archetypes.Values)if(Matches(a,filter)&&a.Columns.TryGetValue(c.Id,out int column))
            {
                int remaining=a.Count;foreach(var chunk in a.Chunks)
                {int count=Math.Min(remaining,capacity);visitor(chunk.Entities.AsSpan(0,count),((Column<T>)chunk.Columns[column]).Values.AsSpan(0,count));remaining-=count;}
            }
        }finally{visiting=false;}
    }
    public void Visit<T,U>(Visitor<T,U> visitor) where T:unmanaged where U:unmanaged => Visit(null, visitor);
    public void Visit<T,U>(ComponentFilter? filter, Visitor<T,U> visitor) where T:unmanaged where U:unmanaged
    {
        ArgumentNullException.ThrowIfNull(visitor);EnsureMutable();if(typeof(T)==typeof(U))throw new ArgumentException("Query types must be distinct.");
        if(!components.TryGetValue(typeof(T),out var c)||!components.TryGetValue(typeof(U),out var d))return;
        visiting=true;try
        {
            foreach(var a in archetypes.Values)if(Matches(a,filter)&&a.Columns.TryGetValue(c.Id,out int first)&&a.Columns.TryGetValue(d.Id,out int second))
            {
                int remaining=a.Count;foreach(var chunk in a.Chunks)
                {int count=Math.Min(remaining,capacity);visitor(chunk.Entities.AsSpan(0,count),((Column<T>)chunk.Columns[first]).Values.AsSpan(0,count),((Column<U>)chunk.Columns[second]).Values.AsSpan(0,count));remaining-=count;}
            }
        }finally{visiting=false;}
    }
    private void EnsureMutable(){if(visiting)throw new InvalidOperationException("Structural mutation or nested visit during iteration.");}
}
