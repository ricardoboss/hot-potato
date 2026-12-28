# ADR 0014 — Remaining language and standard-library semantics

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Static types and deterministic ownership](../0004-language-memory.md).

## Settled constraints

Preserve the accepted syntax, numeric conversion, ownership, equality, generic specialization, named argument and explicit error-propagation rules. Strings are immutable UTF-8. Data ownership is deterministic, not garbage-collected.

## Decisions needed

- Finalize character representation, remaining IEEE edge cases, and exact string, span, array and list APIs.
- Finalize detailed semantics not fixed by the grammar baseline: remaining operator/literal/type, destructor, match/union, return/method and generic constraint edge cases; hash-based collection contracts.
- Distinguish V1 contracts from future inheritance, interfaces, self-type, captured callable and user-defined extension features.

## Acceptance criteria

- Approve the remaining observable semantics and library contracts as each feature enters scope.
- Validate the resulting parser, compiler, bytecode and runtime behavior with executable examples and negative diagnostics.
