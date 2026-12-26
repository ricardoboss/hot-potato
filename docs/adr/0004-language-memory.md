# ADR 0004 — Static types and deterministic ownership

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Decision

- The application language is statically typed. Type errors should be diagnosed before upload.
- Favor familiar C-family syntax inspired by C#, with new syntax when it improves ownership, events, or developer experience.
- Use explicit-width Rust-style numeric type names: `i8`, `i16`, `i32`, `i64`, `u8`, `u16`, `u32`, `u64`, `f32`, `f64`. Specify these types independent of the target CPU; implementation may arrive in tested increments. Type aliases can be considered later.
- Support `var` wherever the compiler can unambiguously infer the static type. All inferred types must be fully resolved at compile time, including in emitted module interfaces and state schemas. Explicit annotations remain available; expand inference coverage incrementally. Unresolved or ambiguous inference is a compile-time error.
- Support structs as inline value types and classes as explicitly owned reference types with methods. Composition is the initial reuse mechanism. Implement classes first, single class inheritance as a later milestone; multiple class inheritance is outside the design scope.
- Variables are mutable by default. An explicit `const` declaration protects both the binding and the owned object from mutation, including field changes, setters and mutable borrows. Object immutability survives ownership transfer; moving a const object cannot grant mutation rights.
- Support C#-style properties with explicit getter and setter bodies in v1; auto-properties are deferred to a later milestone (e.g. v1.1). Setters require mutable access. The compiler infers read-only or mutable receiver access from method effects; ordinary method calls need no explicit receiver modifier, but still obey constness and live borrow restrictions.
- Function effects and composable compiler-checked attributes are defined in [the effect-system ADR](0006-function-effects.md).
- No language exceptions or try/catch. Recoverable failures use a typed `Result<T, E>` represented as a closed tagged union with success/error payloads, avoiding subclass allocations. A result must be handled or explicitly discarded. The compiler must prove the active variant before allowing payload access; there is no unchecked extraction. Provide first-class variant patterns and exhaustive `match` handling for closed cases. Later closed class hierarchies may reuse pattern matching; open hierarchies require a fallback. Unrecoverable VM faults are distinct from ordinary errors.
- Support user-defined generics for functions, classes and structs, with concrete types resolved and specialized at compile time. Specialization avoids runtime generic type-management overhead but can increase bytecode size; code sharing can be considered later. Declare generic constraints explicitly (C#-inspired where clauses); exact constraints and interface/trait design remain open.
- Types are non-null by default. `T?` is C#-inspired shorthand for an explicit optional tagged value; the compiler must establish presence before allowing access to its payload.
- No general-purpose garbage collector. Use deterministic cleanup and compiler-checked ownership, borrowing and lifetime rules.
- Each owned value has one current owner. Ownership transfer requires an explicit `move` operation; the compiler rejects use after move and cleanup follows the new owner. Plain assignment copies primitives and recursively copyable inline values (including structs whose fields are all copyable). Values owning resources cannot be implicitly copied or moved by assignment; explicit cloning may be provided by a type.
- Borrowed access does not transfer ownership and cannot outlive the owner. Plain function arguments copy copyable values and implicitly borrow owned objects read-only. Explicit `mutable` and `move` at the call site grant mutable access or transfer ownership respectively; the declared parameter mode must agree. Copying a value into a parameter does not allow mutation of the caller's original value. Use `borrow` and `borrow mutable` for explicit read-only and mutable borrow expressions outside calls. Native C++ resources are accessed through typed handles, not unrestricted pointers.
- Borrow lifetimes are inferred from the last use along each control-flow path rather than automatically lasting to the end of lexical scope. A borrow must never outlive its owner. Multiple read-only borrows may coexist, but mutable access is exclusive; neither moving nor destroying an owner is permitted while a borrow is live.
- In v1, borrowed references are permitted as local variables and parameters, not as stored class or struct fields. A function may return a borrow derived from a surviving owner when the compiler can prove its lifetime; returning access to a destroyed local is rejected. An owned return may transfer a local value to the caller. Return ownership mode and any lifetime relationship to the owner are part of the function type, explicit or inferred when unambiguous. A return expression need not redundantly mark borrowing when the expected return type establishes it; transfer of an existing owner remains explicit.
- Retained state must also obey ownership and lifetime rules; hot reload may retain only compatible state.

## Consequences

Prefer a small ownership model with predictable cleanup instead of implementing every feature of Rust or relying on a collector. The runtime must protect lifetimes at native and application reload boundaries. The compiler's guarantees need to be tested rather than asserted prematurely.

## Open

Detailed grammar, non-numeric primitive and compound types, numeric conversions/overflow/literal inference, interface/trait design, detailed lifetime inference and reborrowing, detailed return and method declaration grammar, destructor execution, detailed match/union and discard syntax, result propagation, generic constraint grammar, VM fault handling, allocation strategy, reference representation, and memory limits. Bounded temporary allocations per event and a separate state area are candidates, not an accepted concrete allocator design.
