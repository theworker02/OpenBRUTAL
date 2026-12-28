# Memory API contract

## NativeBuffer<T>
- Capacity and alignment are fixed. Alignment must be a power of two at least pointer size; the allocation size is rounded upward with overflow checking.
- Zero length creates a valid empty owner. Memory is initially cleared unless disabled.
- Dispose is idempotent. Borrowed spans and raw addresses must not survive disposal. Keep the owner alive throughout use of borrowed spans (use using scopes or GC.KeepAlive for explicit low-level cases).
- Finalization is a leak backstop, not a lifetime strategy.

## NativeArena
- Fixed-size bump allocator using an aligned backing buffer.
- Allocation either succeeds and advances the offset, or throws leaving it unchanged.
- Reset invalidates every slice, optionally clears used bytes, and preserves high-watermark statistics.
- Default alignment matches backing allocation. Callers requesting smaller alignment must ensure it meets the type/native ABI requirement.
- Arena spans cannot be held across reset, disposal or unsynchronized access.

## NativePool<T>
- Fixed-capacity slab with managed occupancy and free-stack metadata.
- A handle is valid only for its original pool and generation.
- Returning a handle clears the value and invalidates the handle. Exhausted slots fail explicitly.
- Handles are process-local, not persistence or security tokens.

## NativeVector / NativeRingQueue
- Vector growth invalidates existing borrowed spans; swap-back removal does not preserve order.
- Ring queue never overwrites pending items and reports full/empty through Try methods.
- No module implements concurrent access or memory-safe span escape prevention.

## NativeHashMap<TKey,TValue>
- Unmanaged keys with value equality and unmanaged values. Capacity is a power of two.
- Linear probing uses explicit occupancy states. Deletion leaves a tombstone; insertion rehashes to reclaim tombstones or doubles capacity when appropriate.
- Equality/hash implementations must be consistent and stable for stored keys. There are no concurrent access guarantees, ordering guarantees, or adversarial-hash resistance.

## GuardedNativeBuffer<T> / AllocationTracker
- Opt-in diagnostic buffer; the caller supplies a tracker and allocation tag. The payload remains aligned; a prefix and suffix are filled with canaries.
- Validate and Dispose inspect both canaries. A damaged Dispose frees the native allocation, records the corruption, then throws; it is still idempotent.
- Snapshot lists outstanding tracked allocations and requested/reserved/peak bytes; finalization marks undisposed allocations as abandoned, but should not replace deterministic disposal.
- Detection is best-effort: nearby writes that alter canaries are caught, not arbitrary wild writes, reads, or writes after free. Only tracked allocations are counted. The raw backing buffer may reserve alignment padding beyond the suffix.
