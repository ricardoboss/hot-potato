# ADR 0003 — Native library capabilities

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Decision

- The runtime manages the native libraries available to applications.
- Each app declares native capabilities through a manifest; the runtime advertises its installed capabilities and reports missing or incompatible requirements to the developer.
- Compile offline against a versioned target capability manifest, compare it with the device before transfer, and check compatibility before application activation. Missing native functionality can require a runtime rebuild/reflash.
- In v1, link native libraries into the resident runtime. Dynamic loading of native libraries is a v2 feature, not a prerequisite for bytecode hot reload.
- Expose typed functions and opaque resource handles rather than raw C++ pointers.
- Native bindings appear in ordinary source namespaces and use the same import syntax, types, ownership modes, effect contracts, and typed errors as application functions. Native dependencies and compatible versions are declared in the manifest, not in source-level package qualifiers. Exact namespaces and APIs remain open.
- Bytecode declares native imports by qualified symbolic name and ABI signature. Resolve and verify them once at activation against the installed registry, then call by the resolved local index. Registry order is not a wire or bytecode compatibility contract. Reject missing or incompatible imports before replacing the running application. Decision (2026-12-28): "Symbolic imports, resolved at activation".
- A versioned machine-readable binding manifest is the single source of truth for native signatures, ownership and effect contracts. Generate typed SDK declarations and runtime registration from it. Decision (2026-12-28): "Generate both from a binding manifest".

## Consequences

Normal application reloads are separate from rare firmware updates when native capabilities change. App-level code can use C++ libraries through a controlled binding boundary without depending on C++ object layout.

## Open

Manifest schema and version compatibility, binding generation implementation, native ABI, handle lifetime/error semantics and dynamic native loading mechanism remain open. V1 blocking native jobs use the single-worker and completion contracts in the [application lifecycle ADR](0002-application-lifecycle.md). The runtime is Rust; C and C++ libraries can bind through a controlled C ABI (wrapping C++ implementation details). The host toolchain is C#.
