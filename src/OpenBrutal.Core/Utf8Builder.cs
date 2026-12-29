using System.Text;

namespace OpenBrutal.Core;

/// <summary>Builds UTF-8 text in a caller-owned buffer, reserving one byte for a terminal nul.</summary>
public ref struct Utf8Builder
{
    private readonly Span<byte> _storage;
    private static readonly UTF8Encoding Strict = new(false, true);
    public int Length { get; private set; }
    public readonly ReadOnlySpan<byte> Bytes => _storage[..Length];
    public readonly ReadOnlySpan<byte> Terminated => _storage[..(Length + 1)];

    public Utf8Builder(Span<byte> storage)
    {
        if (storage.IsEmpty) throw new ArgumentException("Terminator requires one byte.", nameof(storage));
        _storage = storage;
        Clear();
    }

    public void Clear()
    {
        Length = 0;
        _storage[0] = 0;
    }

    public bool TryAppend(ReadOnlySpan<char> text)
    {
        if (text.Contains('\0')) throw new ArgumentException("Embedded nul.", nameof(text));
        if (Strict.GetByteCount(text) >= _storage.Length - Length) return false;
        Length += Strict.GetBytes(text, _storage[Length..]);
        _storage[Length] = 0;
        return true;
    }

    public bool TryAppend(int value)
    {
        Span<byte> digits = stackalloc byte[11];
        if (!System.Buffers.Text.Utf8Formatter.TryFormat(value, digits, out int size) ||
            size >= _storage.Length - Length) return false;
        digits[..size].CopyTo(_storage[Length..]);
        Length += size;
        _storage[Length] = 0;
        return true;
    }
}
