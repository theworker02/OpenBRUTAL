namespace OpenBrutal.Vulkan;

public readonly record struct SurfaceExtent(uint Width, uint Height);
public readonly record struct SwapchainCapabilities(uint MinImages, uint MaxImages, SurfaceExtent Current,
    SurfaceExtent Min, SurfaceExtent Max, uint CompositeAlphaFlags);
public readonly record struct SwapchainChoice(uint ImageCount, SurfaceExtent Extent, uint CompositeAlpha);

/// <summary>Pure surface policy. FIFO presentation is guaranteed by Vulkan; prefer one extra image
/// beyond the minimum, respecting the surface maximum (zero means unbounded).</summary>
public static class SwapchainPolicy
{
    public static SwapchainChoice? Choose(SwapchainCapabilities caps, SurfaceExtent requested)
    {
        if (caps.MinImages == 0 || (caps.MaxImages != 0 && caps.MaxImages < caps.MinImages) ||
            caps.Min.Width > caps.Max.Width || caps.Min.Height > caps.Max.Height || (caps.CompositeAlphaFlags & 15u) == 0)
            throw new ArgumentException("Invalid surface capabilities.", nameof(caps));
        if (requested.Width == 0 || requested.Height == 0) return null;
        var extent = caps.Current.Width == uint.MaxValue
            ? new SurfaceExtent(Math.Clamp(requested.Width, caps.Min.Width, caps.Max.Width), Math.Clamp(requested.Height, caps.Min.Height, caps.Max.Height))
            : caps.Current;
        if (extent.Width == 0 || extent.Height == 0) return null;
        uint count = caps.MinImages == uint.MaxValue ? uint.MaxValue : caps.MinImages + 1;
        if (caps.MaxImages != 0) count = Math.Min(count, caps.MaxImages);
        uint alpha = caps.CompositeAlphaFlags & 15u;
        return new(count, extent, alpha & (0u - alpha));
    }
}
