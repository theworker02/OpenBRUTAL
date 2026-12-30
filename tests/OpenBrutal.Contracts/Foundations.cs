using Brutal;
using Brutal.Collections;
using Brutal.Memory;
using Brutal.Numerics;
using Brutal.Pointers;

static partial class Checks
{
    static unsafe void Foundations()
    {
        Require(Platform.CurrentFamily.Length>0,"platform");
        Throws<ArgumentOutOfRangeException>(()=>new ElementCount(-1));
        Throws<OverflowException>(()=>_ = new ByteSize(nuint.MaxValue)*new ElementCount(2));
        int* storage=stackalloc int[3];
        storage[0]=6;
        Ptr<int> cursor=storage;
        cursor.Offset(2).Value=41;
        Require(cursor[2]==41,"pointer elements");
        Ptr raw=cursor;
        var tail=cursor.Offset(new ElementCount(2));
        Require(raw.Offset(ByteSize.Of<int>(2))==tail.AsPtr() && tail.Offset(-2).Pointer==storage,"pointer units");
        int* typed=cursor;
        void* erased=cursor;
        Require(typed==erased && (Ptr)(nint)raw==raw && ((Ptr<int>)(nint)cursor).Pointer==typed,"pointer conversions");
        raw.AsSpan<int>(new(3))[1]=17;
        Require(cursor.AsSpan(new(3))[1]==17 && raw.Cast<int>().Value==storage[0],"span views");
        Require(cursor.Cast<byte>().Pointer==(byte*)storage && raw.IsNotNull() &&
            default(Ptr<int>).IsNull() && default(Ptr).AsSpan<byte>(new(0)).IsEmpty,"borrowed address");
        Throws<InvalidOperationException>(()=>default(Ptr<int>).AsSpan(new(1)));
        Throws<OverflowException>(()=>((Ptr)(nint)(-1)).Offset(new ByteSize(1)));
        Throws<OverflowException>(()=>((Ptr)(nint)(-1)).AsSpan<int>(new(1)));
        var numbers=Mem.AllocZeroed<int>(new ElementCount(4));
        try
        {
            Require(numbers.SequenceEqual([0,0,0,0]),"zero initialization");
            Require(ByteSize.Of(numbers)==ByteSize.Of<int>()*new ElementCount(4),"size");
            try { Mem.Free(numbers[1..]); throw new Exception("accepted slice"); }
            catch (ArgumentException) { numbers[2]=5; }
        }
        finally { Mem.Free(numbers); }
        Throws<ArgumentException>(()=>Mem.Free(new int[3].AsSpan()));
        using var owner=new PtrOwner<double>(2.5);
        Require(owner.Value==2.5,"owned value");
        owner.Dispose();
        Throws<ObjectDisposedException>(()=>_ = owner.Value);

        using var list=new NativeList<int>(2);
        list.AddRange([5,8]);
        list.AddRange(list.AsSpan());
        list.Insert(1,6);
        list.RemoveAt(3);
        Require(list.AsSpan().SequenceEqual([5,6,8,8]),"ordered insert, erase and self append");
        list.AsSpan().Reverse();
        int total=0;
        foreach (var v in list) total+=v;
        Require(total==27 && list[0]==8,"span and enumeration");
        Throws<ArgumentOutOfRangeException>(()=>list.RemoveAt(list.Count));

        var axis=new float3(0,1,0);
        var right=new float3(1,0,0);
        Require(float3.Dot(right,axis)==0 && float3.Cross(right,axis)==new float3(0,0,1),"basis");
        var matrix=float4x4.CreateRotationZ(MathF.PI/2)*float4x4.CreateTranslation(2,3,4);
        Require((float3.Transform(right,matrix)-new float3(2,4,4)).Length()<1e-5,"transform order");
        var freePool = new FreeListIndexPool(3, false);
        Require(freePool.Capacity == 3 && !freePool.AllowResize, "free pool capacity");
        Require(freePool.TryAdd(out int first) && first == 0, "free pool first index");
        Require(freePool.Add() == 1 && freePool.Add() == 2, "free pool sequential indices");
        Require(!freePool.TryAdd(out int full) && full == -1, "free pool full");
        Throws<InvalidOperationException>(() => freePool.Add());
        Require(!freePool.IsEmpty(0) && !freePool.IsEmpty(1), "allocated indices occupied");
        freePool.Remove(0);
        Require(freePool.IsEmpty(0) && !freePool.IsEmpty(1), "free tail state");
        Throws<InvalidOperationException>(() => freePool.Remove(0));
        freePool.Remove(2);
        Require(freePool.IsEmpty(2) && freePool.IsEmpty(0), "multiple free indices");
        Require(freePool.Add() == 2 && freePool.Add() == 0, "free pool LIFO reuse");
        Require(!freePool.IsEmpty(2) && !freePool.IsEmpty(0), "reused indices occupied");
        Throws<ArgumentOutOfRangeException>(() => freePool.IsEmpty(-1));
        Throws<ArgumentOutOfRangeException>(() => freePool.Remove(3));
        Throws<ArgumentOutOfRangeException>(() => freePool.Capacity = 2);
        freePool.Clear();
        Require(freePool.Capacity == 3 && freePool.Add() == 0, "clear retains capacity and resets indices");
        var growingPool = new FreeListIndexPool();
        Require(growingPool.AllowResize && growingPool.Add() == 0 && growingPool.Add() == 1, "default pool grows");
        growingPool[0] = 9;
        Require(growingPool[0] == 9 && !growingPool.IsEmpty(0), "raw live slot");
        growingPool.Remove(0);
        Require(growingPool[0] == -1 && growingPool.IsEmpty(0), "raw free tail");
        Throws<InvalidOperationException>(() => growingPool[0] = 0);
        Require(growingPool.Add() == 0, "protected free link remains reusable");
        var zeroPool = new FreeListIndexPool(0, false);
        Require(!zeroPool.TryAdd(out int zero) && zero == -1, "zero capacity");
        zeroPool.Capacity = 1;
        Require(zeroPool.Add() == 0 && zeroPool.Capacity == 1, "manual capacity increase");
        Throws<ArgumentOutOfRangeException>(() => new FreeListIndexPool(-1, true));

        Console.WriteLine("Core, memory, collections and numerics contracts passed.");
    }
}
