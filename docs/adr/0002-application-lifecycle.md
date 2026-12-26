# ADR 0002 — Single event-driven application and hot reload

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Decision

- One active application lives on the chip in v1, and multiple concurrent applications are not currently planned for v2.
- Applications declare event hooks. The runtime manages scheduling and dispatch, native resources, and sleep.
- Application code describes behavior as a function of state and events, and derives its UI from state. The runtime owns the persisted-in-memory app state.
- Reload replaces the application behavior at a safe boundary without rebooting the runtime. Compatible state is retained; incompatible state is discarded and the new application starts with initial state.
- No explicit state migrations in v1.

Ricardo: “the app itself just declares how to handle any given state and hot reloads just replace the function, but the state is kept.”
Ricardo: “If the state is incompatible with the new app that was uploaded, just uh... throw it away and restart.”

## Consequences

Inspired by Flutter's separation of state and UI, and event-driven UI models. Application code does not own an infinite main loop. A failed or incompatible native dependency check must not activate a new application. Schema identity/compatibility and safe replacement need a concrete implementation; arbitrary state objects cannot be blindly reinterpreted.

## Open

Exact event types, state layout and schema compatibility algorithm; state retention across deep sleep or power loss; async native calls in flight during a reload; rendering API and partial redraws. No requirement for Flutter compatibility, a widget tree, or a full diffing algorithm has been decided.
