namespace OpenBrutal.Core;

public enum LogLevel { Trace, Information, Warning, Error }

public readonly record struct LogEvent(DateTimeOffset Timestamp, LogLevel Level, string Category,
    string Message, Exception? Exception);

/// <summary>Synchronous filtered events. The host owns the sink and its thread safety.</summary>
public sealed class EventLog
{
    private readonly Action<LogEvent> _sink;
    private readonly LogLevel _minimum;
    private readonly TimeProvider _clock;

    public EventLog(Action<LogEvent> sink, LogLevel minimum = LogLevel.Information, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(sink);
        _sink = sink;
        _minimum = minimum;
        _clock = clock ?? TimeProvider.System;
    }

    public void Write(LogLevel level, string category, string message, Exception? exception = null)
    {
        if (level < _minimum) return;
        ArgumentException.ThrowIfNullOrWhiteSpace(category);
        ArgumentNullException.ThrowIfNull(message);
        _sink(new LogEvent(_clock.GetUtcNow(), level, category, message, exception));
    }
}
