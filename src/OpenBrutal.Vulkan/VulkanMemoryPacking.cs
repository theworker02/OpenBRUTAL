namespace OpenBrutal.Vulkan;

public readonly record struct MemoryBindingRequirement(ulong Size,ulong Alignment,uint MemoryTypeBits);
public sealed record MemoryBindingPlan(ulong TotalBytes,uint CommonMemoryTypeBits,IReadOnlyList<ulong> Offsets);

/// <summary>Deterministic packing for compatible, non-aliasing Vulkan resource bindings.
/// Caller groups resources with compatible granularity classes (e.g. optimal tiled images only),
/// and handles dedicated-allocation requirements separately. No allocator manages in-flight lifetimes here.</summary>
public static class VulkanMemoryPacking
{
    public static MemoryBindingPlan Plan(ReadOnlySpan<MemoryBindingRequirement> requirements)
    {
        if(requirements.IsEmpty)throw new ArgumentException("Expected at least one binding.",nameof(requirements));
        ulong[] offsets=new ulong[requirements.Length];ulong total=0;uint allowed=uint.MaxValue;
        for(int i=0;i<requirements.Length;i++)
        {
            var r=requirements[i];
            if(r.Size==0||r.Alignment==0||(r.Alignment&(r.Alignment-1))!=0||r.MemoryTypeBits==0)throw new ArgumentException("Invalid Vulkan memory requirements.");
            total=checked(total+r.Alignment-1)&~(r.Alignment-1);offsets[i]=total;total=checked(total+r.Size);allowed&=r.MemoryTypeBits;
        }
        return new(total,allowed,Array.AsReadOnly(offsets));
    }
}
