using OpenBrutal.Core;

namespace OpenBrutal.ECS;

public readonly record struct EntityId(long World, int Index, ulong Generation);

/// <summary>Single-threaded sparse-set ECS. Entity IDs are scoped to one world and generation.</summary>
public sealed class World
{
    private static long _worldSequence;
    private readonly long _id = Interlocked.Increment(ref _worldSequence);
    private readonly List<ulong> _generations = [];
    private readonly List<bool> _active = [];
    private readonly Stack<int> _free = new();
    private readonly Dictionary<Type, IStore> _stores = [];
    public int Count { get; private set; }

    public EntityId Create()
    {
        int i;
        if (!_free.TryPop(out i))
        {
            i = _active.Count;
            _active.Add(false);
            _generations.Add(1);
        }
        _active[i] = true;
        Count++;
        return new(_id, i, _generations[i]);
    }

    public bool IsAlive(EntityId e) => e.World == _id && (uint)e.Index < (uint)_active.Count &&
        _active[e.Index] && _generations[e.Index] == e.Generation;

    private void Validate(EntityId e)
    {
        if (!IsAlive(e)) throw new InvalidOperationException("Invalid, foreign or stale entity.");
    }

    public void Destroy(EntityId e)
    {
        Validate(e);
        foreach (IStore store in _stores.Values) store.Remove(e.Index);
        _active[e.Index] = false;
        Count--;
        if (_generations[e.Index] != ulong.MaxValue)
        {
            _generations[e.Index]++;
            _free.Push(e.Index);
        }
    }

    private Store<T> GetStore<T>() where T : unmanaged
    {
        if (!_stores.TryGetValue(typeof(T), out IStore? store))
            _stores.Add(typeof(T), store = new Store<T>());
        return (Store<T>)store;
    }

    public void Set<T>(EntityId e, T value) where T : unmanaged
    {
        Validate(e);
        GetStore<T>().Set(e.Index, value);
    }

    public bool TryGet<T>(EntityId e, out T value) where T : unmanaged
    {
        Validate(e);
        return GetStore<T>().TryGet(e.Index, out value);
    }

    public bool Remove<T>(EntityId e) where T : unmanaged
    {
        Validate(e);
        return GetStore<T>().Remove(e.Index);
    }

    /// <summary>Snapshot entity IDs. Mutation is allowed after obtaining the snapshot; revalidate before use.</summary>
    public EntityId[] Query<T>() where T : unmanaged =>
        GetStore<T>().Indices.Select(i => new EntityId(_id, i, _generations[i])).ToArray();

    public EntityId[] Query<T1,T2>() where T1 : unmanaged where T2 : unmanaged =>
        Query<T1>().Where(e => GetStore<T2>().Contains(e.Index)).ToArray();

    private interface IStore { bool Remove(int id); }

    private sealed class Store<T> : IStore where T : unmanaged
    {
        private readonly List<int> _dense = [];
        private readonly List<T> _values = [];
        private readonly Dictionary<int, int> _sparse = [];
        public IEnumerable<int> Indices => _dense;
        public bool Contains(int id) => _sparse.ContainsKey(id);

        public void Set(int id, T value)
        {
            if (_sparse.TryGetValue(id, out int slot)) { _values[slot] = value; return; }
            _sparse[id] = _dense.Count;
            _dense.Add(id);
            _values.Add(value);
        }

        public bool TryGet(int id, out T value)
        {
            if (_sparse.TryGetValue(id, out int index)) { value = _values[index]; return true; }
            value = default;
            return false;
        }

        public bool Remove(int id)
        {
            if (!_sparse.Remove(id, out int slot)) return false;
            int last = _dense.Count - 1;
            if (slot != last)
            {
                int moved = _dense[last];
                _dense[slot] = moved;
                _values[slot] = _values[last];
                _sparse[moved] = slot;
            }
            _dense.RemoveAt(last);
            _values.RemoveAt(last);
            return true;
        }
    }
}
