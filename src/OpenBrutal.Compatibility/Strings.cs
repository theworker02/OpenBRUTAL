using System.Buffers;
using System.Text;

namespace Brutal.Strings;

public sealed class String8
{
    private readonly byte[] bytes;
    public String8(string text) => bytes=Unicode.Utf8.GetBytes(text);
    public int Length => bytes.Length;
    public ReadOnlySpan<byte> AsSpan() => bytes;
    public bool StartsWith(ReadOnlySpan<byte> prefix) => AsSpan().StartsWith(prefix);
    public string ToString16() => Unicode.Utf8.GetString(bytes);
    public override string ToString() => ToString16();
}

public static class Unicode
{
    internal static readonly UTF8Encoding Utf8=new(false,true);
    public static int GetRuneCount(ReadOnlySpan<byte> bytes)
    {
        int count=0;
        while (!bytes.IsEmpty)
        {
            if (Rune.DecodeFromUtf8(bytes,out _,out int used)!=OperationStatus.Done)
                throw new DecoderFallbackException("Invalid UTF-8.");
            bytes=bytes[used..];
            count++;
        }
        return count;
    }
}

/// <summary>Growable UTF-8 builder. Only the byte specialization is supported.</summary>
public sealed class StringBuilder<T> where T:unmanaged
{
    private readonly ArrayBufferWriter<byte> buffer=new();
    public StringBuilder()
    {
        if (typeof(T)!=typeof(byte)) throw new NotSupportedException("Expected a byte builder.");
    }
    public ReadOnlySpan<byte> WrittenSpan => buffer.WrittenSpan;
    public void Append(string text)
    {
        int size=Unicode.Utf8.GetByteCount(text);
        buffer.Advance(Unicode.Utf8.GetBytes(text,buffer.GetSpan(size)));
    }
    public void Append(ReadOnlySpan<byte> text) => buffer.Write(text);
    public void AppendLine() => Append(Environment.NewLine);
    public void Clear() => buffer.Clear();
    public override string ToString() => Unicode.Utf8.GetString(WrittenSpan);
}
