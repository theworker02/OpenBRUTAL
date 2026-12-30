using Brutal.Numerics;
using Window=OpenBrutal.Vulkan.GlfwWindow;

namespace Brutal.GlfwApi;

public enum GlfwMonitor { Null }
public enum GlfwKey { Unknown=-1, Space=32, Escape=256, Enter=257, Right=262, Left=263, Down=264, Up=265 }
public enum GlfwWindowHint { ClientApi=0x00022001 }

public sealed class GlfwWindow : IDisposable
{
    public sealed class CreateInfo
    {
        public required string Title { get; init; }
        public required int2 Size { get; init; }
        public GlfwMonitor Monitor { get; init; }
        public GlfwWindow? Share { get; init; }
        public bool Visible { get; init; }=true;
    }

    public Window Native { get; }
    public event Action<GlfwWindow,GlfwKey,int,int,int>? OnKey;
    public bool ShouldClose { get => Native.ShouldClose; set => Native.ShouldClose=value; }

    internal GlfwWindow(Window native)
    {
        Native=native;
        native.KeyChanged+=(key,scan,action,mods)=>OnKey?.Invoke(this,(GlfwKey)key,scan,action,mods);
    }
    public void Dispose()
    {
        Native.Dispose();
        Glfw.Forget(this);
    }
}

/// <summary>Single-window no-client-API desktop subset. Invoke on the main thread.</summary>
public static class Glfw
{
    private static Window.Context? context;
    private static GlfwWindow? current;
    private static int owner;
    private static string? error;

    private static Window.Context Active()
    {
        if (context==null || owner!=Environment.CurrentManagedThreadId)
            throw new InvalidOperationException("Initialize GLFW on the calling thread first.");
        return context;
    }

    public static bool Init()
    {
        if (context!=null) { Active(); return true; }
        context=Window.TryInitialize(out error);
        owner=Environment.CurrentManagedThreadId;
        return context!=null;
    }

    public static int GetError(out string? message)
    {
        message=error;
        error=null;
        return message==null ? 0 : -1;
    }

    public static void WindowHint(GlfwWindowHint hint,int value)
    {
        Active();
        if (hint!=GlfwWindowHint.ClientApi || value!=0)
            throw new NotSupportedException("Only the no-client-API mode is supported.");
    }

    public static GlfwWindow CreateWindow(GlfwWindow.CreateInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        if (info.Monitor!=GlfwMonitor.Null || info.Share!=null)
            throw new NotSupportedException("Expected an unshared, windowed surface.");
        var window=Active().TryOpen(info.Size.X,info.Size.Y,info.Title,out error,info.Visible);
        if (window==null) throw new InvalidOperationException(error);
        return current=new GlfwWindow(window);
    }

    internal static void Forget(GlfwWindow window)
    {
        if (current==window) current=null;
    }

    public static void PollEvents()
    {
        Active();
        current?.Native.PollEvents();
    }

    public static void Terminate()
    {
        if (context==null) return;
        Active().Dispose();
        current=null;
        context=null;
    }
}
