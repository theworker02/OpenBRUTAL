using OpenBrutal.Memory;

namespace OpenBrutal.Collections;

/// <summary>Fixed-capacity native FIFO; intentionally does not overwrite unread entries.</summary>
public sealed class NativeRingQueue<T> : IDisposable where T : unmanaged
{
    private readonly NativeBuffer<T> _buffer;
    private int _head, _tail;
    private bool _disposed;
    public int Capacity => _buffer.Length;
    public int Count { get; private set; }
    public NativeRingQueue(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _buffer = new NativeBuffer<T>(capacity);
    }

    public bool TryEnqueue(T value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Count == Capacity) return false;
        _buffer.Span[_tail] = value;
        if (++_tail == Capacity) _tail = 0;
        Count++;
        return true;
    }

    public bool TryDequeue(out T value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Count == 0) { value = default; return false; }
        value = _buffer.Span[_head];
        _buffer.Span[_head] = default;
        if (++_head == Capacity) _head = 0;
        Count--;
        return true;
    }

    public void Dispose() { _disposed = true; _buffer.Dispose(); }
}
