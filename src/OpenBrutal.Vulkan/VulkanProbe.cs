namespace OpenBrutal.Vulkan;

public readonly record struct VulkanVersion(uint Major, uint Minor, uint Patch)
{
    public static VulkanVersion Decode(uint value) => new((value >> 22) & 0x7f, (value >> 12) & 0x3ff, value & 0xfff);
    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}

public sealed record VulkanProbeResult(bool LoaderAvailable, VulkanVersion? ApiVersion, uint? PhysicalDeviceCount, string? Error);

/// <summary>Compatibility façade over the generated-ABI Vulkan discovery runtime.</summary>
public static class VulkanProbe
{
    public static VulkanProbeResult Probe()
    {
        var inspection = VulkanRuntime.Inspect();
        return new(inspection.LoaderAvailable, inspection.ApiVersion,
            inspection.Error is null ? (uint)inspection.Devices.Count : null, inspection.Error);
    }
}
