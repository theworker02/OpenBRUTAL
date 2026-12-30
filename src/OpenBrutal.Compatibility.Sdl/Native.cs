using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Brutal.Interop;

namespace Brutal.SdlApi;

// SDL3 bool is a single byte. Marshal handles through their Pointer property only.
internal static unsafe partial class Native
{
    [LibraryImport("SDL3",EntryPoint="SDL_Init")]
    internal static partial byte Init(SdlInitFlags flags);

    [LibraryImport("SDL3",EntryPoint="SDL_Quit")]
    internal static partial void Quit();

    [LibraryImport("SDL3",EntryPoint="SDL_GetError")]
    [return: MarshalUsing(typeof(InteropStringMarshaller))]
    internal static partial string GetError();

    [LibraryImport("SDL3",EntryPoint="SDL_CreateWindow")]
    [return: MarshalUsing(typeof(InteropHandleMarshaller<SdlWindow,nint>))]
    internal static partial SdlWindow CreateWindow([MarshalUsing(typeof(InteropStringMarshaller))] string title,int w,int h,[MarshalUsing(typeof(InteropHandleMarshaller<SdlWindow,nint>))] SdlWindowFlags flags);

    [LibraryImport("SDL3",EntryPoint="SDL_GetWindowSize")]
    internal static partial byte GetWindowSize([MarshalUsing(typeof(InteropHandleMarshaller<SdlWindow,nint>))] SdlWindow window,out int width,out int height);

    [LibraryImport("SDL3",EntryPoint="SDL_GetWindowTitle")]
    [return: MarshalUsing(typeof(InteropNullableStringMarshaller))]
    internal static partial string? GetWindowTitle([MarshalUsing(typeof(InteropHandleMarshaller<SdlWindow,nint>))] SdlWindow window);

    [LibraryImport("SDL3",EntryPoint="SDL_SetWindowTitle")]
    internal static partial byte SetWindowTitle([MarshalUsing(typeof(InteropHandleMarshaller<SdlWindow,nint>))] SdlWindow window,
        [MarshalUsing(typeof(InteropStringMarshaller))] string title);

    [LibraryImport("SDL3",EntryPoint="SDL_DestroyWindow")]
    internal static partial void DestroyWindow([MarshalUsing(typeof(InteropHandleMarshaller<SdlWindow,nint>))] SdlWindow window);

    [LibraryImport("SDL3",EntryPoint="SDL_CreateRenderer")]
    [return: MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))]
    internal static partial SdlRenderer CreateRenderer([MarshalUsing(typeof(InteropHandleMarshaller<SdlWindow,nint>))] SdlWindow window,[MarshalUsing(typeof(InteropStringMarshaller))] string? name);

    [LibraryImport("SDL3",EntryPoint="SDL_DestroyRenderer")]
    internal static partial void DestroyRenderer([MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))] SdlRenderer renderer);

    [LibraryImport("SDL3",EntryPoint="SDL_PollEvent")]
    internal static partial byte PollEvent(SdlEvent* value);

    [LibraryImport("SDL3",EntryPoint="SDL_PushEvent")]
    internal static partial byte PushEvent(SdlEvent* value);

    [LibraryImport("SDL3",EntryPoint="SDL_SetRenderVSync")]
    internal static partial byte SetRenderVSync([MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))] SdlRenderer renderer,int vsync);

    [LibraryImport("SDL3",EntryPoint="SDL_RenderClear")]
    internal static partial byte RenderClear([MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))] SdlRenderer renderer);

    [LibraryImport("SDL3",EntryPoint="SDL_SetRenderDrawColor")]
    internal static partial byte SetRenderDrawColor([MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))] SdlRenderer renderer,byte r,byte g,byte b,byte a);

    [LibraryImport("SDL3",EntryPoint="SDL_RenderFillRect")]
    internal static partial byte RenderFillRect([MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))] SdlRenderer renderer,SdlFRect* rect);

    [LibraryImport("SDL3",EntryPoint="SDL_RenderDebugText")]
    internal static partial byte RenderDebugText([MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))] SdlRenderer renderer,float x,float y,[MarshalUsing(typeof(InteropStringMarshaller))] string text);

    [LibraryImport("SDL3",EntryPoint="SDL_RenderPresent")]
    internal static partial byte RenderPresent([MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))] SdlRenderer renderer);

    [LibraryImport("SDL3",EntryPoint="SDL_RenderReadPixels")]
    internal static partial nint RenderReadPixels([MarshalUsing(typeof(InteropHandleMarshaller<SdlRenderer,nint>))] SdlRenderer renderer,nint rect);

    [LibraryImport("SDL3",EntryPoint="SDL_ReadSurfacePixel")]
    internal static partial byte ReadSurfacePixel(nint surface,int x,int y,out byte r,out byte g,out byte b,out byte a);

    [LibraryImport("SDL3",EntryPoint="SDL_DestroySurface")]
    internal static partial void DestroySurface(nint surface);
}
