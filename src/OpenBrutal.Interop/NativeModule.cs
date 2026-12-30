using System.Runtime.InteropServices;

namespace OpenBrutal.Interop;

/// <summary>Owns a native module. Use trusted module names/paths and ABI-correct delegates.</summary>
public sealed class NativeModule : IDisposable
{
    private readonly object _gate = new();
    private nint _handle;
    private readonly Dictionary<(Type Signature,string Symbol),object> _bindings=new();
    private int _activeCalls;
    private bool _disposeRequested;
    private NativeModule(nint handle) => _handle = handle;

    public static NativeModule Load(string name) => new(NativeLibrary.Load(name));

    public static bool TryLoad(string name, out NativeModule? module)
    {
        if (NativeLibrary.TryLoad(name, out nint handle)) { module = new NativeModule(handle); return true; }
        module = null;
        return false;
    }

    private static void ValidateSymbol(string symbol)
    {
        ArgumentException.ThrowIfNullOrEmpty(symbol);
        if (symbol.Contains('\0')) throw new ArgumentException("Embedded NUL in export name.",nameof(symbol));
    }

    public bool HasExport(string symbol)
    {
        ValidateSymbol(symbol);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposeRequested, this);
            return NativeLibrary.TryGetExport(_handle, symbol, out _);
        }
    }

    /// <summary>Resolve a trusted C export once per name and delegate type. No call outlives its module lease.</summary>
    public Binding<TDelegate> Bind<TDelegate>(string symbol) where TDelegate:Delegate
    {
        ValidateSymbol(symbol);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposeRequested,this);
            var key=(typeof(TDelegate),symbol);
            if (_bindings.TryGetValue(key,out var existing)) return (Binding<TDelegate>)existing;
            var function=Marshal.GetDelegateForFunctionPointer<TDelegate>(NativeLibrary.GetExport(_handle,symbol));
            var binding=new Binding<TDelegate>(this,function);
            _bindings.Add(key,binding);
            return binding;
        }
    }

    /// <summary>The delegate must only be used during the synchronous callback. Never store or return it.</summary>
    public TResult Invoke<TDelegate,TResult>(string symbol,Func<TDelegate,TResult> callback) where TDelegate:Delegate
    {
        ArgumentNullException.ThrowIfNull(callback);
        return Bind<TDelegate>(symbol).Invoke(callback);
    }

    public sealed class Binding<TDelegate> where TDelegate:Delegate
    {
        private readonly NativeModule module;
        private readonly TDelegate function;
        internal Binding(NativeModule module,TDelegate function) => (this.module,this.function)=(module,function);

        /// <summary>Reject new calls after disposal. In-flight callbacks keep the library loaded.</summary>
        public TResult Invoke<TResult>(Func<TDelegate,TResult> callback)
        {
            ArgumentNullException.ThrowIfNull(callback);
            lock (module._gate)
            {
                ObjectDisposedException.ThrowIf(module._disposeRequested,module);
                module._activeCalls++;
            }
            try { return callback(function); }
            finally
            {
                lock (module._gate)
                {
                    module._activeCalls--;
                    module.FreeIfIdle();
                }
            }
        }
    }

    private void FreeIfIdle()
    {
        if (_disposeRequested && _activeCalls == 0 && _handle != 0)
        {
            NativeLibrary.Free(_handle);
            _handle = 0;
        }
    }

    private void Release()
    {
        lock (_gate) { _disposeRequested = true; _bindings.Clear(); FreeIfIdle(); }
    }

    public void Dispose() { Release(); GC.SuppressFinalize(this); }
    ~NativeModule() => Release();
}
