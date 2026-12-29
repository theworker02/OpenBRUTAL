using System.Numerics;

namespace OpenBrutal.Graphics;

public readonly record struct UiRect(int X, int Y, int Width, int Height)
{
    internal bool Contains(Vector2 point) => point.X >= X && point.Y >= Y &&
        point.X < (long)X + Width && point.Y < (long)Y + Height;
}

/// <summary>Immediate-mode controls targeting a caller-owned RGBA8 surface. Use stable positive IDs.</summary>
public sealed class Overlay
{
    private readonly HashSet<int> _seen = [];
    private readonly List<(UiRect Rectangle, uint Color)> _fills = [];
    private int _capture;
    private Vector2 _cursor;
    private bool _down, _pressed, _started;
    private const uint Track = 0x283447FF, Accent = 0xFF4100FF, Hover = 0xFF835CFF;

    public void Begin(Vector2 cursor, bool down)
    {
        if (_started) throw new InvalidOperationException("Draw the previous frame first.");
        if (!float.IsFinite(cursor.X) || !float.IsFinite(cursor.Y)) throw new ArgumentException("Invalid pointer.");
        _started = true;
        _seen.Clear();
        _fills.Clear();
        _cursor = cursor;
        _pressed = down && !_down;
        _down = down;
    }

    private bool Register(int id, UiRect rect)
    {
        if (!_started) throw new InvalidOperationException("Call Begin before submitting controls.");
        if (rect.Width <= 0 || rect.Height <= 0) throw new ArgumentOutOfRangeException(nameof(rect));
        if (id <= 0 || !_seen.Add(id)) throw new ArgumentException("Expected unique positive control ID.", nameof(id));
        bool over = rect.Contains(_cursor);
        if (over && _pressed && _capture == 0) _capture = id;
        return over;
    }

    public bool Button(int id, UiRect rect)
    {
        bool over = Register(id, rect);
        _fills.Add((rect, _capture == id ? Accent : over ? Hover : Track));
        return _capture == id && !_down && over;
    }

    public float Slider(int id, UiRect rect, float value)
    {
        if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        Register(id, rect);
        if (_capture == id) value = (_cursor.X - rect.X) / Math.Max(1, rect.Width - 1);
        value = Math.Clamp(value, 0, 1);
        _fills.Add((rect, Track));
        _fills.Add((rect with { Width = (int)Math.Round((double)rect.Width * value) }, Accent));
        return value;
    }

    /// <summary>Draw clipped solid rectangles and end the frame. Uncovered pixels stay unchanged.</summary>
    public void Draw(Span<byte> rgba, int width, int height)
    {
        if (!_started) throw new InvalidOperationException("No active frame.");
        if (width <= 0 || height <= 0 || (long)width * height > rgba.Length / 4)
            throw new ArgumentException("Invalid RGBA surface.");
        foreach (var (rect, color) in _fills)
        {
            long endX = Math.Min(width, (long)rect.X + rect.Width);
            long endY = Math.Min(height, (long)rect.Y + rect.Height);
            for (int y = Math.Max(0, rect.Y); y < endY; y++)
                for (int x = Math.Max(0, rect.X); x < endX; x++)
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(rgba[((y * width + x) * 4)..], color);
        }
        if (!_down || !_seen.Contains(_capture)) _capture = 0;
        _started = false;
    }
}
