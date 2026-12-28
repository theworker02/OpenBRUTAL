# Typed render graph synchronization

The alpha planner takes resource declarations, imported initial uses and per-pass resource usage, then reuses the existing immutable-version RenderGraph for topological ordering and lifetimes. It rejects invalid buffer/image uses, duplicate use in a pass, missing resources, missing producers, multiple producers and dependency cycles. Imported versions are read-only within this graph; updating one requires a new declared version.

Resource barriers contain abstract stage/access scopes, old/new layouts, pass names and hazard reasons. Newly produced images transition from Undefined; previously-written resources retain their original write scope for every reader, even when reads occur in different shader stages. Earlier read scopes are conservatively accumulated for later layout transitions. This over-synchronizes deliberately: it is a reference planner for correctness, not a minimal-barrier optimizer.

PipelineStages and ResourceAccess are framework enums, not numeric Vulkan flags. Present is a logical use only. The output is CPU-side intent, not recorded Vulkan commands. Resource versions denote distinct logical allocations; they do not alias implicitly. No subresource tracking, queue ownership, semaphore scheduling, host cache management, overlapping resource versions, or feedback-loop support is included. A backend must validate supported hardware stages, supply valid memory bindings and layouts, translate scopes, and integrate external acquisition/presentation synchronization. Additional Vulkan validation tests are required before advertising a working GPU synchronization backend.

References: Khronos Vulkan synchronization chapter (https://docs.vulkan.org/spec/latest/chapters/synchronization.html).
