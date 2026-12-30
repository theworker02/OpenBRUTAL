namespace Brutal.Pointers;

/// <summary>Borrowed native address. The caller guarantees bounds, alignment and lifetime.</summary>
public readonly unsafe struct Ptr<T>(T* address) : INullable where T:unmanaged
{
    public T* Pointer => address;
    public bool IsNull() => address==null;
    public Ptr AsPtr() => new(address);
    public Ptr<U> Cast<U>() where U:unmanaged => new((U*)address);
    public Span<T> AsSpan(ElementCount length) => AsPtr().AsSpan<T>(length);
    public Ptr<T> Offset(ElementCount count) => AsPtr().Offset(ByteSize.Of<T>(count.Value)).Cast<T>();

    public static implicit operator Ptr<T>(T* pointer) => new(pointer);
    public static implicit operator Ptr(Ptr<T> value) => value.AsPtr();
    public static implicit operator T*(Ptr<T> value) => value.Pointer;
    public static implicit operator void*(Ptr<T> value) => value.Pointer;
    public static explicit operator Ptr<T>(nint value) => new((T*)value);
    public static explicit operator nint(Ptr<T> value) => (nint)value.Pointer;
    public ref T Value => ref this[0];
    public ref T this[int index]
    {
        get
        {
            if (address==null) throw new InvalidOperationException("Null pointer.");
            return ref address[index];
        }
    }
    public Ptr<T> Offset(int elements)
    {
        if (address==null) throw new InvalidOperationException("Null pointer.");
        if (elements>=0) return Offset(new ElementCount(elements));
        nuint bytes=checked((nuint)(-(long)elements)*(nuint)sizeof(T));
        return new((T*)checked((nuint)address-bytes));
    }
}

/// <summary>Non-owning address. Offsets are measured in bytes.</summary>
public readonly unsafe struct Ptr(void* address) : INullable, IEquatable<Ptr>
{
    public void* Pointer => address;
    public bool IsNull() => address==null;
    public Ptr<T> Cast<T>() where T:unmanaged => new((T*)address);
    public Ptr Offset(ByteSize byteOffset)
    {
        if (IsNull()) throw new InvalidOperationException("Null pointer.");
        return new((void*)checked((nuint)address+byteOffset.Value));
    }

    public Span<T> AsSpan<T>(ElementCount length) where T:unmanaged
    {
        if (length.Value==0) return [];
        if (IsNull()) throw new InvalidOperationException("Null pointer.");
        _=checked((nuint)address + (ByteSize.Of<T>(length.Value).Value - 1));
        return new Span<T>(address,length.Value);
    }

    public static implicit operator Ptr(void* value) => new(value);
    public static implicit operator void*(Ptr value) => value.Pointer;
    public static explicit operator Ptr(nint value) => new((void*)value);
    public static explicit operator nint(Ptr value) => (nint)value.Pointer;
    public bool Equals(Ptr other) => address==other.Pointer;
    public override bool Equals(object? obj) => obj is Ptr other && Equals(other);
    public override int GetHashCode() => ((nint)address).GetHashCode();
    public static bool operator ==(Ptr left,Ptr right) => left.Equals(right);
    public static bool operator !=(Ptr left,Ptr right) => !left.Equals(right);
}
