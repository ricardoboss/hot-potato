# ADR 0015 — Ownership, effect proofs, and fault cleanup

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Ownership](../0004-language-memory.md), [Function effects](../0006-function-effects.md), [Application lifecycle](../0002-application-lifecycle.md).

## Settled constraints

Explicit effects are proof obligations. Infer guarantees when possible and conservatively reject unproven requirements. Enforce last-use ownership and borrow lifetimes, deterministic cleanup, callback budgets and application fault isolation.

Implement borrowing and move semantics for event payloads and native job inputs/results during the lifecycle milestone. Extend the same protections to ordinary classes, collections and native resource handles before broadening the device SDK. Order confirmed 2026-12-28.

## Decisions needed

- Define detailed lifetime inference, disjoint access, reborrowing and returned-reference proof rules.
- Define proof and inference strategy for recursion, generic specialization, indirect callable effects, deterministic failure, and native effect/lifetime contracts.
- Establish allocation accounting, compile-time resource-bound heuristics, cleanup order and fault-time recovery of owned native resources.
- Decide whether any extensible user-defined effect attributes are needed.

## Acceptance criteria

- Approve the proof scope and fault cleanup contract without weakening accepted semantics.
- Reproduce ownership, aliasing, effects, resource-limit and fault cases with positive and negative regression tests.
