using Microsoft.Extensions.Logging;

namespace Brutal.Logging;

public static class LogSystem
{
    private static readonly object Gate=new();
    private static ILoggerFactory? factory;

    public static void Initialize(Action<ILoggingBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var next=LoggerFactory.Create(configure);
        ILoggerFactory? previous;
        lock (Gate) { previous=factory; factory=next; }
        previous?.Dispose();
    }

    public static void Shutdown()
    {
        ILoggerFactory? previous;
        lock (Gate) { previous=factory; factory=null; }
        previous?.Dispose();
    }

    internal static void Write(string name,LogLevel level,string message)
    {
        lock (Gate)
        {
            if (factory==null) throw new InvalidOperationException("Call LogSystem.Initialize first.");
            factory.CreateLogger(name).Log(level,"{Message}",message);
        }
    }
}

public sealed class LogCategory
{
    private readonly string name;
    private LogCategory(string name) => this.name=name;
    public static LogCategory Make(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new(name);
    }
    public void Debug(string message) => LogSystem.Write(name,LogLevel.Debug,message);
    public void Info(string message) => LogSystem.Write(name,LogLevel.Information,message);
    public void Warning(string message) => LogSystem.Write(name,LogLevel.Warning,message);
    public void Error(string message) => LogSystem.Write(name,LogLevel.Error,message);
}

public static class DefaultCategory
{
    public static LogCategory Log { get; }=LogCategory.Make("Log");
}
