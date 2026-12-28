using OpenBrutal.Core;

namespace OpenBrutal.Memory;

public readonly record struct PoolHandle(long Owner, int Slot, ulong Generation);

/// <summary>Fixed-size slab with O(1) rental, generation-checked handles and a free-slot stack. Single-threaded.</summary>
public sealed class NativePool<T> : IDisposable where T : unmanaged
{
    // Owner IDs use a non-generic counter to avoid collisions across element types.
    private readonly long _owner = PoolIdentity.Next();
    private readonly NativeBuffer<T> _values;
    private readonly ulong[] _generations;
    private readonly bool[] _active;
    private readonly int[] _free;
    private int _available;
    private bool _disposed;
    public int Capacity => _free.Length;
    public int Count { get; private set; }

    public NativePool(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _values = new NativeBuffer<T>(capacity);
        _generations = new ulong[capacity];
        _active = new bool[capacity];
        _free = new int[capacity];
        for (int i = 0; i < capacity; i++) { _free[i] = capacity - 1 - i; _generations[i] = 1; }
        _available = capacity;
    }

    public PoolHandle Rent(T value = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_available == 0) throw new InvalidOperationException("Pool exhausted.");
        int slot = _free[--_available];
        _active[slot] = true;
        _values.Span[slot] = value;
        Count++;
        return new PoolHandle(_owner, slot, _generations[slot]);
    }

    public bool IsAlive(PoolHandle handle) => !_disposed && handle.Owner == _owner &&
        (uint)handle.Slot < (uint)Capacity && _active[handle.Slot] && _generations[handle.Slot] == handle.Generation;

    private int Validate(PoolHandle handle)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!IsAlive(handle)) throw new InvalidOperationException("Invalid, foreign or stale pool handle.");
        return handle.Slot;
    }

    public T Get(PoolHandle handle) => _values.Span[Validate(handle)];
    public void Set(PoolHandle handle, T value) => _values.Span[Validate(handle)] = value;

    public void Return(PoolHandle handle)
    {
        int slot = Validate(handle);
        _active[slot] = false;
        _values.Span[slot] = default;
        Count--;
        // Retire the slot rather than allowing generation wraparound.
        if (_generations[slot] != ulong.MaxValue)
        {
            _generations[slot]++;
            _free[_available++] = slot;
        }
    }

    public void Dispose() { _disposed = true; _values.Dispose(); }
}

internal static class PoolIdentity
{
    private static long _next;
    public static long Next() => Interlocked.Increment(ref _next);
}
