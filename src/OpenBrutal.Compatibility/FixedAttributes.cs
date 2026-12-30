namespace Brutal.Attributes;

[AttributeUsage(AttributeTargets.ReturnValue | AttributeTargets.Parameter | AttributeTargets.Field |
    AttributeTargets.Property | AttributeTargets.Interface | AttributeTargets.Class | AttributeTargets.Struct)]
public sealed class FixedAttribute : Attribute { }

[AttributeUsage(AttributeTargets.ReturnValue | AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class FixedWhenAttribute : Attribute
{
    public FixedWhenAttribute(string typeName) => TypeName = typeName;
    public FixedWhenAttribute(Type type) => Type = type;
    public string? TypeName { get; }
    public Type? Type { get; }
}
