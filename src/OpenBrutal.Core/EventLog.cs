using System.Text.Json;

namespace OpenBrutal.Core;

public enum LogLevel { Trace, Information, Warning, Error }

public readonly record struct LogEvent(DateTimeOffset Timestamp, LogLevel Level, string Category,
    string Message, Exception? Exception);

/// <summary>Synchronous filtered events. The host owns the sink and its thread safety.</summary>
public sealed class EventLog
{
    /// <summary>Write one UTF-8 JSON object per line. The caller owns and closes the stream.</summary>
    public static EventLog JsonLines(Stream output, LogLevel minimum = LogLevel.Information, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite) throw new ArgumentException("Expected a writable stream.", nameof(output));
        var gate = new object();
        return new EventLog(entry =>
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                timestamp = entry.Timestamp,
                level = entry.Level.ToString(),
                category = entry.Category,
                message = entry.Message,
                exceptionType = entry.Exception?.GetType().FullName
            });
            lock (gate)
            {
                output.Write(bytes);
                output.WriteByte((byte)'\n');
                output.Flush();
            }
        }, minimum, clock);
    }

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
