using System.Runtime.InteropServices;
using OpenBrutal.Interop;

namespace OpenBrutal.Platform;

public enum InputKind { Quit, Close, FocusLost, Size, KeyDown, KeyUp, PointerMove, ButtonDown, ButtonUp }
public readonly record struct InputEvent(InputKind Kind, uint Window, int Code = 0, int X = 0, int Y = 0, bool Repeat = false);

/// <summary>Exclusive SDL2 video and event queue owner. Create, use and dispose on the main thread.</summary>
public sealed partial class SdlVideo : IDisposable
{
    private const uint Video = 0x20, Rgba = 0x16762004;
    private static int occupied;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private readonly NativeModule module;
    private readonly List<Window> windows = [];
    private bool disposed;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Init(uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint WasInit(uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Quit(uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Ready();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint ErrorText();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Release(nint ptr);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Poll(out RawEvent e);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Push(ref RawEvent e);

    // SDL2 x64 layout. tools/sdl2/abi-layout.c checks offsets and constants against the C headers.
    [StructLayout(LayoutKind.Explicit, Size = 56)]
    internal struct RawEvent
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public uint Window;
        [FieldOffset(12)] public byte Detail;
        [FieldOffset(13)] public byte Repeat;
        [FieldOffset(16)] public int Code;
        [FieldOffset(16)] public byte Button;
        [FieldOffset(20)] public int X;
        [FieldOffset(24)] public int Y;
        [FieldOffset(8)] public nint DropText;
        [FieldOffset(16)] public nint EditingText;
    }

    public SdlVideo(string libraryPath)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 ||
            (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()))
            throw new PlatformNotSupportedException("SDL2 bindings target Windows and Linux x64.");
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryPath);
        if (Interlocked.Exchange(ref occupied, 1) != 0) throw new InvalidOperationException("SDL video already owned.");
        try
        {
            module = NativeModule.Load(libraryPath);
            try
            {
                foreach (var symbol in new[] { "SDL_QuitSubSystem", "SDL_DestroyWindow", "SDL_DestroyRenderer",
                    "SDL_DestroyTexture", "SDL_free", "SDL_RenderCopy", "SDL_GetWindowID", "SDL_PollEvent" })
                    if (!module.HasExport(symbol)) throw new EntryPointNotFoundException(symbol);
                if (module.Invoke<WasInit,uint>("SDL_WasInit", f => f(Video)) != 0)
                    throw new InvalidOperationException("SDL2 video is already initialized by another owner.");
                module.Invoke<Ready,int>("SDL_SetMainReady", f => { f(); return 0; });
                if (module.Invoke<Init,int>("SDL_InitSubSystem", f => f(Video)) != 0) throw Error();
            }
            catch { module.Dispose(); throw; }
        }
        catch { Volatile.Write(ref occupied, 0); throw; }
    }

    private InvalidOperationException Error() => new("SDL2: " +
        module.Invoke<ErrorText,string?>("SDL_GetError", f => Marshal.PtrToStringUTF8(f())));

    private void Check()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("Wrong SDL2 thread.");
    }

    public bool TryPoll(out InputEvent input)
    {
        Check();
        while (true)
        {
            RawEvent raw = default;
            if (module.Invoke<Poll,int>("SDL_PollEvent", f => f(out raw)) == 0)
            {
                input = default;
                return false;
            }
            if (raw.Type is 0x1000 or 0x1001 or 0x305)
            {
                Destroy("SDL_free", raw.Type == 0x305 ? raw.EditingText : raw.DropText);
                continue;
            }
            if (Translate(raw) is InputEvent e) { input = e; return true; }
        }
    }

    internal static InputEvent? Translate(RawEvent e) => e.Type switch
    {
        0x100 => new(InputKind.Quit, 0),
        0x200 when e.Detail == 14 => new(InputKind.Close, e.Window),
        0x200 when e.Detail == 13 => new(InputKind.FocusLost, e.Window),
        0x200 when e.Detail == 6 => new(InputKind.Size, e.Window, X: e.Code, Y: e.X),
        0x300 or 0x301 => new(e.Type == 0x300 ? InputKind.KeyDown : InputKind.KeyUp, e.Window, e.Code, Repeat: e.Repeat != 0),
        0x400 => new(InputKind.PointerMove, e.Window, X: e.X, Y: e.Y),
        0x401 or 0x402 => new(e.Type == 0x401 ? InputKind.ButtonDown : InputKind.ButtonUp, e.Window, e.Button, e.X, e.Y),
        _ => null
    };

    internal void EnqueueForTest(RawEvent e)
    {
        Check();
        if (module.Invoke<Push,int>("SDL_PushEvent", f => f(ref e)) != 1) throw Error();
    }

    private void Destroy(string symbol, nint handle)
    {
        if (handle != 0) module.Invoke<Release,int>(symbol, f => { f(handle); return 0; });
    }

    public void Dispose()
    {
        if (disposed) return;
        Check();
        while (windows.Count > 0) windows[^1].Dispose();
        module.Invoke<Quit,int>("SDL_QuitSubSystem", f => { f(Video); return 0; });
        module.Dispose();
        disposed = true;
        Volatile.Write(ref occupied, 0);
    }
}
