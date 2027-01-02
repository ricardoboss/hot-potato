# ADR 0010 — Composite representation and application memory

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Static types and deterministic ownership](../0004-language-memory.md), [Compiler and deployment](../0007-compiler-and-deployment.md).

## Settled constraints

Values are statically typed. Structs and payload enums use inline storage, and the VM uses general contiguous multi-slot layouts. Classes own separately allocated state; no general-purpose garbage collector.

Use fixed-width VM arithmetic operands with compact, statically determined storage for local values, component state and aggregate fields/elements. Access packed values using verified byte offsets and widths, not dynamic runtime word sizes. Decision (2026-12-28): "Compact typed aggregate storage".

Use a bounded runtime-owned object store with checked generation-tagged handles, not raw pointers or a custom contiguous heap allocator. Allocation is bounded separately by object count and payload bytes; handles validate owner and layout, and release or transfer invalidates access by the previous owner. Fault and component cleanup release owned allocations. Decision (2026-12-28): "Checked handles with bounded object store".

Owned tagged unions pack scalar fields but reserve separate typed optional handle slots for the maximum number of owned references in any case. Inactive handle slots are empty; extracting a live handle requires a checked conversion, and the verifier forbids integer-to-handle conversions and raw copies of handle bytes. Copyable unions retain their compact overlapping scalar layout. Decision (2026-12-28): "Separate typed handle slots (recommended)".

## Current baseline (2027-01-02)

The packed multi-slot layout, typed handle slots, bounded checked object store, detached job allocations, immutable strings, inline structs/enums and fixed arrays are implemented. Fixed arrays use checked indexing and statically tracked moved elements; generic const lengths specialize to concrete layouts. Debug invocation reads structured values before releasing temporary owners. See [bytecode format](../../bytecode.md), the compiler's FixedArrayTests and ListOwnershipTests, and runtime compiler-to-VM regressions. Historical implementation evidence below records earlier stages, not outstanding work.

## Decisions needed

- Specify general owned class layout and nested ownership in persistent state, configuration and collections, including destruction and transfer.
- Settle borrowed slice/reference representation and aggregate ABI/layout identity for those additional types; document alignment, padding and zero-sized values where still observable.
- Define measurement and accounting of stack high-water, heap headroom and allocator overhead, together with the resource contracts in [ADR 0011](0011-lifecycle-sdk-and-limits.md).

## Acceptance criteria

- Positive and negative compiler/VM regressions for nested owners, bounds, layout mismatch, transfer and deterministic cleanup, including allocation failure.
- Specify safe resource metrics and validate their reporting; track device measurements separately in [hardware verification](../../hardware-verification.md).

## Implementation evidence

2026-12-28: Bounded checked-handle storage is tied to application and component lifetimes. Packed lists support copyable inline elements, checked growth/indexing and deterministic cleanup through moves and call-scoped borrows. Runtime tests verify stale-handle rejection, failed allocation atomicity, and mixed-width packing; source-level Fibonacci lists and 100 scoped allocations execute on the portable VM. General owned class layouts, nested owned values, persistent list fields, and measured device defaults remain open.

2026-12-28: The VM and compiler IR support verified multi-word returns. Scalar locals and component fields use compact byte layouts with constant stride for uniform widths and cached offsets for mixed layouts. The remaining aggregate source semantics and allocation contracts are not settled.

2026-12-28: The portable store can detach a packed allocation without copying it, invalidate the old handle, and preserve its object and byte charge until the allocation is dropped or reattached. The scheduler regressions verify that coalescing releases replaced payloads, rejection returns ownership, and a canceled running job retains its charge across application replacement. A worker can mutate the detached bytes without accessing the application object store. The host tests and ESP32 cross-build pass. Source-level owned event and job payload binding is still open.

2026-12-28: Owned inline structs and tagged unions with list fields use separate typed slots. Source regressions cover partial moves, disjoint borrowing, moved-out rejection members, borrowed and consuming matches, try propagation, and repeated active-case cleanup. General owned classes, persistent owned fields and source-level event/job bindings remain open.

2026-12-28: New worker-owned allocations and live store allocations share one bounded allocation budget after the first detached allocation. A concurrent worker cannot oversubscribe object or byte limits; ownership transfer does not double-charge, and clearing the application releases only its live allocations.
