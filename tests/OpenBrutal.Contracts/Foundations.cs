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
        Console.WriteLine("Core, memory, collections and numerics contracts passed.");
    }
}
