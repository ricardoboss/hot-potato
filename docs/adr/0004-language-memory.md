# ADR 0004 — Static types and deterministic ownership

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Decision

- The application language is statically typed. Type errors should be diagnosed before upload.
- No general-purpose garbage collector. Use deterministic cleanup and compiler-checked ownership, borrowing and lifetime rules.
- Each owned value has one current owner. Ownership can transfer between variables, functions, or objects. After transfer, the previous owner cannot use or destroy that value.
- Borrowed access does not transfer ownership and cannot outlive the owner. Native C++ resources are accessed through typed handles, not unrestricted pointers.
- Retained state must also obey ownership and lifetime rules; hot reload may retain only compatible state.

Ricardo: “Oh yeah, definitely static.”
Ricardo: “I think static and no garbage collector is the way, but then we need to implement something like the borrow checker or something similar.”
Ricardo: “the owner may pass ownership to another object.”

## Consequences

Prefer a small ownership model with predictable cleanup instead of implementing every feature of Rust or relying on a collector. The runtime must protect lifetimes at native and application reload boundaries. The compiler's guarantees need to be tested rather than asserted prematurely.

## Open

Syntax, primitive and compound types, move/copy rules, immutable/mutable borrow rules, destructor execution and error handling, allocation strategy, reference representation, and memory limits. Bounded temporary allocations per event and a separate state area are candidates, not an accepted concrete allocator design.
