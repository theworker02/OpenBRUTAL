using System.Buffers;
using System.Buffers.Text;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Brutal.Extensions;

namespace Brutal.Extensions
{
    public static class BoolExtensions
    {
        public static bool TryFormat(this bool value, Span<byte> destination, out int bytesWritten,
            ReadOnlySpan<char> format = default) =>
            Utf8Formatter.TryFormat(value, destination, out bytesWritten, StandardFormat.Parse(format));

        public static bool TryFormat(this bool value, Span<char> destination, out int charsWritten,
            ReadOnlySpan<char> format = default) =>
            TryFormat(value, destination, out charsWritten, StandardFormat.Parse(format));

        public static bool TryFormat(this bool value, Span<char> destination, out int charsWritten,
            StandardFormat format = default)
        {
            Span<byte> buffer = stackalloc byte[5];
            Utf8Formatter.TryFormat(value, buffer, out int length, format);
            charsWritten = 0;
            if (destination.Length < length) return false;
            for (int i = 0; i < length; ++i) destination[i] = (char)buffer[i];
            charsWritten = length;
            return true;
        }
    }
}

namespace Brutal
{
    [CustomMarshaller(typeof(Bool8), MarshalMode.Default, typeof(Bool8Marshaller))]
    public static class Bool8Marshaller
    {
        public static byte ConvertToUnmanaged(Bool8 value) => (byte)(value ? 1 : 0);
        public static Bool8 ConvertToManaged(byte value) => value != 0;
    }

    [NativeMarshalling(typeof(Bool8Marshaller))]
    [StructLayout(LayoutKind.Sequential)]
    public struct Bool8(bool value) : IUtf8SpanFormattable, ISpanFormattable
    {
        private readonly byte token = (byte)(value ? 1 : 0);

        public static implicit operator bool(Bool8 value) => value.token != 0;
        public static implicit operator Bool8(bool value) => new(value);
        public override readonly string ToString() => ((bool)this).ToString();
        public readonly string ToString(string? format, IFormatProvider? formatProvider) => ToString();

        public readonly bool TryFormat(Span<char> destination, out int charsWritten,
            ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
            ((bool)this).TryFormat(destination, out charsWritten);

        public readonly bool TryFormat(Span<byte> destination, out int bytesWritten,
            ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
            BoolExtensions.TryFormat(this, destination, out bytesWritten, format);
    }

    [CustomMarshaller(typeof(Bool32), MarshalMode.Default, typeof(Bool32Marshaller))]
    public static class Bool32Marshaller
    {
        public static uint ConvertToUnmanaged(Bool32 value) => (uint)(value ? 1 : 0);
        public static Bool32 ConvertToManaged(uint value) => value != 0;
    }

    [NativeMarshalling(typeof(Bool32Marshaller))]
    [StructLayout(LayoutKind.Sequential)]
    public struct Bool32(bool value) : IUtf8SpanFormattable, ISpanFormattable
    {
        private readonly uint token = (uint)(value ? 1 : 0);

        public static implicit operator bool(Bool32 value) => value.token != 0;
        public static implicit operator Bool32(bool value) => new(value);
        public override readonly string ToString() => ((bool)this).ToString();
        public readonly string ToString(string? format, IFormatProvider? formatProvider) => ToString();

        public readonly bool TryFormat(Span<char> destination, out int charsWritten,
            ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
            ((bool)this).TryFormat(destination, out charsWritten);

        public readonly bool TryFormat(Span<byte> destination, out int bytesWritten,
            ReadOnlySpan<char> format = default, IFormatProvider? provider = null) =>
            BoolExtensions.TryFormat(this, destination, out bytesWritten, format);
    }
}
