# ADR 0014 — Remaining language and standard-library semantics

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Static types and deterministic ownership](../0004-language-memory.md).

## Settled constraints

Preserve the accepted syntax, numeric conversion, ownership, equality, generic specialization, named argument and explicit error-propagation rules. Strings are immutable UTF-8. Data ownership is deterministic, not garbage-collected.

Decision (2026-12-29): "Owned immutable strings first (recommended)". Materialize UTF-8 literals as owned bounded objects in the initial implementation. Static text remains in the verified image, but live string objects own their byte allocation and do not reference the image. Allocation-free literal borrows and borrowed slices remain deferred. Strings have distinct checked and optional handle kinds from byte lists; ordinary moves, read-only borrows, ordinal equality, explicit cloning and byte length use the same deterministic ownership model. Blocking native jobs transfer the typed allocation without copying it. Mutable string borrows are invalid.

## Decisions needed

- Finalize character representation, remaining IEEE edge cases, and exact string, span, array and list APIs.
- Finalize detailed semantics not fixed by the grammar baseline: remaining operator/literal/type, destructor, match/union, return/method and generic constraint edge cases; hash-based collection contracts.
- Distinguish V1 contracts from future inheritance, interfaces, self-type, captured callable and user-defined extension features.

## Acceptance criteria

- Approve the remaining observable semantics and library contracts as each feature enters scope.
- Validate the resulting parser, compiler, bytecode and runtime behavior with executable examples and negative diagnostics.

2026-12-29: Alpha 36 verified owned UTF-8 strings end-to-end. Compiler/VM regressions cover literals, explicit cloning and moves, read-only borrow, ordinal equality, byte length, mixed typed enum slots, rejected native-job ownership, and ranked string event transfer. The ESP32 timer-driven example delivered 126 additional string events in six seconds, with a six-byte UTF-8 payload. Older firmware rejected the new format before transfer. Release replacement and full-depth lifecycle tests still pass at the existing guarded stack limit.

## Scoped expression outcomes (2026-12-31)

Decision: "Yeah, I like it. Let's implement that." Keep `return` as a function exit; `yield` supplies the nearest expression block's value without leaving the function. Support block-bodied match arms and value-producing conditional blocks with `yield`. Use `do { _ = try Foo(); yield try Bar(); } match { Ok(value) => value, Error(FooError _) => false, Error(BarError error) => Recover(error), };` for typed recovery. The resolved error type identifies the handler; the identifier binds its payload, and `_` explicitly discards it. A failure from `try` transfers control to the nearest enclosing do body’s matching error arm; a failure in a handler itself instead propagates to an enclosing do body or the function. No exceptions or stack unwinding; VM faults remain diagnostics. Lower outcomes directly into typed compiler slots and ordinary control flow. Every exit performs normal ownership cleanup of the scopes it leaves; until partially evaluated expression temporaries can be unwound safely, the compiler diagnoses non-local exits through them. Explicit `finally` and `defer` are deferred.

Decision (2026-12-31): "I'd say any branch in the match block is required if it has a value because something needs to happen to the value". A void-valued do-match may be an expression statement; payload-free success may omit its arm, but every possible error type and every value-bearing outcome must be explicitly handled. Void arms may contain effects without yield.

## Generic numeric functions and bit operations (2027-01-01)

Prefer `LeadingZeroCount<T>(T value) where T: integer` to a `numeric` bound. Count the bits of the argument's declared width, including the sign bit for signed integers; zero returns the width. Floating-point values are not integers, and counting the bits of an IEEE representation should require an explicit bit conversion rather than silently making a numeric operation inspect its representation. Float execution and bit conversions are not implemented yet.

Use the existing generic syntax and specialize ordinary and native functions for concrete types, inferring type arguments from call arguments. Infer the smallest lossless common type when multiple call arguments constrain the same generic type parameter (2027-01-01 decision: "Infer the smallest lossless common type"). Use the existing implicit conversion rules; for example, `u8` and `u16` resolve to `u16`, `i8` and `u8` resolve to `i16`, and `i64` and `u64` have no lossless common integer type. Reject incompatible or ambiguous candidates and permit explicit type arguments. Infer only from call arguments, never the surrounding expected return type (2027-01-01 decision: "Infer from arguments only; require explicit T otherwise"). If an argument does not constrain a generic parameter, explicitly supply that type argument. For example, both integer bit operations and reusable arithmetic helpers such as `Min<T>` need this capability. Support both type and const generic parameters in function specializations (2027-01-01 decision: "Yes, type and const parameters (recommended)"). Infer fixed array lengths from argument types, not runtime values; repeated const parameters must agree. Cache specializations by declaration and concrete type and const arguments; do not generate every combination eagerly or add a special case for one SDK function. Validate generic bodies against their declared constraints independently of whether a call instantiates them (2027-01-01 decision: "Check generic definitions against constraints (recommended)"). For example, copyability alone does not permit arithmetic. Verify concrete ownership, layout, resource and constant bounds during specialization. Include free functions, nonvirtual methods, and virtual, abstract and override generic methods (2027-01-01 decision: "Include generic virtual methods too"). Overrides must preserve the generic arity, parameter kinds, constraints and substituted signature contract. For each demanded virtual specialization, specialize the matching reachable overrides and preserve the existing receiver dispatch semantics; do not introduce runtime generic arguments. The existing compiler has one function symbol per name, no overload resolution, and a per-source lowering cache, so generic specialization must preserve symbol identity and account for newly demanded specializations in that cache. The existing `u32` binding remains available until this general mechanism is implemented.
