namespace Brutal.SdlApi;

/// <summary>SDL 3.2+ video subset. Initialize, draw, poll and release on the main thread.</summary>
public static unsafe partial class Sdl
{
    private static readonly HashSet<SdlWindow> Windows=[];
    private static readonly Dictionary<SdlRenderer,SdlWindow> Renderers=[];
    private static int owner;
    private static long nextLease;

    private static void CheckThread()
    {
        if (Volatile.Read(ref owner)!=Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Initialize SDL video on the calling thread first.");
    }

    private static SdlRenderer Live(SdlRenderer renderer)
    {
        CheckThread();
        ObjectDisposedException.ThrowIf(!Renderers.ContainsKey(renderer),typeof(SdlRenderer));
        return renderer;
    }

    public static class Init
    {
        public static bool Initialize(SdlInitFlags flags)
        {
            if (flags!=SdlInitFlags.Video) throw new NotSupportedException("Only SDL3 video is supported.");
            if (Interlocked.CompareExchange(ref owner,Environment.CurrentManagedThreadId,0)!=0)
                throw new InvalidOperationException("SDL3 is already active.");
            try
            {
                if (Native.Init(flags)!=0) return true;
                string message=Native.GetError();
                Native.Quit();
                throw new SdlException(message);
            }
            catch { Volatile.Write(ref owner,0); throw; }
        }

        public static void Quit()
        {
            if (Volatile.Read(ref owner)==0) return;
            CheckThread();
            foreach (var window in Windows.ToArray()) window.Dispose();
            Native.Quit();
            Volatile.Write(ref owner,0);
        }
    }

    public static class Video
    {
        public static SdlWindow CreateWindow(string title,int w,int h,SdlWindowFlags flags)
        {
            CheckThread();
            ArgumentNullException.ThrowIfNull(title);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(w);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(h);
            if ((flags & ~(SdlWindowFlags.Hidden|SdlWindowFlags.Resizable))!=0)
                throw new NotSupportedException("Unsupported window flags.");
            var window=Native.CreateWindow(title,w,h,flags);
            if (window.IsNull()) throw new SdlException(Native.GetError());
            window=window with { Lease=++nextLease };
            Windows.Add(window);
            return window;
        }

        internal static SdlWindow LiveWindow(SdlWindow window)
        {
            CheckThread();
            ObjectDisposedException.ThrowIf(!Windows.Contains(window),typeof(SdlWindow));
            return window;
        }

        public static bool GetWindowSize(SdlWindow window,out int w,out int h) =>
            Native.GetWindowSize(LiveWindow(window),out w,out h)!=0;
        public static string? GetWindowTitle(SdlWindow window) => Native.GetWindowTitle(LiveWindow(window));
        public static bool SetWindowTitle(SdlWindow window,string title)
        {
            ArgumentNullException.ThrowIfNull(title);
            return Native.SetWindowTitle(LiveWindow(window),title)!=0;
        }

        public static void DestroyWindow(SdlWindow window)
        {
            if (window.IsNull() || Volatile.Read(ref owner)==0) return;
            CheckThread();
            if (!Windows.Remove(window)) return;
            foreach (var renderer in Renderers.Where(pair=>pair.Value==window).Select(pair=>pair.Key).ToArray())
                renderer.Dispose();
            Native.DestroyWindow(window);
        }
    }

    public static class Render
    {
        public static SdlRenderer CreateRenderer(SdlWindow window,string? name)
        {
            var renderer=Native.CreateRenderer(Video.LiveWindow(window),name);
            if (renderer.IsNull()) throw new SdlException(Native.GetError());
            renderer=renderer with { Lease=++nextLease };
            Renderers.Add(renderer,window);
            return renderer;
        }

        public static void DestroyRenderer(SdlRenderer renderer)
        {
            if (renderer.IsNull() || Volatile.Read(ref owner)==0) return;
            CheckThread();
            if (Renderers.Remove(renderer)) Native.DestroyRenderer(renderer);
        }

        public static bool SetRenderVSync(SdlRenderer renderer,int vsync) => Native.SetRenderVSync(Live(renderer),vsync)!=0;
        public static bool SetRenderDrawColor(SdlRenderer renderer,byte r,byte g,byte b,byte a) =>
            Native.SetRenderDrawColor(Live(renderer),r,g,b,a)!=0;
        public static bool RenderClear(SdlRenderer renderer) => Native.RenderClear(Live(renderer))!=0;
        public static bool RenderFillRect(SdlRenderer renderer,SdlFRect* rect) => Native.RenderFillRect(Live(renderer),rect)!=0;
        public static bool RenderDebugText(SdlRenderer renderer,float x,float y,string str) =>
            Native.RenderDebugText(Live(renderer),x,y,str ?? throw new ArgumentNullException(nameof(str)))!=0;
        public static bool RenderPresent(SdlRenderer renderer) => Native.RenderPresent(Live(renderer))!=0;

        /// <summary>Diagnostic readback before presentation. Copies the entire target.</summary>
        public static (byte R,byte G,byte B,byte A) ReadPixel(SdlRenderer renderer,int x,int y)
        {
            var surface=Native.RenderReadPixels(Live(renderer),0);
            if (surface==null) throw new SdlException(Native.GetError());
            try
            {
                if (PInvoke.ReadSurfacePixel(surface,x,y,out var r,out var g,out var b,out var a)==0)
                    throw new SdlException(Native.GetError());
                return (r,g,b,a);
            }
            finally { PInvoke.DestroySurface(surface); }
        }
    }

    public static class Events
    {
        public static bool PollEvent(SdlEvent* value) { CheckThread(); return Native.PollEvent(value)!=0; }
        public static bool PollEvent(out SdlEvent value)
        {
            SdlEvent next=default;
            bool received=PollEvent(&next);
            value=next;
            return received;
        }

        public static bool PushEvent(SdlEvent* value)
        {
            CheckThread();
            if (value==null || value->type is not (SdlEventType.Quit or SdlEventType.KeyDown or SdlEventType.KeyUp))
                throw new ArgumentException("Expected a keyboard or quit event.");
            return Native.PushEvent(value)!=0;
        }
    }
}
