# Initial validation — 2026-12-28

Environment: Debian 13 x64, .NET SDK 10.0.405, runtime 10.0.16.

- Release build: succeeded, 0 warnings, 0 errors (12 projects).
- Dependency-free test suite: 39/39 cases passed (including seeded model-based tests, boundary and lifecycle cases, native C ABI, DAG cancellation/failure, ECS and render graph).
- Playground: generated 10 entities, extracted 10 entities, allocated 120 bytes, and compiled geometry → lighting → present.
- Vulkan loader: present; reported instance API version 1.4.309. Instance creation returned VK_ERROR_INCOMPATIBLE_DRIVER (-9). The integration probe reported this without rendering; GPU instance/device compatibility remains unverified.
- Benchmark: eight workloads, seven measured repetitions after two warmups, 100,000 elements (10,000 graph jobs). Raw exploratory data: [baseline JSON](../benchmarks/baselines/debian13-x64-net10.0.16.json).
- Windows/Linux GitHub Actions matrix configured. Windows execution and hosted workflow outcomes not yet verified at the time of local validation.

Native span lifetimes are manually enforced by callers. The project is not production-ready or BRUTAL-compatible. Benchmark times are environment-dependent and not comparative claims against upstream BRUTAL. The managed allocation counter does not include native allocations.

## Alpha.2 validation — 2026-12-28

Same Debian 13 x64 / SDK 10.0.405 / runtime 10.0.16 environment.

- Release build: all 12 projects, 0 warnings, 0 errors.
- 58/58 test cases passed with strict Vulkan enabled, up from 39. The optional-driver path also passed (native execution is explicitly skipped if no compatible driver is detected).
- The pinned Khronos C fixture compiled with GCC: 24 structure sizes and 276 member offsets (300 comparisons) matched managed layouts.
- Mesa Lavapipe from Debian mesa-vulkan-drivers 25.0.7-2+deb13u1 provided a real software Vulkan device: llvmpipe (LLVM 19.1.7, 256 bits), API 1.4.305. Loader 1.4.309, 18 instance extensions, 0 layers. Tests verified all 4096 words using a 0xA1B2C3D4 pattern and all 257 words with another pattern; sample verified 1024 words. The test submitted actual Vulkan commands and read back mapped coherent memory. No physical GPU, validation layers, surface, swapchain or triangle was verified.
- Ready-queue scheduling eliminates wave barriers; tests exercised a blocked unrelated job, fan-in, concurrent graph reuse, deterministic single worker, failure/cancellation and seeded DAG stress.
- Typed render graph compiled the sample geometry → lighting → present plan and emitted five logical barriers. No native graph execution is implied.
- [Alpha.2 benchmark data](../benchmarks/baselines/debian13-x64-net10.0.16-alpha2.json): 12 workloads, seven timed trials after two warmups. Independent 10k job medians: ready queue 6.783 ms vs waves 9.467 ms. Skewed 14-job DAG: ready queue 52.340 ms vs waves 78.432 ms. These are local exploratory comparisons of two executors, not performance guarantees or comparisons to BRUTAL.
- GitHub Actions: previous alpha.1 run failed during checkout before compiling. CI now requests full history with exact event-commit verification, and configures a strict software Vulkan job. Hosted alpha.2 outcome requires separate verification.

### SHA-256 checkout/build compatibility follow-up

Hosted alpha.2 checkout and exact event-SHA verification succeeded, resolving alpha.1's checkout failure. The SDK's GitHub SourceLink URL generator then rejected the 64-hex Git revision during compilation. The narrow build-target workaround disables SourceLink URL generation only for a detected SHA-256 revision; it does not disable compilation/tests or change Git checkout. In a fresh real local SHA-256 Git repository, .NET 10 built the Core project with no warnings/errors and the full 64-hex commit was retained in AssemblyInformationalVersion. SHA-1 builds retain normal SourceLink behavior. Hosted rerun is a separate result.
