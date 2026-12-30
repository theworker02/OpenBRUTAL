namespace Brutal.Pointers;

/// <summary>Borrowed native address. The caller guarantees bounds, alignment and lifetime.</summary>
public readonly unsafe struct Ptr<T>(T* address) where T:unmanaged
{
    public static implicit operator Ptr<T>(T* pointer) => new(pointer);
    public ref T Value => ref this[0];
    public ref T this[int index]
    {
        get
        {
            if (address==null) throw new InvalidOperationException("Null pointer.");
            return ref address[index];
        }
    }
    public Ptr<T> Offset(int elements) => address==null
        ? throw new InvalidOperationException("Null pointer.") : new(address+elements);
}
