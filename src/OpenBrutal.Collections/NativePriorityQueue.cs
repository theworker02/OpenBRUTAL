using OpenBrutal.Memory;

namespace OpenBrutal.Collections;

/// <summary>Bounded single-owner min heap. Equal priorities leave in insertion order.</summary>
public sealed class NativePriorityQueue<T> : IDisposable where T : unmanaged
{
    private readonly record struct Entry(T Value, long Priority, ulong Order)
    {
        public bool Before(Entry other) => Priority < other.Priority ||
            (Priority == other.Priority && Order < other.Order);
    }

    private readonly NativeBuffer<Entry> _entries;
    private ulong _sequence;
    private bool _disposed;
    public int Capacity => _entries.Length;
    public int Count { get; private set; }

    public NativePriorityQueue(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _entries = new(capacity, zero: false);
    }

    public bool TryEnqueue(T value, long priority)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Count == Capacity) return false;
        var heap = _entries.Span;
        var entry = new Entry(value, priority, checked(_sequence++));
        int index = Count++;
        while (index > 0)
        {
            int parent = (index - 1) / 2;
            if (!entry.Before(heap[parent])) break;
            heap[index] = heap[parent];
            index = parent;
        }
        heap[index] = entry;
        return true;
    }

    public bool TryPeek(out T value, out long priority)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Entry first = Count == 0 ? default : _entries.Span[0];
        value = first.Value;
        priority = first.Priority;
        return Count != 0;
    }

    public bool TryDequeue(out T value, out long priority)
    {
        if (!TryPeek(out value, out priority)) return false;
        var heap = _entries.Span;
        Entry last = heap[--Count];
        if (Count == 0) { _sequence = 0; return true; }
        int index = 0;
        while (index < Count / 2)
        {
            int child = 2 * index + 1;
            if (child + 1 < Count && heap[child + 1].Before(heap[child])) child++;
            if (!heap[child].Before(last)) break;
            heap[index] = heap[child];
            index = child;
        }
        heap[index] = last;
        return true;
    }

    public void Dispose()
    {
        _disposed = true;
        _entries.Dispose();
    }
}
