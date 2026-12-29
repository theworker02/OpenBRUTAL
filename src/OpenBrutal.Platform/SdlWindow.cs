using System.Runtime.InteropServices;

namespace OpenBrutal.Platform;

public sealed partial class SdlVideo
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Create([MarshalAs(UnmanagedType.LPUTF8Str)] string title, int x, int y, int w, int h, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate uint Identify(nint handle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Renderer(nint window, int index, uint flags);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Texture(nint renderer, uint format, int access, int w, int h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Upload(nint texture, nint rect, nint pixels, int pitch);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Copy(nint renderer, nint texture, nint source, nint target);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int ReadPixels(nint renderer, nint rect, uint format, nint pixels, int pitch);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void PresentFrame(nint renderer);

    public Window CreateWindow(string title, int width, int height, bool hidden = false)
    {
        Check();
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (title.Contains('\0')) throw new ArgumentException("Embedded nul.", nameof(title));
        if (width is < 1 or > 4096 || height is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(width));
        windows.EnsureCapacity(windows.Count+1);
        var window = new Window(this, title, width, height, hidden);
        windows.Add(window);
        return window;
    }

    public sealed class Window : IDisposable
    {
        private readonly SdlVideo owner;
        private readonly nint window, renderer, texture;
        private bool closed;
        public uint Id { get; }
        public int Width { get; }
        public int Height { get; }

        internal Window(SdlVideo video, string title, int width, int height, bool hidden)
        {
            owner = video;
            Width = width;
            Height = height;
            const int centered = 0x2fff0000;
            try
            {
                window = owner.module.Invoke<Create,nint>("SDL_CreateWindow", f =>
                    f(title, centered, centered, width, height, hidden ? 8u : 0u));
                if (window == 0) throw owner.Error();
                Id = owner.module.Invoke<Identify,uint>("SDL_GetWindowID", f => f(window));
                if (Id == 0) throw owner.Error();
                renderer = owner.module.Invoke<Renderer,nint>("SDL_CreateRenderer", f => f(window, -1, 1));
                if (renderer == 0) throw owner.Error();
                texture = owner.module.Invoke<Texture,nint>("SDL_CreateTexture", f => f(renderer, Rgba, 1, width, height));
                if (texture == 0) throw owner.Error();
            }
            catch { Dispose(); throw; }
        }

        /// <summary>Upload an entire tightly packed RGBA8 frame. Alpha is not used for blending.</summary>
        public void Present(ReadOnlySpan<byte> rgba) => Draw(rgba, default);

        internal unsafe void Draw(ReadOnlySpan<byte> rgba, Span<byte> readback)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            owner.Check();
            int bytes = Width * Height * 4;
            if (rgba.Length != bytes || (!readback.IsEmpty && readback.Length != bytes))
                throw new ArgumentException("Expected full RGBA8 buffers.");
            fixed (byte* p = rgba)
            {
                nint pixels = (nint)p;
                if (owner.module.Invoke<Upload,int>("SDL_UpdateTexture", f => f(texture, 0, pixels, Width * 4)) != 0)
                    throw owner.Error();
            }
            if (owner.module.Invoke<Copy,int>("SDL_RenderCopy", f => f(renderer, texture, 0, 0)) != 0)
                throw owner.Error();
            if (!readback.IsEmpty)
            {
                // An explicit rectangle bounds native writes even if the window size changed.
                int* rect = stackalloc int[] { 0, 0, Width, Height };
                nint region = (nint)rect;
                fixed (byte* p = readback)
                {
                    nint destination = (nint)p;
                    if (owner.module.Invoke<ReadPixels,int>("SDL_RenderReadPixels", f =>
                        f(renderer, region, Rgba, destination, Width * 4)) != 0) throw owner.Error();
                }
            }
            owner.module.Invoke<PresentFrame,int>("SDL_RenderPresent", f => { f(renderer); return 0; });
        }

        public void Dispose()
        {
            if (closed) return;
            owner.Check();
            owner.Destroy("SDL_DestroyTexture", texture);
            owner.Destroy("SDL_DestroyRenderer", renderer);
            owner.Destroy("SDL_DestroyWindow", window);
            owner.windows.Remove(this);
            closed = true;
        }
    }
}
