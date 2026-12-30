using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using OpenBrutal.Interop;
using Brutal;
using Brutal.Interop;

[InteropHandle]
internal readonly record struct ProbeToken(uint Pointer) : IInteropHandle<uint,ProbeToken>
{
    public bool IsNull() => Pointer==0;
}

[InteropHandle]
internal readonly record struct ProbePointer(nuint Pointer) : IInteropHandle<nuint,ProbePointer>
{
    public bool IsNull() => Pointer==0;
}

static partial class Checks
{
    private const string Probe="openbrutal_contract_fixture";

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
        Require(Token(new(uint.MaxValue)).Pointer==uint.MaxValue && Token(default).IsNull(),"C token roundtrip");
        Require(Pointer(new(nuint.MaxValue-7)).Pointer==nuint.MaxValue-7,"native width");
        Require(Length(null)==nuint.MaxValue && Length("")==0 && Length("ä🌙")==6,"UTF-8 short inputs");
        Require(Length(new string('界',900))==2700,"UTF-8 heap fallback");
        Throws<ArgumentException>(()=>Length("prefix\0tail"));
        Require(NullableResult(0)==null && Result(0)=="" && Result(1)=="café","borrowed C strings");
        Require(Apply(11,&Triple)==33,"reverse call");
        Console.WriteLine("C ABI passed: uint32, pointer width, UTF-8, nulls and callback.");
    }
}
