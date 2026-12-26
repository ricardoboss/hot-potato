# ADR 0004 — Static types and deterministic ownership

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Decision

- The application language is statically typed. Type errors should be diagnosed before upload.
- Favor familiar C-family syntax inspired by C#, with new syntax when it improves ownership, events, or developer experience.
- Use explicit-width Rust-style numeric type names: `i8`, `i16`, `i32`, `i64`, `u8`, `u16`, `u32`, `u64`, `f32`, `f64`. Specify these types independent of the target CPU; implementation may arrive in tested increments. Type aliases can be considered later.
- Support `var` wherever the compiler can unambiguously infer the static type. All inferred types must be fully resolved at compile time, including in emitted module interfaces and state schemas. Explicit annotations remain available; expand inference coverage incrementally. Unresolved or ambiguous inference is a compile-time error.
- Support structs as inline value types and classes as explicitly owned reference types with methods. Composition is the initial reuse mechanism. Implement classes first, single class inheritance as a later milestone; multiple class inheritance is outside the design scope.
- Variables are mutable by default. An explicit `const` declaration protects both the binding and the owned object from mutation, including field changes, setters and mutable borrows.
- Support C#-style properties with explicit getter and setter bodies in v1; auto-properties are deferred to a later milestone (e.g. v1.1). Setters require mutable access.
- A `pure` method/function computes from explicit inputs, including its receiver, without observable application-state changes, global mutable-state dependency, I/O or changing external reads. VM stack operations and temporary internal allocations do not by themselves violate purity.
- No general-purpose garbage collector. Use deterministic cleanup and compiler-checked ownership, borrowing and lifetime rules.
- Each owned value has one current owner. Ownership can transfer between variables, functions, or objects. After transfer, the previous owner cannot use or destroy that value.
- Borrowed access does not transfer ownership and cannot outlive the owner. Native C++ resources are accessed through typed handles, not unrestricted pointers.
- Retained state must also obey ownership and lifetime rules; hot reload may retain only compatible state.

## Consequences

Prefer a small ownership model with predictable cleanup instead of implementing every feature of Rust or relying on a collector. The runtime must protect lifetimes at native and application reload boundaries. The compiler's guarantees need to be tested rather than asserted prematurely.

## Effect guarantees under discussion

In addition to agreed purity, consider a separate `const` receiver guarantee: a method may not mutate its receiver but may perform other effects. This keyword and the exact rules for invoking non-pure methods on const objects remain undecided.

Potential independent guarantees: no heap allocation, nonblocking execution, compile-time evaluation, and native-call boundaries. Decide which need explicit annotations, which the compiler can infer, and how native bindings declare effects. Pure is not equivalent to allocation-free, always terminating or trap-free. Optimizations must preserve observable behavior.

## Open

Detailed grammar, non-numeric primitive and compound types, numeric conversions/overflow/literal inference, interface/trait design, move/copy rules, immutable/mutable borrow rules, destructor execution and error handling, allocation strategy, reference representation, and memory limits. Bounded temporary allocations per event and a separate state area are candidates, not an accepted concrete allocator design.
