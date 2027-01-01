# ADR 0003 — Native library capabilities

- **Status:** Accepted
- **Date:** 2026-12-26

## Decision

- The runtime manages the native libraries available to applications.
- Each app declares native capabilities through a manifest; the runtime advertises its installed capabilities and reports missing or incompatible requirements to the developer.
- Compile offline against a versioned target capability manifest, compare it with the device before transfer, and check compatibility before application activation. Missing native functionality can require a runtime rebuild/reflash.
- In v1, link native libraries into the resident runtime. Dynamic loading of native libraries is a v2 feature, not a prerequisite for bytecode hot reload.
- Expose typed functions and opaque resource handles rather than raw C++ pointers.
- Native bindings appear in ordinary source namespaces and use the same import syntax, types, ownership modes, effect contracts, and typed errors as application functions. Native dependencies and compatible versions are declared in the manifest, not in source-level package qualifiers. Exact namespaces and APIs remain open.
- Bytecode declares native imports by qualified symbolic name and ABI signature. Resolve and verify them once at activation against the installed registry, then call by the resolved local index. Registry order is not a wire or bytecode compatibility contract. Reject missing or incompatible imports before replacing the running application. Decision (2026-12-28): "Symbolic imports, resolved at activation".
- Generated SDK declarations use the `external` keyword and terminate with a semicolon instead of a function body. Ordinary functions require a body. Effect and ownership attributes remain separate. Decision (2026-12-28): "external".
- A versioned machine-readable binding manifest is the single source of truth for native signatures, ownership and effect contracts. Generate typed SDK declarations and runtime registration from it. Decision (2026-12-28): "Generate both from a binding manifest".

- Decision (2026-12-30): "General safe nonblocking owned/borrowed bindings (recommended)". Nonblocking native functions use a restricted value context with verified per-slot move, read-only borrow, and mutable borrow access. Match those access modes as part of the native signature before transfer and activation. Transfer owned allocations without copying, reject incompatible or aliased access, and charge new objects to the same application budget. Blocking owned operations remain native jobs with detached allocations.

## Consequences

Normal application reloads are separate from rare firmware updates when native capabilities change. App-level code can use C++ libraries through a controlled binding boundary without depending on C++ object layout.

## Implementation status (2026-12-28)

The compiler embeds generated bodyless SDK declarations, emits referenced bindings by symbolic name and typed parameter and return layouts, and rejects declarations outside trusted SDK metadata. The runtime resolves registered bindings during activation, retains them across invocations, and advertises scalar signatures in capability tag 5 and extended contextual or multi-word signatures in tag 6. The uploader checks these before transfer. The original `Core.Bits.LeadingZeroCount` native binding demonstrated this path; the generic implementation now lives entirely in the SDK. The timer SDK exercises component-scoped resource handles, typed results and restricted runtime context. Target-specific binding manifests and worker jobs remain implementation tasks.

Decision (2026-12-30): "2. Hot Potato drawing linked into each app (recommended)". Keep hardware access and bounded generic memory primitives in resident native code; prefer ordinary SDK source for rendering, formatting and other application algorithms. SDK implementation code is statically linked into each image and can hot reload with the application. SDK source package versioning is prioritized separately from shared device bytecode library loading.

## Further decisions

Further ABI, handle, error, target-manifest and device support decisions are tracked in [ADR 0012](provisional/0012-native-abi-and-targets.md). V1 blocking native jobs use the single-worker and completion contracts in [application lifecycle](0002-application-lifecycle.md). The runtime is Rust; C and C++ libraries can bind through a controlled C ABI (wrapping C++ implementation details). The host toolchain is C#.
