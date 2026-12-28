# Initial validation — 2026-12-28

Environment: Debian 13 x64, .NET SDK 10.0.405, runtime 10.0.16.

- Release build: succeeded, 0 warnings, 0 errors (12 projects).
- Dependency-free test suite: 39/39 cases passed (including seeded model-based tests, boundary and lifecycle cases, native C ABI, DAG cancellation/failure, ECS and render graph).
- Playground: generated 10 entities, extracted 10 entities, allocated 120 bytes, and compiled geometry → lighting → present.
- Vulkan loader: present; reported instance API version 1.4.309. Instance creation returned VK_ERROR_INCOMPATIBLE_DRIVER (-9). The integration probe reported this without rendering; GPU instance/device compatibility remains unverified.
- Benchmark: eight workloads, seven measured repetitions after two warmups, 100,000 elements (10,000 graph jobs). Raw exploratory data: [baseline JSON](../benchmarks/baselines/debian13-x64-net10.0.16.json).
- Windows/Linux GitHub Actions matrix configured. Windows execution and hosted workflow outcomes not yet verified at the time of local validation.

Native span lifetimes are manually enforced by callers. The project is not production-ready or BRUTAL-compatible. Benchmark times are environment-dependent and not comparative claims against upstream BRUTAL. The managed allocation counter does not include native allocations.
