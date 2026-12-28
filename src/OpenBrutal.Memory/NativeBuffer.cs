using System.Runtime.InteropServices;
using OpenBrutal.Core;

namespace OpenBrutal.Memory;

/// <summary>Single-owner unmanaged memory. Borrowed spans are invalid after disposal; no concurrent mutation/disposal.</summary>
public sealed unsafe class NativeBuffer<T> : IDisposable where T : unmanaged
{
    private T* _pointer;
    private bool _disposed;
    public int Length { get; }
    public nuint ByteLength { get; }
    public nuint AllocationBytes { get; }

    public NativeBuffer(int length, nuint alignment = 64, bool zero = true)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (alignment < (nuint)IntPtr.Size) throw new ArgumentOutOfRangeException(nameof(alignment));
        Length = length;
        ByteLength = checked((nuint)length * (nuint)sizeof(T));
        AllocationBytes = Guard.AlignUp(ByteLength, alignment);
        if (length == 0) return;
        _pointer = (T*)NativeMemory.AlignedAlloc(AllocationBytes, alignment);
        if (_pointer == null) throw new OutOfMemoryException();
        if (zero) NativeMemory.Clear(_pointer, AllocationBytes);
    }

    public Span<T> Span
    {
        get { ObjectDisposedException.ThrowIf(_disposed, this); return new Span<T>(_pointer, Length); }
    }

    public nint Address
    {
        get { ObjectDisposedException.ThrowIf(_disposed, this); return (nint)_pointer; }
    }

    public void Dispose()
    {
        Release();
        GC.SuppressFinalize(this);
    }

    private void Release()
    {
        if (_disposed) return;
        _disposed = true;
        if (_pointer != null) NativeMemory.AlignedFree(_pointer);
        _pointer = null;
    }

    ~NativeBuffer() => Release();
}
