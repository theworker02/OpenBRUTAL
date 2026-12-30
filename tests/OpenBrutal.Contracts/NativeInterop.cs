using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using OpenBrutal.Interop;
using Brutal;
using Brutal.Interop;

[InteropHandle]
internal readonly partial record struct ProbeToken : IInteropHandle<uint,ProbeToken>;

[InteropHandle]
internal readonly partial record struct ProbePointer(nuint Pointer) : IInteropHandle<nuint,ProbePointer>;

static partial class Checks
{
    private const string Probe="openbrutal_contract_fixture";

    [LibraryImport(Probe,EntryPoint="ob_bool8")]
    private static partial Bool8 Flag8(Bool8 value);

    [LibraryImport(Probe,EntryPoint="ob_bool32")]
    private static partial Bool32 Flag32(Bool32 value);

    [LibraryImport(Probe,EntryPoint="ob_token")]
    [return: MarshalUsing(typeof(InteropHandleMarshaller<ProbeToken,uint>))]
    private static partial ProbeToken Token([MarshalUsing(typeof(InteropHandleMarshaller<ProbeToken,uint>))] ProbeToken value);

    [LibraryImport(Probe,EntryPoint="ob_pointer")]
    [return: MarshalUsing(typeof(InteropHandleMarshaller<ProbePointer,nuint>))]
    private static partial ProbePointer Pointer([MarshalUsing(typeof(InteropHandleMarshaller<ProbePointer,nuint>))] ProbePointer value);

    [LibraryImport(Probe,EntryPoint="ob_length")]
    private static partial nuint Length([MarshalUsing(typeof(InteropStringMarshaller))] string? value);

    [LibraryImport(Probe,EntryPoint="ob_borrowed")]
    [return: MarshalUsing(typeof(InteropNullableStringMarshaller))]
    private static partial string? NullableResult(int present);

    [LibraryImport(Probe,EntryPoint="ob_borrowed")]
    [return: MarshalUsing(typeof(InteropStringMarshaller))]
    private static partial string Result(int present);

    [LibraryImport(Probe,EntryPoint="ob_apply")]
    private static unsafe partial int Apply(int value,delegate* unmanaged[Cdecl]<int,int> callback);

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static int Triple(int value) => 3*value;

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvStdcall)])]
    private static int DoubleStdcall(int value) => 2*value;

    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static int FastSubtract(int a,int b) => a-b;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate uint TokenFn(uint token);

    private static void TestBindings(string path)
    {
        using var module=NativeModule.Load(path);
        var bound=module.Bind<TokenFn>("ob_token");
        Require(ReferenceEquals(bound,module.Bind<TokenFn>("ob_token")),"binding cache");
        Throws<EntryPointNotFoundException>(()=>module.Bind<TokenFn>("no_such_entry"));
        Throws<ArgumentException>(()=>module.Bind<TokenFn>("ob_token\0other"));
        Throws<FormatException>(()=>bound.Invoke<int>(_=>throw new FormatException()));
        using var started=new ManualResetEventSlim();
        using var release=new ManualResetEventSlim();
        var call=Task.Run(()=>bound.Invoke(fn=>
        {
            started.Set();
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            return fn(37);
        }));
        try
        {
            Require(started.Wait(TimeSpan.FromSeconds(10)),"call started");
            module.Dispose();
            Throws<ObjectDisposedException>(()=>bound.Invoke(fn=>fn(0)));
        }
        finally { release.Set(); }
        Require(call.GetAwaiter().GetResult()==37,"active binding survives concurrent disposal");
    }

    private static unsafe void NativeInterop()
    {
        Require(sizeof(Bool8)==1 && sizeof(Bool32)==4,"native bool widths");
        Bool8 yes=true;
        Bool32 no=false;
        Span<byte> utf8=stackalloc byte[5];
        Span<char> chars=stackalloc char[5];
        Require(yes.TryFormat(utf8,out int size,"l") && utf8[..size].SequenceEqual("true"u8),"lowercase UTF-8");
        Require(!no.TryFormat(utf8[..4],out size) && size==0,"short output");
        Require(no.TryFormat(chars,out size) && chars[..size].SequenceEqual("False"),"character format");
        Require(Brutal.Extensions.BoolExtensions.TryFormat(false,chars,out size,"l") &&
            chars[..size].SequenceEqual("false"),"bool extension");
        Require(default(ProbeToken).IsNull() && new ProbeToken(1).IsNotNull(),"typed null");
        Require(InteropHandleMarshaller<ProbeToken,uint>.ConvertToManaged(42).Pointer==42,"token");
        Require(InteropNullableStringMarshaller.ManagedToUnmanagedOut.ConvertToManaged(null)==null,"nullable");
        Require(InteropStringMarshaller.ManagedToUnmanagedOut.ConvertToManaged(null)=="","empty");
        string? path=Environment.GetEnvironmentVariable("OPENBRUTAL_INTEROP_PROBE");
        if (string.IsNullOrEmpty(path))
        {
            Console.WriteLine("Native probe skipped. Set OPENBRUTAL_INTEROP_PROBE to the compiled fixture.");
            return;
        }
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("Expected absolute probe path.");
        TestBindings(path);
        // One process-lifetime handle. LibraryImport caches its function addresses.
        nint library=NativeLibrary.Load(path);
        NativeLibrary.SetDllImportResolver(typeof(Checks).Assembly,(name,_,_)=>name==Probe ? library : 0);
        if (OperatingSystem.IsWindows())
        {
            int instance=35;
            Require(WindowsProbe.ob_member(&instance,7)==42,"thiscall receiver");
            Require(WindowsProbe.ob_fast(37,5,&FastSubtract)==32,"fastcall callback");
            Require(WindowsProbe.ob_dispatch(14,&DoubleStdcall)==29,"stdcall export and callback");
            Require(WindowsProbe.ob_cdecl_dispatch(14,&DoubleStdcall)==27,"cdecl export and stdcall callback");
        }
        CheckFrame();
        ReadOnlySpan<int> layout = [
            sizeof(ProbeNative.ob_packet), sizeof(ProbeNative.ob_word),
            (int)Marshal.OffsetOf<ProbeNative.ob_packet>("data"),
            (int)Marshal.OffsetOf<ProbeNative.ob_packet>("codes"),
            (int)Marshal.OffsetOf<ProbeNative.ob_packet>("cookie"),
            (int)Marshal.OffsetOf<ProbeNative.ob_word>("scalar")
        ];
        for (int i=0; i<layout.Length; i++)
            Require(ProbeNative.ob_layout(i)==(nuint)layout[i], $"C layout mismatch at index {i}");
        var packet=new ProbeNative.ob_packet { tag=3, cookie=nuint.MaxValue };
        packet.data.scalar=1.25f;
        packet.codes[2]=9;
        var adjusted=ProbeNative.ob_adjust(packet,0.75f);
        Require(adjusted.data.bits==0x40000000 && adjusted.codes[2]==12 && adjusted.cookie==nuint.MaxValue-1 &&
            packet.codes[2]==9 && packet.data.scalar==1.25f,"by-value record and union overlay");
        Require(ProbeNative.ob_reverse(adjusted.data).bits==0xbfffffffu,"by-value union");
        Require(ProbeNative.ob_bool8(1)==255 && ProbeNative.ob_bool32(1)==0x80000000u,"generated flags");
        Require(ProbeNative.ob_pointer(nuint.MaxValue)==nuint.MaxValue &&
            ProbeNative.ob_token(uint.MaxValue)==uint.MaxValue,"generated unsigned ABI");
        byte* borrowed=ProbeNative.ob_borrowed(1);
        Require(ProbeNative.ob_length(borrowed)==5 && ProbeNative.ob_borrowed(0)==null,"generated borrowed bytes");
        Require(ProbeNative.ob_apply(5,&Triple)==15,"generated reverse callback");
        float* samples=stackalloc float[] { -1, 2, 4 };
        Require(ProbeNative.ob_scale(samples,2,1.5f)==1 && samples[0]==-1.5f &&
            samples[1]==3 && samples[2]==4 && ProbeNative.ob_scale(null,1,1)==0,"generated buffer bounds");
        Require(Flag8(true) && !Flag8(false) && Flag32(true) && !Flag32(false),"noncanonical native booleans");
        Require(Token(new(uint.MaxValue)).Pointer==uint.MaxValue && Token(default).IsNull(),"C token roundtrip");
        Require(Pointer(new(nuint.MaxValue-7)).Pointer==nuint.MaxValue-7,"native width");
        Require(Length(null)==nuint.MaxValue && Length("")==0 && Length("ä🌙")==6,"UTF-8 short inputs");
        Require(Length(new string('界',900))==2700,"UTF-8 heap fallback");
        Throws<ArgumentException>(()=>Length("prefix\0tail"));
        Require(NullableResult(0)==null && Result(0)=="" && Result(1)=="café","borrowed C strings");
        Require(Apply(11,&Triple)==33,"reverse call");
        Console.WriteLine("C ABI passed: Bool8, Bool32, uint32, pointer width, UTF-8, nulls and callback.");
    }
}
