using System.Runtime.InteropServices;
using Brutal.Interop;

namespace Brutal.SdlApi;

[Flags] public enum SdlInitFlags : uint { Video=0x20 }
[Flags] public enum SdlWindowFlags : ulong { Hidden=8, Resizable=32 }
public enum SdlEventType : uint { Quit=256, WindowCloseRequested=528, KeyDown=768, KeyUp=769 }
public enum SdlScancode { Unknown=0, Escape=41 }

[StructLayout(LayoutKind.Sequential)]
public struct SdlFRect { public float x,y,w,h; }

[StructLayout(LayoutKind.Sequential)]
public struct SdlKeyboardEvent
{
    public SdlEventType type;
    public uint reserved;
    public ulong timestamp;
    public uint windowID,which;
    public SdlScancode scancode;
    public uint key;
    public ushort mod,raw;
    public byte down,repeat;
}

[StructLayout(LayoutKind.Explicit, Size=128)]
public struct SdlEvent
{
    [FieldOffset(0)] public SdlEventType type;
    [FieldOffset(0)] public SdlKeyboardEvent key;
}

// Keep the managed lease separate from the native pointer passed to C. A reused
// address must never let an old copy of a handle destroy a newly created object.
[InteropHandle]
public readonly record struct SdlWindow(nint Pointer) : IInteropHandle<nint,SdlWindow>,IDisposable
{
    internal long Lease { get; init; }
    public bool IsNull() => Pointer==0;
    public SdlRenderer CreateRenderer(string? name) => Sdl.Render.CreateRenderer(this,name);
    public bool GetSize(out int w,out int h) => Sdl.Video.GetWindowSize(this,out w,out h);
    public string? GetTitle() => Sdl.Video.GetWindowTitle(this);
    public bool SetTitle(string title) => Sdl.Video.SetWindowTitle(this,title);
    public void Dispose() => Sdl.Video.DestroyWindow(this);
}

[InteropHandle]
public readonly record struct SdlRenderer(nint Pointer) : IInteropHandle<nint,SdlRenderer>,IDisposable
{
    internal long Lease { get; init; }
    public bool IsNull() => Pointer==0;
    public bool SetRenderVSync(int vsync) => Sdl.Render.SetRenderVSync(this,vsync);
    public bool SetRenderDrawColor(byte r,byte g,byte b,byte a) => Sdl.Render.SetRenderDrawColor(this,r,g,b,a);
    public bool RenderClear() => Sdl.Render.RenderClear(this);
    public unsafe bool RenderFillRect(SdlFRect* rect) => Sdl.Render.RenderFillRect(this,rect);
    public bool RenderDebugText(float x,float y,string str) => Sdl.Render.RenderDebugText(this,x,y,str);
    public bool RenderPresent() => Sdl.Render.RenderPresent(this);
    public void Dispose() => Sdl.Render.DestroyRenderer(this);
}

public sealed class SdlException(string message) : Exception(message);
