using System.Text;

namespace OpenBrutal.Core;

/// <summary>Strict UTF-8 conversion for caller-owned, nul-terminated native strings.</summary>
public static class Utf8Z
{
    private static readonly UTF8Encoding Strict = new(false, true);

    /// <summary>Returns the bytes written including the terminator. Failure leaves destination unchanged.</summary>
    public static int Write(ReadOnlySpan<char> text, Span<byte> destination)
    {
        if (text.Contains('\0')) throw new ArgumentException("Embedded nul.", nameof(text));
        int size = checked(Strict.GetByteCount(text) + 1);
        if (destination.Length < size) throw new ArgumentException("Buffer too small.", nameof(destination));
        Strict.GetBytes(text, destination);
        destination[size - 1] = 0;
        return size;
    }

    public static string Read(ReadOnlySpan<byte> source)
    {
        int end = source.IndexOf((byte)0);
        if (end < 0) throw new FormatException("Missing nul terminator.");
        return Strict.GetString(source[..end]);
    }
}
