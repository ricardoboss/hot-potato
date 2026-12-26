# ADR 0003 — Native library capabilities

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Decision

- The runtime manages the native libraries available to applications.
- Each app declares native capabilities through a manifest; the runtime advertises its installed capabilities and reports missing or incompatible requirements to the developer.
- Check compatibility before application activation. Missing native functionality can require a runtime rebuild/reflash.
- In v1, link native libraries into the resident runtime. Dynamic loading of native libraries is a v2 feature, not a prerequisite for bytecode hot reload.
- Expose typed functions and opaque resource handles rather than raw C++ pointers.

Ricardo: “the runtime ... manages all of that and also the available libraries that the app can use.”
On dynamic native loading: “that's a version two feature, I'd say.”

## Consequences

Normal application reloads are separate from rare firmware updates when native capabilities change. App-level code can use C++ libraries through a controlled binding boundary without depending on C++ object layout.

## Open

Manifest schema and version compatibility, how bindings are generated/registered, native ABI, handle lifetime/error semantics, asynchronous operations, and dynamic native loading mechanism. Exact library set and build/runtime implementation languages are not decided.
