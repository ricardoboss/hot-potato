# ADR 0011 — Lifecycle SDK and resource contracts

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Application lifecycle](../0002-application-lifecycle.md).

## Settled constraints

Explicit typed component descriptions and event subscriptions, component-owned timers, ranked nonblocking dispatch, bounded admission, typed failures, and deterministic cleanup. Replaced instances release resources before initialization of their replacements.

`[Initialize, NonBlocking]` marks one parameterless component instance method. Initializers return `Result<void, E>` with an application-specific typed error enum E, not a required common runtime initialization error. Report the actual error type and case on failure. Decision (2026-12-28): "Application-specific typed error enum".

## Decisions needed

- Finalize lifecycle attribute names and signatures for child descriptions, rebuilds, and parent failure handlers.
- Finalize immutable configuration/key/connection types and the public Timer, Event<T>, and job APIs, including resource handles, callback binding and typed errors.
- Define manifest resource-limit fields, advertised limits, measured defaults, and accounting rules for queue, timer, job, and execution budgets.
- Resolve any remaining code-identity and dependency-granularity cases revealed by real component trees.

## Acceptance criteria

- Approve the source and SDK contracts and resource-limit model.
- Verify initialization failures and timer/queue admission, component reconciliation, retained callbacks, and autonomous timer dispatch on real hardware.
