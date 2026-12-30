using System.Runtime.InteropServices.Marshalling;

namespace Brutal
{
    public interface INullable
    {
        bool IsNull();
    }

    public static class NullableExtensions
    {
        public static bool IsNotNull<T>(this T value) where T:INullable => !value.IsNull();
    }
}

namespace Brutal.Interop
{
    [AttributeUsage(AttributeTargets.Struct)]
    public sealed class InteropHandleAttribute : Attribute { }

    /// <summary>Typed representation of an unmanaged token. Ownership belongs to the binding.</summary>
    public interface IInteropHandle<THandle,out TSelf> : INullable
        where THandle:unmanaged
        where TSelf:struct,IInteropHandle<THandle,TSelf>
    {
        THandle Pointer { get; init; }
    }

    [CustomMarshaller(typeof(CustomMarshallerAttribute.GenericPlaceholder),MarshalMode.Default,
        typeof(InteropHandleMarshaller<,>))]
    public static class InteropHandleMarshaller<T,THandle>
        where T:struct,IInteropHandle<THandle,T>
        where THandle:unmanaged
    {
        public static THandle ConvertToUnmanaged(T managed) => managed.Pointer;
        public static T ConvertToManaged(THandle unmanaged) => new T { Pointer=unmanaged };
    }
}
