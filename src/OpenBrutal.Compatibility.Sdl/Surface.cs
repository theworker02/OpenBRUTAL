using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Brutal.Interop;

namespace Brutal.SdlApi;

public enum SdlPixelFormat : uint { Unknown=0, Rgba8888=373694468, Abgr8888=376840196 }

[StructLayout(LayoutKind.Sequential)]
public struct SdlColor { public byte r,g,b,a; }

/// <summary>Borrowed view of SDL-owned memory. Never free the pixel pointer separately.</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct SdlSurface
{
    public uint flags;
    public SdlPixelFormat format;
    public int w,h,pitch;
    public void* pixels;
    public int refcount;
    public void* reserved;
}

public static unsafe partial class Sdl
{
    /// <summary>Raw SDL functions. Caller owns each returned surface and must destroy it exactly once.</summary>
    public static partial class PInvoke
    {
        [LibraryImport("SDL3",EntryPoint="SDL_CreateSurface")]
        public static partial SdlSurface* CreateSurface(int width,int height,SdlPixelFormat format);

        [LibraryImport("SDL3",EntryPoint="SDL_DestroySurface")]
        public static partial void DestroySurface(SdlSurface* surface);

        [LibraryImport("SDL3",EntryPoint="SDL_WriteSurfacePixel")]
        public static partial byte WriteSurfacePixel(SdlSurface* surface,int x,int y,byte r,byte g,byte b,byte a);

        [LibraryImport("SDL3",EntryPoint="SDL_ReadSurfacePixel")]
        public static partial byte ReadSurfacePixel(SdlSurface* surface,int x,int y,out byte r,out byte g,out byte b,out byte a);

        [LibraryImport("SDL3",EntryPoint="SDL_GetPixelFormatName")]
        [return: MarshalUsing(typeof(InteropNullableStringMarshaller))]
        public static partial string? GetPixelFormatName(SdlPixelFormat format);

        [LibraryImport("SDL3",EntryPoint="SDL_SaveBMP")]
        public static partial byte SaveBMP(SdlSurface* surface,[MarshalUsing(typeof(InteropStringMarshaller))] string file);
    }
}
