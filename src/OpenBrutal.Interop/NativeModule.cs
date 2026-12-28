using System.Runtime.InteropServices;

namespace OpenBrutal.Interop;

/// <summary>Owns a native module. Use trusted module names/paths and ABI-correct delegates.</summary>
public sealed class NativeModule : IDisposable
{
    private readonly object _gate = new();
    private nint _handle;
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

    public bool HasExport(string symbol)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposeRequested, this);
            return NativeLibrary.TryGetExport(_handle, symbol, out _);
        }
    }

    /// <summary>Delegate is only valid for the synchronous duration of the callback; never store it or return it.</summary>
    public TResult Invoke<TDelegate, TResult>(string symbol, Func<TDelegate, TResult> callback) where TDelegate : Delegate
    {
        ArgumentNullException.ThrowIfNull(callback);
        TDelegate function;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposeRequested, this);
            function = Marshal.GetDelegateForFunctionPointer<TDelegate>(NativeLibrary.GetExport(_handle, symbol));
            _activeCalls++;
        }
        try { return callback(function); }
        finally
        {
            lock (_gate) { _activeCalls--; FreeIfIdle(); }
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
        lock (_gate) { _disposeRequested = true; FreeIfIdle(); }
    }

    public void Dispose() { Release(); GC.SuppressFinalize(this); }
    ~NativeModule() => Release();
}
