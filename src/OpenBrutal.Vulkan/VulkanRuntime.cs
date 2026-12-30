using System.Runtime.InteropServices;
using System.Text;
using OpenBrutal.Interop;
using OpenBrutal.Vulkan.Generated;
using static OpenBrutal.Vulkan.Generated.VkConstants;

namespace OpenBrutal.Vulkan;

[Flags]
public enum VulkanQueueCapabilities : uint { None = 0, Graphics = 1, Compute = 2, Transfer = 4 }
public enum VulkanDeviceType { Other = 0, IntegratedGpu = 1, DiscreteGpu = 2, VirtualGpu = 3, Cpu = 4 }
public sealed record VulkanQueueFamily(uint Index, VulkanQueueCapabilities Capabilities, uint QueueCount);
public sealed record VulkanDeviceInfo(int Index, string Name, VulkanDeviceType Type, VulkanVersion ApiVersion,
    uint VendorId, uint DeviceId, IReadOnlyList<VulkanQueueFamily> QueueFamilies);
public sealed record VulkanInspection(bool LoaderAvailable, VulkanVersion? ApiVersion,
    IReadOnlyList<string> InstanceExtensions, IReadOnlyList<string> InstanceLayers,
    IReadOnlyList<VulkanDeviceInfo> Devices, string? Error);
public readonly record struct VulkanDeviceSelection(int DeviceIndex, uint QueueFamilyIndex);
public enum VulkanSmokeStatus { Succeeded, Unavailable, Failed }
public sealed record VulkanBufferFillResult(VulkanSmokeStatus Status, string? DeviceName, uint? QueueFamilyIndex,
    int VerifiedWords, uint Pattern, string? Error);

public static class VulkanDeviceSelector
{
    /// <summary>Preferences are deterministic and independent of driver enumeration ties. Graphics and
    /// compute queue families implicitly support transfer even if Transfer is not advertised.</summary>
    public static VulkanDeviceSelection? Select(IEnumerable<VulkanDeviceInfo> devices, VulkanQueueCapabilities required)
    {
        ArgumentNullException.ThrowIfNull(devices);
        const VulkanQueueCapabilities supported = VulkanQueueCapabilities.Graphics | VulkanQueueCapabilities.Compute | VulkanQueueCapabilities.Transfer;
        if (required == VulkanQueueCapabilities.None || (required & ~supported) != 0)
            throw new ArgumentOutOfRangeException(nameof(required));
        var candidates = from device in devices
            from queue in device.QueueFamilies
            where queue.QueueCount > 0 && (Effective(queue.Capabilities) & required) == required
            orderby Rank(device.Type), Extra(queue.Capabilities, required), device.Index, queue.Index
            select new VulkanDeviceSelection(device.Index, queue.Index);
        foreach (var candidate in candidates) return candidate;
        return null;
    }

    private static VulkanQueueCapabilities Effective(VulkanQueueCapabilities caps) =>
        (caps & (VulkanQueueCapabilities.Graphics | VulkanQueueCapabilities.Compute)) != 0 ? caps | VulkanQueueCapabilities.Transfer : caps;
    private static int Extra(VulkanQueueCapabilities actual, VulkanQueueCapabilities required) =>
        System.Numerics.BitOperations.PopCount((uint)(Effective(actual) & ~required));
    private static int Rank(VulkanDeviceType type) => type switch
    {
        VulkanDeviceType.DiscreteGpu => 0, VulkanDeviceType.IntegratedGpu => 1,
        VulkanDeviceType.VirtualGpu => 2, VulkanDeviceType.Cpu => 3, _ => 4
    };
}

/// <summary>Headless Vulkan 1.0 instance/device discovery and a real transfer/readback smoke test.
/// The reference methods scope handles to each call. SceneRenderer offers persistent offscreen and window rendering.</summary>
public static unsafe partial class VulkanRuntime
{
    private const uint MaxEnumeration = 16384;
    private const int MaxRetries = 4;
    private delegate int Enumerate<T>(uint* count, T* data) where T : unmanaged;
    private sealed record Device(nint Handle, VulkanDeviceInfo Info);

    public static VulkanInspection Inspect()
    {
        if (!TryLoader(out NativeModule? loader, out string? reason) || loader is null)
            return new(false, null, [], [], [], reason);
        using (loader)
        {
            VulkanVersion? version = null;
            string[] extensions = [], layers = [];
            try
            {
                var devices = loader.Invoke<vkGetInstanceProcAddr, VulkanDeviceInfo[]>("vkGetInstanceProcAddr", get =>
                {
                    version = GetVersion(get);
                    var enumExtensions = Resolve<vkEnumerateInstanceExtensionProperties>(get, 0, "vkEnumerateInstanceExtensionProperties");
                    var enumLayers = Resolve<vkEnumerateInstanceLayerProperties>(get, 0, "vkEnumerateInstanceLayerProperties");
                    extensions = GetArray<VkExtensionProperties>((count, data) => enumExtensions(null, count, data), "vkEnumerateInstanceExtensionProperties")
                        .Select(ReadExtension).Order(StringComparer.Ordinal).ToArray();
                    layers = GetArray<VkLayerProperties>((count, data) => enumLayers(count, data), "vkEnumerateInstanceLayerProperties")
                        .Select(ReadLayer).Order(StringComparer.Ordinal).ToArray();
                    return WithInstance(get, instance => GetDevices(get, instance).Select(x => x.Info).ToArray());
                });
                return new(true, version, Array.AsReadOnly(extensions), Array.AsReadOnly(layers), Array.AsReadOnly(devices), null);
            }
            catch (Exception error) when (error is InvalidOperationException or EntryPointNotFoundException)
            {
                return new(true, version, Array.AsReadOnly(extensions), Array.AsReadOnly(layers), [], error.Message);
            }
        }
    }

    /// <summary>Submits vkCmdFillBuffer, inserts a transfer-to-host buffer memory barrier,
    /// waits on a fence, then maps host-visible coherent memory and verifies every word.</summary>
    public static VulkanBufferFillResult RunBufferFill(uint pattern = 0xC0FFEE42, int wordCount = 1024)
    {
        if (wordCount <= 0 || wordCount > 1_048_576) throw new ArgumentOutOfRangeException(nameof(wordCount));
        if (!TryLoader(out NativeModule? loader, out string? reason) || loader is null)
            return new(VulkanSmokeStatus.Unavailable, null, null, 0, pattern, reason);
        using (loader)
        {
            string? deviceName = null;
            uint? queueIndex = null;
            try
            {
                return loader.Invoke<vkGetInstanceProcAddr, VulkanBufferFillResult>("vkGetInstanceProcAddr", get =>
                    WithInstance<VulkanBufferFillResult>(get, instance =>
                    {
                        var devices = GetDevices(get, instance);
                        // Vulkan 1.0 without maintenance1 restricts vkCmdFillBuffer to graphics or compute pools.
                        var selection = VulkanDeviceSelector.Select(devices.Select(d => d.Info), VulkanQueueCapabilities.Graphics)
                            ?? VulkanDeviceSelector.Select(devices.Select(d => d.Info), VulkanQueueCapabilities.Compute);
                        if (selection is null) return new(VulkanSmokeStatus.Unavailable, null, null, 0, pattern, "No graphics or compute queue for buffer fill.");
                        var selected = devices.Single(d => d.Info.Index == selection.Value.DeviceIndex);
                        deviceName = selected.Info.Name;
                        queueIndex = selection.Value.QueueFamilyIndex;
                        int words = WithDevice(get, instance, selected.Handle, queueIndex.Value,
                            (device, deviceGet) => FillAndVerify(get, instance, selected.Handle, device, deviceGet,
                                queueIndex.Value, pattern, wordCount));
                        return new(VulkanSmokeStatus.Succeeded, deviceName, queueIndex, words, pattern, null);
                    }));
            }
            catch (VulkanUnavailableException error)
            {
                return new(VulkanSmokeStatus.Unavailable, deviceName, queueIndex, 0, pattern, error.Message);
            }
            catch (Exception error) when (error is InvalidOperationException or EntryPointNotFoundException)
            {
                return new(VulkanSmokeStatus.Failed, deviceName, queueIndex, 0, pattern, error.Message);
            }
        }
    }

    private static bool TryLoader(out NativeModule? module, out string? reason)
    {
        module = null;
        reason = null;
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
        { reason = "Unsupported platform."; return false; }
        if (IntPtr.Size != 8) { reason = "This native ABI subset currently supports only 64-bit processes."; return false; }
        if (!NativeModule.TryLoad(OperatingSystem.IsWindows() ? "vulkan-1.dll" : "libvulkan.so.1", out module))
        { reason = "Vulkan loader not found."; return false; }
        return true;
    }

    private static T Resolve<T>(vkGetInstanceProcAddr get, nint instance, string name) where T : Delegate
    {
        byte[] bytes = Encoding.ASCII.GetBytes(name + "\0");
        fixed (byte* pName = bytes)
        {
            nint pointer = get(instance, pName);
            if (pointer == 0) throw new EntryPointNotFoundException(name);
            return Marshal.GetDelegateForFunctionPointer<T>(pointer);
        }
    }
    private static T ResolveDevice<T>(vkGetDeviceProcAddr get, nint device, string name) where T : Delegate
    {
        byte[] bytes = Encoding.ASCII.GetBytes(name + "\0");
        fixed (byte* pName = bytes)
        {
            nint pointer = get(device, pName);
            if (pointer == 0) throw new EntryPointNotFoundException(name);
            return Marshal.GetDelegateForFunctionPointer<T>(pointer);
        }
    }

    private static VulkanVersion GetVersion(vkGetInstanceProcAddr get)
    {
        try
        {
            var enumerate = Resolve<vkEnumerateInstanceVersion>(get, 0, "vkEnumerateInstanceVersion");
            uint raw = 0;
            Check(enumerate(&raw), "vkEnumerateInstanceVersion");
            return VulkanVersion.Decode(raw);
        }
        catch (EntryPointNotFoundException) { return new(1, 0, 0); }
    }

    private static T WithInstance<T>(vkGetInstanceProcAddr get, Func<nint,T> action, uint extensionCount = 0, byte** extensionNames = null)
    {
        var create = Resolve<vkCreateInstance>(get, 0, "vkCreateInstance");
        VkApplicationInfo app = new() { sType = VK_STRUCTURE_TYPE_APPLICATION_INFO, apiVersion = 1u << 22 };
        VkInstanceCreateInfo info = new() { sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO, pApplicationInfo = &app, enabledExtensionCount = extensionCount, ppEnabledExtensionNames = extensionNames };
        nint instance = 0;
        int result = create(&info, null, &instance);
        if (result == -9) throw new VulkanUnavailableException("vkCreateInstance: no compatible Vulkan driver (VkResult -9).");
        Check(result, "vkCreateInstance");
        var destroy = Resolve<vkDestroyInstance>(get, instance, "vkDestroyInstance");
        try { return action(instance); }
        finally { destroy(instance, null); }
    }

    private static T WithDevice<T>(vkGetInstanceProcAddr get, nint instance, nint physical, uint family,
        Func<nint, vkGetDeviceProcAddr, T> action, uint extensionCount = 0, byte** extensionNames = null)
    {
        var create = Resolve<vkCreateDevice>(get, instance, "vkCreateDevice");
        var destroy = Resolve<vkDestroyDevice>(get, instance, "vkDestroyDevice");
        var deviceGet = Resolve<vkGetDeviceProcAddr>(get, instance, "vkGetDeviceProcAddr");
        float priority = 1;
        VkDeviceQueueCreateInfo q = new()
        {
            sType = VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO, queueFamilyIndex = family,
            queueCount = 1, pQueuePriorities = &priority
        };
        VkDeviceCreateInfo info = new()
        {
            sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO, queueCreateInfoCount = 1, pQueueCreateInfos = &q, enabledExtensionCount = extensionCount, ppEnabledExtensionNames = extensionNames
        };
        nint device = 0;
        Check(create(physical, &info, null, &device), "vkCreateDevice");
        try { return action(device, deviceGet); }
        finally { destroy(device, null); }
    }

    private static T[] GetArray<T>(Enumerate<T> query, string name) where T : unmanaged
    {
        for (int retry = 0; retry < MaxRetries; retry++)
        {
            uint count = 0;
            int first = query(&count, null);
            if (first != VK_SUCCESS && first != VK_INCOMPLETE) Check(first, name);
            if (count == 0 && first == VK_SUCCESS) return [];
            if (count == 0) continue;
            if (count > MaxEnumeration) throw new InvalidOperationException($"{name} advertised too many entries.");
            var items = new T[checked((int)count)];
            int result;
            fixed (T* data = items) result = query(&count, data);
            if (result == VK_INCOMPLETE) continue;
            Check(result, name);
            if (count > items.Length) throw new InvalidOperationException($"{name} reported an invalid count.");
            return items[..checked((int)count)];
        }
        throw new InvalidOperationException($"{name} did not stabilize.");
    }

    private static Device[] GetDevices(vkGetInstanceProcAddr get, nint instance)
    {
        var enumerate = Resolve<vkEnumeratePhysicalDevices>(get, instance, "vkEnumeratePhysicalDevices");
        var properties = Resolve<vkGetPhysicalDeviceProperties>(get, instance, "vkGetPhysicalDeviceProperties");
        var queueProperties = Resolve<vkGetPhysicalDeviceQueueFamilyProperties>(get, instance, "vkGetPhysicalDeviceQueueFamilyProperties");
        nint[] handles = GetArray<nint>((count, data) => enumerate(instance, count, data), "vkEnumeratePhysicalDevices");
        var result = new Device[handles.Length];
        for (int i = 0; i < handles.Length; i++)
        {
            VkPhysicalDeviceProperties p = new();
            properties(handles[i], &p);
            uint count = 0;
            queueProperties(handles[i], &count, null);
            if (count > MaxEnumeration) throw new InvalidOperationException("Too many Vulkan queue families.");
            var native = new VkQueueFamilyProperties[checked((int)count)];
            if (count != 0)
                fixed (VkQueueFamilyProperties* ptr = native) queueProperties(handles[i], &count, ptr);
            if (count > native.Length) throw new InvalidOperationException("Invalid Vulkan queue family count.");
            var queues = new VulkanQueueFamily[count];
            for (uint j = 0; j < count; j++)
                queues[j] = new(j, (VulkanQueueCapabilities)native[j].queueFlags, native[j].queueCount);
            result[i] = new(handles[i], new VulkanDeviceInfo(i, ReadName(p.deviceName, 256), (VulkanDeviceType)p.deviceType,
                VulkanVersion.Decode(p.apiVersion), p.vendorID, p.deviceID, Array.AsReadOnly(queues)));
        }
        return result;
    }

    private static string ReadExtension(VkExtensionProperties p) => ReadName(p.extensionName, 256);
    private static string ReadLayer(VkLayerProperties p) => ReadName(p.layerName, 256);
    private static string ReadName(byte* value, int max)
    {
        int length = 0;
        while (length < max && value[length] != 0) length++;
        return Encoding.UTF8.GetString(new ReadOnlySpan<byte>(value, length));
    }

    private static int FillAndVerify(vkGetInstanceProcAddr get, nint instance, nint physical, nint device,
        vkGetDeviceProcAddr deviceGet, uint family, uint pattern, int count)
    {
        // Resolve every used device command before allocating resources, including cleanup.
        var getQueue = ResolveDevice<vkGetDeviceQueue>(deviceGet, device, "vkGetDeviceQueue");
        var createBuffer = ResolveDevice<vkCreateBuffer>(deviceGet, device, "vkCreateBuffer");
        var destroyBuffer = ResolveDevice<vkDestroyBuffer>(deviceGet, device, "vkDestroyBuffer");
        var requirements = ResolveDevice<vkGetBufferMemoryRequirements>(deviceGet, device, "vkGetBufferMemoryRequirements");
        var allocate = ResolveDevice<vkAllocateMemory>(deviceGet, device, "vkAllocateMemory");
        var free = ResolveDevice<vkFreeMemory>(deviceGet, device, "vkFreeMemory");
        var bind = ResolveDevice<vkBindBufferMemory>(deviceGet, device, "vkBindBufferMemory");
        var createPool = ResolveDevice<vkCreateCommandPool>(deviceGet, device, "vkCreateCommandPool");
        var destroyPool = ResolveDevice<vkDestroyCommandPool>(deviceGet, device, "vkDestroyCommandPool");
        var allocateCommands = ResolveDevice<vkAllocateCommandBuffers>(deviceGet, device, "vkAllocateCommandBuffers");
        var begin = ResolveDevice<vkBeginCommandBuffer>(deviceGet, device, "vkBeginCommandBuffer");
        var end = ResolveDevice<vkEndCommandBuffer>(deviceGet, device, "vkEndCommandBuffer");
        var fill = ResolveDevice<vkCmdFillBuffer>(deviceGet, device, "vkCmdFillBuffer");
        var barrier = ResolveDevice<vkCmdPipelineBarrier>(deviceGet, device, "vkCmdPipelineBarrier");
        var createFence = ResolveDevice<vkCreateFence>(deviceGet, device, "vkCreateFence");
        var destroyFence = ResolveDevice<vkDestroyFence>(deviceGet, device, "vkDestroyFence");
        var submit = ResolveDevice<vkQueueSubmit>(deviceGet, device, "vkQueueSubmit");
        var wait = ResolveDevice<vkWaitForFences>(deviceGet, device, "vkWaitForFences");
        var idle = ResolveDevice<vkDeviceWaitIdle>(deviceGet, device, "vkDeviceWaitIdle");
        var map = ResolveDevice<vkMapMemory>(deviceGet, device, "vkMapMemory");
        var unmap = ResolveDevice<vkUnmapMemory>(deviceGet, device, "vkUnmapMemory");
        var memoryProperties = Resolve<vkGetPhysicalDeviceMemoryProperties>(get, instance, "vkGetPhysicalDeviceMemoryProperties");

        ulong bytes = checked((ulong)count * sizeof(uint));
        ulong buffer = 0, memory = 0, pool = 0, fence = 0;
        nint queue = 0, command = 0;
        bool submitted = false, finished = false;
        try
        {
            getQueue(device, family, 0, &queue);
            if (queue == 0) throw new InvalidOperationException("vkGetDeviceQueue returned a null handle.");
            VkBufferCreateInfo bufferInfo = new()
            {
                sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO, size = bytes,
                usage = VK_BUFFER_USAGE_TRANSFER_DST_BIT, sharingMode = VK_SHARING_MODE_EXCLUSIVE
            };
            Check(createBuffer(device, &bufferInfo, null, &buffer), "vkCreateBuffer");
            VkMemoryRequirements req = new();
            requirements(device, buffer, &req);
            VkPhysicalDeviceMemoryProperties props = new();
            memoryProperties(physical, &props);
            uint index = SelectMemoryType(props, req.memoryTypeBits);
            VkMemoryAllocateInfo memoryInfo = new()
            {
                sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO, allocationSize = req.size, memoryTypeIndex = index
            };
            Check(allocate(device, &memoryInfo, null, &memory), "vkAllocateMemory");
            Check(bind(device, buffer, memory, 0), "vkBindBufferMemory");
            VkCommandPoolCreateInfo poolInfo = new() { sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO, queueFamilyIndex = family };
            Check(createPool(device, &poolInfo, null, &pool), "vkCreateCommandPool");
            VkCommandBufferAllocateInfo cmdInfo = new()
            {
                sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO, commandPool = pool,
                level = VK_COMMAND_BUFFER_LEVEL_PRIMARY, commandBufferCount = 1
            };
            Check(allocateCommands(device, &cmdInfo, &command), "vkAllocateCommandBuffers");
            VkCommandBufferBeginInfo beginInfo = new()
            { sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO, flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT };
            Check(begin(command, &beginInfo), "vkBeginCommandBuffer");
            fill(command, buffer, 0, bytes, pattern);
            var (masks, transition) = VulkanSynchronization.TransferToHost(buffer, bytes);
            barrier(command, masks.SourceStages, masks.DestinationStages, 0, 0, null, 1, &transition, 0, null);
            Check(end(command), "vkEndCommandBuffer");
            VkFenceCreateInfo fenceInfo = new() { sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO };
            Check(createFence(device, &fenceInfo, null, &fence), "vkCreateFence");
            VkSubmitInfo submitInfo = new() { sType = VK_STRUCTURE_TYPE_SUBMIT_INFO, commandBufferCount = 1, pCommandBuffers = &command };
            Check(submit(queue, 1, &submitInfo, fence), "vkQueueSubmit");
            submitted = true;
            Check(wait(device, 1, &fence, 1, 10_000_000_000), "vkWaitForFences");
            finished = true;
            void* mapped = null;
            Check(map(device, memory, 0, bytes, 0, &mapped), "vkMapMemory");
            try
            {
                if (mapped == null) throw new InvalidOperationException("vkMapMemory returned null.");
                var values = new ReadOnlySpan<uint>(mapped, count);
                for (int i = 0; i < values.Length; i++)
                    if (values[i] != pattern) throw new InvalidOperationException($"Readback mismatch at word {i}: {values[i]:X8} != {pattern:X8}");
                return values.Length;
            }
            finally { unmap(device, memory); }
        }
        finally
        {
            // Resources must not be destroyed while submitted commands are pending.
            if (submitted && !finished) _ = idle(device);
            if (fence != 0) destroyFence(device, fence, null);
            if (pool != 0) destroyPool(device, pool, null);
            if (buffer != 0) destroyBuffer(device, buffer, null);
            if (memory != 0) free(device, memory, null);
        }
    }

    private static uint SelectMemoryType(VkPhysicalDeviceMemoryProperties props, uint allowed)
    {
        uint flags = VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT;
        if (props.memoryTypeCount > 32) throw new InvalidOperationException("Invalid memory type count.");
        for (uint i = 0; i < props.memoryTypeCount; i++)
            if ((allowed & (1u << (int)i)) != 0 && (props.memoryTypes[(int)i].propertyFlags & flags) == flags)
                return i;
        throw new VulkanUnavailableException("No compatible host-visible/coherent memory type.");
    }

    private static void Check(int result, string operation)
    {
        if (result != VK_SUCCESS) throw new InvalidOperationException($"{operation} returned VkResult {result}.");
    }

    private sealed class VulkanUnavailableException(string message) : InvalidOperationException(message);
}
