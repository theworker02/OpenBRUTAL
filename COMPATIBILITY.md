# Compatibility and provenance

OpenBRUTAL is independent of Ahwoo and BRUTAL. No affiliation is implied. No source or binaries from BRUTAL have been incorporated; the public upstream README and website were reviewed only to understand its scope and license summary. The name is provisional; trademark/name review is required before package publication.

| Surface | Current state |
|---|---|
| Source/API compatibility | Not implemented or tested |
| Binary compatibility | Not implemented |
| BRUTAL package substitution | Not supported |
| Vulkan | Generated Vulkan 1.0 command subset from pinned 1.4.309 registry; optional version query; headless transfer on software driver |
| Windows | CI configured; native execution not established locally; hosted checkout previously failed |
| Linux | Local x64 C layout checks and real software Vulkan device submission verified in validation notes |

Any future compatibility layer must be separate from original modules. Propose a public API behavior spec, identify independent sources, document provenance and license requirements, and write tests using authorized public inputs before a compatibility claim. Do not paste upstream code or treat its custom license as plain MIT. If third-party material is introduced, retain the applicable notices and review redistribution conditions.

Upstream: https://github.com/ahwootech/BRUTAL and https://ahwoo.com/brutal
