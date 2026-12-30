using System.Runtime.CompilerServices;

namespace Brutal;

public static class Platform
{
    public static string CurrentFamily => OperatingSystem.IsWindows() ? "Windows" :
        OperatingSystem.IsLinux() ? "Linux" : OperatingSystem.IsMacOS() ? "MacOS" : "Unknown";
}

public readonly record struct ElementCount
{
    public int Value { get; }
    public ElementCount(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        Value=value;
    }
    public static explicit operator int(ElementCount count) => count.Value;
    public override string ToString() => Value.ToString();
}

public readonly record struct ByteSize(nuint Value)
{
    public static ByteSize Of<T>(int count=1) where T:unmanaged =>
        new ByteSize((nuint)Unsafe.SizeOf<T>()) * new ElementCount(count);
    public static ByteSize Of<T>(Span<T> values) where T:unmanaged => Of<T>(values.Length);
    public static ByteSize Of<T>(ReadOnlySpan<T> values) where T:unmanaged => Of<T>(values.Length);
    public static ByteSize operator *(ByteSize stride, ElementCount count) =>
        new(checked(stride.Value*(nuint)count.Value));
    public override string ToString() => $"{Value} B";
}
