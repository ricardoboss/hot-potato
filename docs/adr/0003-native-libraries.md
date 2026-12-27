# ADR 0003 — Native library capabilities

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Decision

- The runtime manages the native libraries available to applications.
- Each app declares native capabilities through a manifest; the runtime advertises its installed capabilities and reports missing or incompatible requirements to the developer.
- Check compatibility before application activation. Missing native functionality can require a runtime rebuild/reflash.
- In v1, link native libraries into the resident runtime. Dynamic loading of native libraries is a v2 feature, not a prerequisite for bytecode hot reload.
- Expose typed functions and opaque resource handles rather than raw C++ pointers.
- Native bindings appear in ordinary source namespaces and use the same import syntax, types, ownership modes, effect contracts, and typed errors as application functions. Native dependencies and compatible versions are declared in the manifest, not in source-level package qualifiers. Exact namespaces and APIs remain open.

## Consequences

Normal application reloads are separate from rare firmware updates when native capabilities change. App-level code can use C++ libraries through a controlled binding boundary without depending on C++ object layout.

## Open

Manifest schema and version compatibility, how bindings are generated/registered, native ABI, handle lifetime/error semantics, asynchronous operations, and dynamic native loading mechanism. Exact library set and build/runtime implementation languages are not decided.
