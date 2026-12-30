using Frame = ProbeNative.ob_frame;

static partial class Checks
{
    private static unsafe void CheckFrame()
    {
        Require(ProbeNative.ob_frame_size()==(nuint)sizeof(Frame) &&
            ProbeNative.ob_frame_offset()==Frame.valuesOffset,"flexible C layout");
        Span<byte> storage=stackalloc byte[sizeof(Frame)+3*sizeof(ushort)];
        storage.Fill(0xff);
        fixed (byte* address=storage)
        {
            var frame=(Frame*)address;
            frame->mode=14; // Truncates to three bits.
            frame->delta=-121;
            frame->sequence=65535;
            frame->count=3;
            var values=Frame.values(storage,3);
            values[0]=100;
            values[1]=200;
            values[2]=300;
            Require(ProbeNative.ob_frame_edit(frame,(nuint)storage.Length-1)==0,"native tail bounds");
            Require(ProbeNative.ob_frame_edit(frame,(nuint)storage.Length)==1,"C reads managed bitfields");
            Require(frame->mode==6 && frame->delta==-256 && frame->sequence==65535 &&
                (storage[1]&0xf0)==0xf0,"signed bitfield and neighboring bits");
            Require(values[0]==106 && values[1]==206 && values[2]==306,"flexible array writeback");
            frame->delta=255;
            Require(frame->delta==255 && frame->mode==6,"signed maximum");
        }
        Require(Frame.values(storage[..sizeof(Frame)],0).IsEmpty,"empty flexible array");
        Throws<ArgumentException>(()=>Frame.values(new byte[1],0));
        Throws<ArgumentOutOfRangeException>(()=>Frame.values(new byte[sizeof(Frame)],1));
        Throws<ArgumentOutOfRangeException>(()=>Frame.values(new byte[sizeof(Frame)],-1));
        Throws<OverflowException>(()=>Frame.values(new byte[sizeof(Frame)],int.MaxValue));
    }
}
