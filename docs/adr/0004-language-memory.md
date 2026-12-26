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
- Function effects and composable compiler-checked attributes are defined in [the effect-system ADR](0006-function-effects.md).\n- No language exceptions or try/catch. Recoverable failures are represented as typed success/error results and must be addressed explicitly. Unrecoverable VM faults are distinct from ordinary errors; their recovery and exact typed-result syntax remain open.
- No general-purpose garbage collector. Use deterministic cleanup and compiler-checked ownership, borrowing and lifetime rules.
- Each owned value has one current owner. Ownership can transfer between variables, functions, or objects. After transfer, the previous owner cannot use or destroy that value.
- Borrowed access does not transfer ownership and cannot outlive the owner. Native C++ resources are accessed through typed handles, not unrestricted pointers.
- Retained state must also obey ownership and lifetime rules; hot reload may retain only compatible state.

## Consequences

Prefer a small ownership model with predictable cleanup instead of implementing every feature of Rust or relying on a collector. The runtime must protect lifetimes at native and application reload boundaries. The compiler's guarantees need to be tested rather than asserted prematurely.

## Open

Detailed grammar, non-numeric primitive and compound types, numeric conversions/overflow/literal inference, interface/trait design, move/copy rules, immutable/mutable borrow rules, destructor execution, result handling syntax and explicit discard rules, allocation strategy, reference representation, and memory limits. Bounded temporary allocations per event and a separate state area are candidates, not an accepted concrete allocator design.
