using OpenBrutal.Memory;

namespace OpenBrutal.Collections;

/// <summary>Native open-addressed dictionary with linear probing and tombstones. Single-threaded.
/// Hashes and equality follow the key implementation; iteration order is unspecified.</summary>
public sealed class NativeHashMap<TKey,TValue> : IDisposable
    where TKey : unmanaged, IEquatable<TKey>
    where TValue : unmanaged
{
    internal struct Entry
    {
        public TKey Key;
        public TValue Value;
        public byte State; // 0=empty, 1=occupied, 2=deleted
    }

    private readonly Func<int, NativeBuffer<Entry>> _allocate;
    private NativeBuffer<Entry> _entries;
    private int _used;
    private bool _disposed;
    public int Count { get; private set; }
    public int Capacity => _entries.Length;

    public NativeHashMap(int capacity = 16) : this(capacity, static size => new NativeBuffer<Entry>(size)) { }

    // Test seam for allocation failures. Each successful call transfers a fresh zeroed buffer.
    internal NativeHashMap(int capacity, Func<int, NativeBuffer<Entry>> allocate)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        int size = 4;
        while (size < capacity) size = checked(size * 2);
        _allocate = allocate;
        _entries = _allocate(size);
    }

    private void Check() => ObjectDisposedException.ThrowIf(_disposed, this);

    private static int Start(TKey key, int mask)
    {
        uint hash = unchecked((uint)key.GetHashCode());
        hash ^= hash >> 16; hash = unchecked(hash * 0x7feb352d);
        hash ^= hash >> 15; hash = unchecked(hash * 0x846ca68b);
        hash ^= hash >> 16;
        return (int)(hash & (uint)mask);
    }

    private static int Find(Span<Entry> entries, TKey key, out bool exists)
    {
        int mask = entries.Length - 1, slot = Start(key, mask), firstDeleted = -1;
        for (int steps = 0; steps < entries.Length; steps++)
        {
            ref Entry entry = ref entries[slot];
            if (entry.State == 0) { exists = false; return firstDeleted >= 0 ? firstDeleted : slot; }
            if (entry.State == 1 && entry.Key.Equals(key)) { exists = true; return slot; }
            if (entry.State == 2 && firstDeleted < 0) firstDeleted = slot;
            slot = (slot + 1) & mask;
        }
        exists = false;
        return firstDeleted;
    }

    /// <summary>Inserts or updates. Returns true if key was newly inserted.</summary>
    public bool Set(TKey key, TValue value)
    {
        Check();
        int slot = Find(_entries.Span, key, out bool exists);
        if (exists) { _entries.Span[slot].Value = value; return false; }
        // Reusing a tombstone leaves occupied + deleted unchanged at the 75% limit.
        if (slot < 0 || (_entries.Span[slot].State == 0 && _used >= Capacity - Capacity / 4))
        {
            Resize(Count >= Capacity / 2 ? checked(Capacity * 2) : Capacity);
            slot = Find(_entries.Span, key, out _);
        }
        if (_entries.Span[slot].State == 0) _used++;
        _entries.Span[slot] = new Entry { Key = key, Value = value, State = 1 };
        Count++;
        return true;
    }

    public bool TryGetValue(TKey key, out TValue value)
    {
        Check();
        int slot = Find(_entries.Span, key, out bool exists);
        value = exists ? _entries.Span[slot].Value : default;
        return exists;
    }

    public bool Remove(TKey key)
    {
        Check();
        int slot = Find(_entries.Span, key, out bool exists);
        if (!exists) return false;
        _entries.Span[slot] = new Entry { State = 2 };
        Count--;
        if (Count == 0) Clear();
        return true;
    }

    private void Resize(int capacity)
    {
        var replacement = _allocate(capacity);
        try
        {
            foreach (Entry entry in _entries.Span)
            {
                if (entry.State != 1) continue;
                int slot = Find(replacement.Span, entry.Key, out _);
                replacement.Span[slot] = entry;
            }
        }
        catch { replacement.Dispose(); throw; }
        _entries.Dispose();
        _entries = replacement;
        _used = Count;
    }

    public void Clear()
    {
        Check();
        _entries.Span.Clear();
        _used = Count = 0;
    }

    public void Dispose() { _disposed = true; _entries.Dispose(); }
}
