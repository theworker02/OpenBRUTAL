# Compatibility and provenance

OpenBRUTAL is independent of Ahwoo and BRUTAL. No affiliation is implied. No source or binaries from BRUTAL have been incorporated; the public upstream README and website were reviewed only to understand its scope and license summary. The name is provisional; trademark/name review is required before package publication.

| Surface | Current state |
|---|---|
| Source/API compatibility | Not implemented or tested |
| Binary compatibility | Not implemented |
| BRUTAL package substitution | Not supported |
| Vulkan | Generated Vulkan 1.0 command subset from pinned 1.4.309 registry; optional version query; headless transfer on software driver |
| Windows | Local offscreen Vulkan tests passed on Radeon RX 7800 XT. Desktop presentation and Windows ABI validation remain separate checks. |
| Linux | Local x64 C layout checks and real software Vulkan device submission verified in validation notes |

## Functional coverage

This inventory follows the broad areas in the [public BRUTAL overview](https://github.com/ahwootech/BRUTAL#readme). It tracks independent capabilities. No API parity is implied.

| Area | OpenBRUTAL coverage | Remaining work |
|---|---|---|
| Native interop and memory | Dynamic library calls, native buffers, arenas and pools | Broader ABI fixtures and platform testing |
| Math, collections and scheduling | Transforms, spatial tests, native collections and bounded job dispatch | SIMD comparisons and worker reuse |
| Text, localization and logging | Bounded UTF-8 strings, message fallback and synchronous events | Resource file loading and durable sinks |
| Graphics and windows | Selected Vulkan and GLFW operations | Additional bindings, input events and multiple windows |
| Dear ImGui, FMOD, RakNet, Jolt and Box2D | No bindings shipped | Evaluate each integration and its redistribution terms separately |
| OpenBRUTAL additions | Numeric scripting, ECS and render planning | Script-driven entity updates and richer control flow |

Any future compatibility layer must be separate from original modules. Propose a public API behavior spec, identify independent sources, document provenance and license requirements, and write tests using authorized public inputs before a compatibility claim. Do not paste upstream code or treat its custom license as plain MIT. If third-party material is introduced, retain the applicable notices and review redistribution conditions.

Upstream: https://github.com/ahwootech/BRUTAL and https://ahwoo.com/brutal
