using System.Runtime.InteropServices;
using OpenBrutal.Interop;

namespace OpenBrutal.Vulkan;

/// <summary>Optional GLFW 3 desktop window. Only one context may own GLFW at a time.
/// Construct, poll, query and dispose on the creating (normally main) thread.
/// GLFW is loaded at runtime; no native binary is redistributed.</summary>
public sealed unsafe class GlfwWindow : IDisposable
{
    private static int occupied;
    private readonly NativeModule module;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private nint window;
    private bool disposed;
    private GlfwWindow(NativeModule module, nint window) { this.module = module; this.window = window; }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Init();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Terminate();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Hint(int hint, int value);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Create(int width, int height, [MarshalAs(UnmanagedType.LPUTF8Str)] string title, nint monitor, nint share);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Destroy(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Poll();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int State(nint window);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int KeyState(nint window, int key);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Cursor(nint window, out double x, out double y);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SetSize(nint window, int width, int height);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Size(nint window, out int w, out int h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Extensions(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Surface(nint instance, nint window, nint allocator, out ulong surface);

    public static GlfwWindow? TryCreate(int width, int height, string title, out string? error, bool visible = true)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (Interlocked.CompareExchange(ref occupied, 1, 0) != 0)
            throw new InvalidOperationException("Only one GLFW context is supported.");
        NativeModule? module = null;
        bool initialized = false, success = false;
        nint native = 0;
        error = null;
        try
        {
            var name = OperatingSystem.IsWindows() ? "glfw3.dll" : "libglfw.so.3";
            if ((!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) || !NativeModule.TryLoad(name, out module) || module is null)
            { error = "GLFW 3 library unavailable."; return null; }
            // Validate all lifecycle, input and Vulkan exports before initializing GLFW.
            foreach (string export in new[] { "glfwInit", "glfwTerminate", "glfwWindowHint", "glfwCreateWindow",
                "glfwDestroyWindow", "glfwPollEvents", "glfwWindowShouldClose", "glfwGetKey", "glfwGetFramebufferSize",
                "glfwGetRequiredInstanceExtensions", "glfwCreateWindowSurface", "glfwSetWindowSize" })
                if (!module.HasExport(export)) { error = $"GLFW missing {export}."; return null; }
            initialized = module.Invoke<Init, int>("glfwInit", f => f()) != 0;
            if (!initialized) { error = "GLFW could not initialize a desktop display."; return null; }
            module.Invoke<Hint, int>("glfwWindowHint", f => { f(0x00022001, 0); f(0x00020004, visible ? 1 : 0); return 0; }); // GLFW_CLIENT_API=NO_API; GLFW_VISIBLE
            native = module.Invoke<Create, nint>("glfwCreateWindow", f => f(width, height, title, 0, 0));
            if (native == 0) { error = "GLFW window creation failed."; return null; }
            var result = new GlfwWindow(module, native);
            success = true;
            return result;
        }
        finally
        {
            if (!success)
            {
                if (native != 0) module!.Invoke<Destroy, int>("glfwDestroyWindow", f => { f(native); return 0; });
                if (initialized) module!.Invoke<Terminate, int>("glfwTerminate", f => { f(); return 0; });
                module?.Dispose();
                Volatile.Write(ref occupied, 0);
            }
        }
    }

    public void PollEvents() { CheckThread(); module.Invoke<Poll, int>("glfwPollEvents", f => { f(); return 0; }); }
    public bool ShouldClose { get { CheckThread(); return module.Invoke<State, int>("glfwWindowShouldClose", f => f(window)) != 0; } }
    /// <summary>GLFW key code (e.g. 256 for Escape); polling reflects current key state.</summary>
    public bool IsKeyDown(int key) { CheckThread(); return module.Invoke<KeyState, int>("glfwGetKey", f => f(window, key)) == 1; }
    /// <summary>Logical coordinates relative to the upper left of the content area.</summary>
    public (double X, double Y) CursorPosition
    {
        get
        {
            CheckThread();
            return module.Invoke<Cursor, (double, double)>("glfwGetCursorPos", f =>
            {
                f(window, out double x, out double y);
                return (x, y);
            });
        }
    }

    public bool IsMouseButtonDown(int button)
    {
        CheckThread();
        if ((uint)button > 7) throw new ArgumentOutOfRangeException(nameof(button));
        return module.Invoke<KeyState, int>("glfwGetMouseButton", f => f(window, button)) == 1;
    }
    /// <summary>Request a logical window size; framebuffer pixels can differ on high-DPI displays.
    /// Poll events, then query FramebufferSize for the actual render extent.</summary>
    public void Resize(int width, int height)
    {
        CheckThread();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        module.Invoke<SetSize,int>("glfwSetWindowSize", f=>{f(window,width,height);return 0;});
    }
    public (int Width, int Height) FramebufferSize
    { get { CheckThread(); return module.Invoke<Size, (int,int)>("glfwGetFramebufferSize", f => { f(window, out int w, out int h); return (w,h); }); } }
    internal (nint Names, uint Count) RequiredExtensions()
    { CheckThread(); return module.Invoke<Extensions, (nint,uint)>("glfwGetRequiredInstanceExtensions", f => { nint names = f(out uint count); return (names,count); }); }
    internal ulong CreateSurface(nint instance)
    {
        CheckThread();
        return module.Invoke<Surface, ulong>("glfwCreateWindowSurface", f =>
        {
            int result = f(instance, window, 0, out ulong surface);
            if (result != 0) throw new InvalidOperationException($"glfwCreateWindowSurface returned VkResult {result}.");
            return surface;
        });
    }
    private void CheckThread()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (Environment.CurrentManagedThreadId != thread) throw new InvalidOperationException("GLFW operations must run on the creating thread.");
    }
    public void Dispose()
    {
        if (disposed) return;
        CheckThread();
        disposed = true;
        try { module.Invoke<Destroy, int>("glfwDestroyWindow", f => { f(window); return 0; }); }
        finally
        {
            try { module.Invoke<Terminate, int>("glfwTerminate", f => { f(); return 0; }); }
            finally { window = 0; module.Dispose(); Volatile.Write(ref occupied, 0); }
        }
    }
}
