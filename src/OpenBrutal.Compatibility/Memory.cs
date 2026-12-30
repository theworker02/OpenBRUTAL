using OpenBrutal.Memory;

namespace Brutal.Memory;

public static class Mem
{
    // Retain each owner while callers work with an unrooted native span.
    private static class Live<T> where T:unmanaged
    {
        internal static readonly Dictionary<nint,NativeBuffer<T>> Buffers=new();
    }

    public static Span<T> AllocZeroed<T>(ElementCount count) where T:unmanaged
    {
        if (count.Value==0) return [];
        var owner=new NativeBuffer<T>(count.Value);
        var buffers=Live<T>.Buffers;
        lock (buffers) buffers.Add(owner.Address,owner);
        return owner.Span;
    }

    /// <summary>Pass the original full span exactly once. All aliases expire at this call.</summary>
    public static unsafe void Free<T>(Span<T> values) where T:unmanaged
    {
        if (values.IsEmpty) return;
        var buffers=Live<T>.Buffers;
        fixed (T* address=values)
        lock (buffers)
        {
            if (!buffers.TryGetValue((nint)address,out var owner) || owner.Length!=values.Length)
                throw new ArgumentException("Expected the complete live allocation.",nameof(values));
            buffers.Remove(owner.Address);
            owner.Dispose();
        }
    }
}

public sealed class PtrOwner<T> : IDisposable where T:unmanaged
{
    private readonly NativeBuffer<T> storage=new(1);
    public PtrOwner(T initial) => storage.Span[0]=initial;
    public T Value { get => storage.Span[0]; set => storage.Span[0]=value; }
    public void Dispose() => storage.Dispose();
}
