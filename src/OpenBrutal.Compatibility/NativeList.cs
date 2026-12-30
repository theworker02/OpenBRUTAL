using OpenBrutal.Collections;

namespace Brutal.Collections;

/// <summary>Single-owner list. Structural edits invalidate all borrowed spans and enumerators.</summary>
public sealed class NativeList<T>(int capacity=16) : IDisposable where T:unmanaged
{
    private readonly NativeVector<T> items=new(capacity);
    public int Count => items.Count;
    public int Capacity => items.Capacity;
    public T this[int index] { get => items[index]; set => items[index]=value; }
    public Span<T> AsSpan() => items.Span;
    public Span<T>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();
    public void Add(T value) => items.Add(value);
    public void AddRange(ReadOnlySpan<T> values)
    {
        int required=checked(Count+values.Length);
        if (required>Capacity && values.Overlaps(items.Span)) values=values.ToArray();
        items.EnsureCapacity(required);
        foreach (var value in values) items.Add(value);
    }
    public void Insert(int index,T value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index,Count);
        items.Add(default);
        var span=items.Span;
        span[index..^1].CopyTo(span[(index+1)..]);
        span[index]=value;
    }
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index,Count);
        var span=items.Span;
        span[(index+1)..].CopyTo(span[index..]);
        items.Pop();
    }
    public void Clear() => items.Clear();
    public void Dispose() => items.Dispose();
}
