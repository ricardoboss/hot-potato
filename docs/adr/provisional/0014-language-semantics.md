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

Decision: "Yeah, I like it. Let's implement that." Keep `return` as a function exit; `yield` supplies the nearest expression block's value without leaving the function. Support block-bodied match arms and value-producing conditional blocks with `yield`. Explore `return do { _ = try Foo(); yield try Bar(); } match { Ok(value) => value, Error(FooError) => false, Error(BarError) => CleanupAndFail(), };` as the typed recovery expression. `try` in the `do` block routes its typed failure into that block's outcome, and match exhaustiveness checks all possible concrete errors. No exceptions or stack unwinding; VM faults remain diagnostics. Settle the exact representation of heterogeneous error outcomes, nested scope control flow, and deterministic cleanup (`finally` or scope-based defer) before implementation. This is not supported syntax yet.

Decision (2026-12-31): "I'd say any branch in the match block is required if it has a value because something needs to happen to the value". A void-valued do-match may be an expression statement; payload-free success may omit its arm, but every possible error and every value-bearing outcome must be explicitly handled. Void arms may contain effects without yield.
