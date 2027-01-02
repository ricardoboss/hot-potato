# ADR 0015 — Ownership, effect proofs, and fault cleanup

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Ownership](../0004-language-memory.md), [Function effects](../0006-function-effects.md), [Application lifecycle](../0002-application-lifecycle.md).

## Settled constraints

Explicit effects are proof obligations. Infer guarantees when possible and conservatively reject unproven requirements. Enforce last-use ownership and borrow lifetimes, deterministic cleanup, callback budgets and application fault isolation.

Implement borrowing and move semantics for event payloads and native job inputs/results during the lifecycle milestone. Extend the same protections to ordinary classes, collections and native resource handles before broadening the device SDK. Order confirmed 2026-12-28.

## Current baseline (2027-01-02)

Compiler ownership analysis supports explicit moves, inferred readonly/mutable call borrows, disjoint inline fields and statically known array-element moves, conservative variable-index array borrows, borrowed/consuming matches and typed cleanup. Event and native-job list/string payload transfers, worker reservation/cancellation and fault cleanup have portable regressions. Pure, ReadOnly and NoAlloc guarantees and transitive MayBlock are inferred; trusted native contracts and explicit public/virtual boundary obligations remain. Editor inspections remove independently proved redundant private annotations. NonBlocking is not an attribute or bytecode effect. See [ADR 0006](../0006-function-effects.md), FunctionEffectTests, ListOwnershipTests, FixedArrayTests and runtime compiler-to-VM regressions.

## Decisions needed

- Extend lifetime/escape, reborrowing and returned-reference proofs to general classes, owned configuration/state, borrowed slices and native resource handles.
- Complete proof/inference coverage for recursion, generic specialization, indirect callables, implicit construction/destruction, deterministic failure and native lifetime/effect contracts.
- Define accounting and deterministic cleanup for nested owners and fault-time resource recovery; coordinate static resource bounds with [ADR 0011](0011-lifecycle-sdk-and-limits.md).
- Consider user-defined effect attributes only if a concrete unmet contract requires them.

## Acceptance criteria

- Positive/negative regressions across general owner layouts, aliasing, effects, resource bounds, partial moves and runtime fault cleanup; preserve existing safety contracts.
