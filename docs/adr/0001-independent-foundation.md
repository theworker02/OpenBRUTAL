# ADR 0001: Independent modular C# foundation

**Status:** Accepted for alpha.

Choose .NET 10 with C# 13 syntax, no third-party managed package dependencies, separate assemblies, and Apache 2.0 for original code. Native interoperability is narrow and explicit. Existing .NET primitives are preferred before custom optimized code.

Alternatives considered: a direct upstream fork (license and maintenance implications), Rust-first native core (more ABI/build complexity), and monolithic renderer (forces higher-level policy). Reconsider native Rust modules when a measured workload or platform capability requires them.

Consequences: initial scope is intentionally narrower than BRUTAL; no compatibility claim. Contributor work can proceed independently across modules.
