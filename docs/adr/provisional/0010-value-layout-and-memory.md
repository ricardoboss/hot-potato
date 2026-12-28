# ADR 0010 — Composite representation and application memory

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Static types and deterministic ownership](../0004-language-memory.md), [Compiler and deployment](../0007-compiler-and-deployment.md).

## Settled constraints

Values are statically typed. Structs and payload enums use inline storage, and the VM uses general contiguous multi-slot layouts. Classes own separately allocated state; no general-purpose garbage collector.

Use fixed-width VM arithmetic operands with compact, statically determined storage for local values, component state and aggregate fields/elements. Access packed values using verified byte offsets and widths, not dynamic runtime word sizes. Decision (2026-12-28): "Compact typed aggregate storage".

## Decisions needed

- Define the concrete layout of composite types, discriminator/payload layout, alignment, padding, reference and span representation, and zero-sized values.
- Define allocation strategy for persistent objects and temporary values, bounded memory accounting, fragmentation management and deterministic cleanup on VM faults.
- Define the aggregate calling convention and layout identity shared by emitted bytecode and native ABI contracts.

## Acceptance criteria

- Approve the layout and allocation contracts, including failure and cleanup behavior.
- Demonstrate typed multi-word values, checked bounds, correct ownership transfer and rejection of incompatible bytecode before activation; measure memory cost on the ESP32.

## Implementation evidence

2026-12-28: The VM and compiler IR support verified multi-word returns. Scalar locals and component fields use compact byte layouts with constant stride for uniform widths and cached offsets for mixed layouts. The remaining aggregate source semantics and allocation contracts are not settled.
