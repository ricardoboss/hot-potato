# ADR 0012 — Native ABI, resources, and target manifests

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Native libraries](../0003-native-libraries.md), [Hardware abstraction](../0005-hardware-abstraction.md).

## Settled constraints

Generate SDK declarations and registrations from one versioned binding manifest. Resolve symbolic native imports with typed signatures and effects at activation. Keep native drivers inside the resident runtime, use safe HAL APIs where available, and isolate unavoidable FFI. Target-independent code does not need a selected target.

## Decisions needed

- Extend the scalar ABI to aggregate values, typed results, opaque resource handles, borrow/ownership lifetimes and contextual runtime services.
- Specify manifest schema evolution and capability/ABI compatibility for target-specific driver APIs.
- Specify per-board capabilities, resource and pin mappings, explicitly supported peripherals, and admission criteria for new devices.
- Define hardware rendering and partial-redraw API boundaries based on the e-paper application.

## Acceptance criteria

- Approve ABI ownership, error, and compatibility contracts and manifest schema.
- Verify generated declarations against native registration, capability resolution, and a real target-specific driver including failure and resource cleanup.
- Dynamic native loading remains deferred outside V1.
