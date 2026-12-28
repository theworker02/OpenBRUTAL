using System.Runtime.InteropServices;
using OpenBrutal.Interop;

namespace OpenBrutal.Vulkan;

public readonly record struct VulkanVersion(uint Major, uint Minor, uint Patch)
{
    public static VulkanVersion Decode(uint value) => new((value >> 22) & 0x7f, (value >> 12) & 0x3ff, value & 0xfff);
    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}

public sealed record VulkanProbeResult(bool LoaderAvailable, VulkanVersion? ApiVersion, uint? PhysicalDeviceCount, string? Error);

/// <summary>Minimal Vulkan 1.0 ABI smoke test; no surfaces, logical devices or rendering yet.</summary>
public static unsafe class VulkanProbe
{
    [StructLayout(LayoutKind.Sequential)]
    private struct InstanceCreateInfo
    {
        public int SType;
        public nint Next;
        public uint Flags;
        public nint ApplicationInfo;
        public uint EnabledLayerCount;
        public nint EnabledLayers;
        public uint EnabledExtensionCount;
        public nint EnabledExtensions;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EnumerateVersion(uint* version);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int CreateInstance(InstanceCreateInfo* createInfo, nint allocator, nint* instance);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void DestroyInstance(nint instance, nint allocator);
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int EnumerateDevices(nint instance, uint* count, nint devices);

    public static VulkanProbeResult Probe()
    {
        string name = OperatingSystem.IsWindows() ? "vulkan-1.dll" : "libvulkan.so.1";
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            return new(false, null, null, "Unsupported platform.");
        if (!NativeModule.TryLoad(name, out NativeModule? candidate) || candidate is null)
            return new(false, null, null, "Vulkan loader not found.");
        using NativeModule module = candidate;
        VulkanVersion version = new(1, 0, 0);
        try
        {
            if (module.HasExport("vkEnumerateInstanceVersion"))
            {
                var raw = module.Invoke<EnumerateVersion, uint>("vkEnumerateInstanceVersion", fn =>
                {
                    uint v = 0;
                    Check(fn(&v), "vkEnumerateInstanceVersion");
                    return v;
                });
                version = VulkanVersion.Decode(raw);
            }
            // Resolve destroy first, so no instance can be created if cleanup is unavailable.
            uint count = module.Invoke<DestroyInstance, uint>("vkDestroyInstance", destroy =>
            {
                nint instance = module.Invoke<CreateInstance, nint>("vkCreateInstance", create =>
                {
                    InstanceCreateInfo info = new() { SType = 1 };
                    nint handle = 0;
                    Check(create(&info, 0, &handle), "vkCreateInstance");
                    return handle;
                });
                try
                {
                    return module.Invoke<EnumerateDevices, uint>("vkEnumeratePhysicalDevices", enumerate =>
                    {
                        uint devices = 0;
                        Check(enumerate(instance, &devices, 0), "vkEnumeratePhysicalDevices");
                        return devices;
                    });
                }
                finally { destroy(instance, 0); }
            });
            return new(true, version, count, null);
        }
        catch (Exception ex) when (ex is EntryPointNotFoundException or InvalidOperationException)
        {
            return new(true, version, null, ex.Message);
        }
    }

    private static void Check(int result, string operation)
    {
        if (result != 0) throw new InvalidOperationException($"{operation} returned VkResult {result}.");
    }
}
