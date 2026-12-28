# ADR 0002: Registry-generated core ABI and conservative synchronization

**Status:** Accepted for alpha.2.

Use a deterministic Python generator of a deliberately allowlisted Vulkan core subset from Khronos Vulkan-Headers vulkan-sdk-1.4.309.0. Pin SHA-256 of the registry, fail on unsupported by-value declarations, preserve C field order and lengths, and generate a native layout fixture. ABI declarations and normative numeric constants are generated rather than copied from game frameworks. Non-dispatchable handles are represented as ulong; dispatchable handles use nint. Only 64-bit processes are currently enabled.

Use immutable resource versions and abstract stage/access/layout intent before introducing image allocations and native graphics barriers. A separate headless transfer demo validates real loader/instance/device/queue/command/memory lifetimes without requiring a window or swapchain. The CPU synchronization planner is not wired to Vulkan yet; the transfer smoke records its own explicit transfer-to-host barrier.

Alternatives: import a comprehensive external bindings package, manually write all bindings or implement the renderer immediately. The selected approach gives reproducible ABI evidence and a constrained surface to review. The tradeoff is incomplete Vulkan coverage and deferred extension/union/platform generation.

Future: add validation-layer callback collection, real-hardware tests, generated structure metadata for platform-specific declarations, image/sampler/pipeline/surface/swapchain support, and a native synchronization translation layer.
