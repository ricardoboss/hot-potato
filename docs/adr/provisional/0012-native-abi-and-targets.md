# ADR 0012 — Native ABI, resources, and target manifests

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Native libraries](../0003-native-libraries.md), [Hardware abstraction](../0005-hardware-abstraction.md).

## Settled constraints

Generate SDK declarations and registrations from one versioned binding manifest. Resolve symbolic native imports with typed signatures and effects at activation. Keep native drivers inside the resident runtime, use safe HAL APIs where available, and isolate unavoidable FFI. Target-independent code does not need a selected target.

External bindings that need runtime-managed services receive a restricted runtime context; native resource operations are not dedicated timer-specific VM instructions. The context carries the owning component identity, monotonic time and access to bounded managed resource operations, without exposing pointers or scheduler internals to Hot Potato code. Decision (2026-12-28): "Restricted context for external bindings".

Decision (2026-12-29): "Wi-Fi + HTTP(S) client first (recommended)". The first networking SDK supports Wi-Fi connectivity and bounded HTTP(S) request/response jobs using the existing native worker. Raw TCP/UDP socket APIs and Wi-Fi deployment are deferred. HTTPS must validate the server certificate. The precise request/response API remains to be decided.

Decision (2026-12-29): "Device-owned Wi-Fi configuration (recommended)". Provision credentials through the device CLI, separately from application source and bytecode. The resident runtime owns connectivity across application replacement; application code cannot read saved credentials. Credentials must not enter upload traces or diagnostics.

The portable deployment runtime now accepts an immutable target binding table alongside core bindings, rejecting duplicate symbolic names. Capability advertisement and full, restart, and differential activation use the same registry. The compiler-to-VM regression verifies these paths; the ESP32 cross-build passes. Offline target manifests and actual platform drivers remain open.

## Decisions needed

- Extend the scalar ABI to aggregate values, typed results, opaque resource handles, and borrow/ownership lifetimes; implement restricted contextual runtime services.
- Specify manifest schema evolution and capability/ABI compatibility for target-specific driver APIs.
- Specify per-board capabilities, resource and pin mappings, explicitly supported peripherals, and admission criteria for new devices.
- Define hardware rendering and partial-redraw API boundaries based on the e-paper application.

## Acceptance criteria

- Approve ABI ownership, error, and compatibility contracts and manifest schema.
- Verify generated declarations against native registration, capability resolution, and a real target-specific driver including failure and resource cleanup.
- Dynamic native loading remains deferred outside V1.
