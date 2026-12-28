using OpenBrutal.Core;

namespace OpenBrutal.Memory;

/// <summary>Fixed capacity bump allocator. All slices expire on Reset or Dispose. Single-threaded.</summary>
public sealed unsafe class NativeArena : IDisposable
{
    private readonly NativeBuffer<byte> _buffer;
    private readonly nuint _alignment;
    private nuint _used;
    private bool _disposed;
    public nuint Capacity => _buffer.ByteLength;
    public nuint Used => _used;
    public nuint HighWatermark { get; private set; }

    public NativeArena(int capacity, nuint maxAlignment = 64)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _buffer = new NativeBuffer<byte>(capacity, maxAlignment);
        _alignment = maxAlignment;
    }

    public Span<T> Allocate<T>(int count, nuint alignment = 0, bool clear = true) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        // 64-byte default handles ordinary scalar, vector and struct types; explicit callers ensure adequate alignment.
        alignment = alignment == 0 ? _alignment : alignment;
        if (alignment > _alignment) throw new ArgumentOutOfRangeException(nameof(alignment));
        nuint start = Guard.AlignUp(_used, alignment);
        nuint end = checked(start + checked((nuint)count * (nuint)sizeof(T)));
        if (end > Capacity) throw new OutOfMemoryException("Arena capacity exceeded.");
        var slice = new Span<T>((byte*)_buffer.Address + start, count);
        if (clear) slice.Clear();
        _used = end;
        HighWatermark = Math.Max(HighWatermark, _used);
        return slice;
    }

    public void Reset(bool clear = false)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (clear) _buffer.Span[..checked((int)_used)].Clear();
        _used = 0;
    }

    public void Dispose() { _disposed = true; _buffer.Dispose(); }
}
