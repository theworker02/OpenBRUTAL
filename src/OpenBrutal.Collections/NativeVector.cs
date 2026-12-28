using OpenBrutal.Core;
using OpenBrutal.Memory;

namespace OpenBrutal.Collections;

/// <summary>Growable native vector. Borrowed spans expire on growth or disposal. Single-threaded.</summary>
public sealed class NativeVector<T> : IDisposable where T : unmanaged
{
    private NativeBuffer<T> _buffer;
    private bool _disposed;
    public int Count { get; private set; }
    public int Capacity => _buffer.Length;
    public Span<T> Span { get { Check(); return _buffer.Span[..Count]; } }

    public NativeVector(int initialCapacity = 16) => _buffer = new NativeBuffer<T>(initialCapacity);
    private void Check() => ObjectDisposedException.ThrowIf(_disposed, this);

    public T this[int index]
    {
        get { Check(); Guard.Index(index, Count); return _buffer.Span[index]; }
        set { Check(); Guard.Index(index, Count); _buffer.Span[index] = value; }
    }

    public void EnsureCapacity(int required)
    {
        Check();
        ArgumentOutOfRangeException.ThrowIfNegative(required);
        if (required <= Capacity) return;
        int next = Math.Max(required, Capacity <= int.MaxValue / 2 ? Math.Max(4, Capacity * 2) : int.MaxValue);
        var replacement = new NativeBuffer<T>(next);
        Span.CopyTo(replacement.Span);
        _buffer.Dispose();
        _buffer = replacement;
    }

    public void Add(T item)
    {
        EnsureCapacity(checked(Count + 1));
        _buffer.Span[Count++] = item;
    }

    public T Pop()
    {
        Check();
        if (Count == 0) throw new InvalidOperationException("Vector is empty.");
        int index = --Count;
        T value = _buffer.Span[index];
        _buffer.Span[index] = default;
        return value;
    }

    public T RemoveAtSwapBack(int index)
    {
        Check();
        Guard.Index(index, Count);
        T removed = _buffer.Span[index];
        _buffer.Span[index] = _buffer.Span[--Count];
        _buffer.Span[Count] = default;
        return removed;
    }

    public void Clear() { Check(); Span.Clear(); Count = 0; }
    public void Dispose() { _disposed = true; _buffer.Dispose(); }
}
