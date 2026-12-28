# Dependency-driven job scheduling

The DAG is validated and snapshotted when constructed. Kahn topological levels retain a structural inspection and comparison mode; the runtime no longer waits on entire levels.

Each RunAsync call creates isolated pending-prerequisite counters, a FIFO ready channel and at most min(maxConcurrency, job count) worker tasks. A successful predecessor atomically decrements each successor's counter. Exactly the worker decrementing it to zero queues the successor. Jobs with no dependencies are queued in input order. A single worker executes a reproducible order, while multiple workers intentionally do not guarantee execution order.

All work uses managed Task/Channel primitives. Workers run synchronous CPU work or await asynchronous delegates; no claim of lock-free or work-stealing behavior is made. A first non-cancellation job failure is propagated with its original exception stack. External cancellation and failures abandon queued work and await active cooperative jobs. No rollback is attempted. A job that ignores cancellation can delay completion. Independent executions may still share delegate-captured state: concurrency safety of that state is the caller's responsibility.

RunWavesAsync remains available for controlled benchmark comparison. Both modes reject invalid, cyclic and duplicate-ID graphs before execution.
