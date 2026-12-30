using System.Runtime.InteropServices.Marshalling;

namespace Brutal.Interop;

/// <summary>NUL-terminated UTF-8 inputs and borrowed native return pointers.</summary>
[CustomMarshaller(typeof(string),MarshalMode.ManagedToUnmanagedIn,typeof(ManagedToUnmanagedIn))]
[CustomMarshaller(typeof(string),MarshalMode.ManagedToUnmanagedOut,typeof(ManagedToUnmanagedOut))]
public static unsafe class InteropStringMarshaller
{
    public ref struct ManagedToUnmanagedIn
    {
        private Utf8StringMarshaller.ManagedToUnmanagedIn storage;
        public static int BufferSize => Utf8StringMarshaller.ManagedToUnmanagedIn.BufferSize;

        public void FromManaged(string? managed,Span<byte> buffer)
        {
            if (managed?.Contains('\0')==true)
                throw new ArgumentException("Embedded NUL in native string.",nameof(managed));
            storage.FromManaged(managed,buffer);
        }

        public byte* ToUnmanaged() => storage.ToUnmanaged();
        public void Free()
        {
            storage.Free();
            storage=default;
        }
    }

    public static class ManagedToUnmanagedOut
    {
        public static string ConvertToManaged(byte* unmanaged) =>
            Utf8StringMarshaller.ConvertToManaged(unmanaged) ?? string.Empty;
    }
}

[CustomMarshaller(typeof(string),MarshalMode.ManagedToUnmanagedIn,typeof(InteropStringMarshaller.ManagedToUnmanagedIn))]
[CustomMarshaller(typeof(string),MarshalMode.ManagedToUnmanagedOut,typeof(ManagedToUnmanagedOut))]
public static unsafe class InteropNullableStringMarshaller
{
    public static class ManagedToUnmanagedOut
    {
        public static string? ConvertToManaged(byte* unmanaged) => Utf8StringMarshaller.ConvertToManaged(unmanaged);
    }
}
