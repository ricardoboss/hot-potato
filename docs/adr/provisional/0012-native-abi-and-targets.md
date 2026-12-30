# ADR 0012 — Native ABI, resources, and target manifests

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Native libraries](../0003-native-libraries.md), [Hardware abstraction](../0005-hardware-abstraction.md).

## Settled constraints

Generate SDK declarations and registrations from one versioned binding manifest. Resolve symbolic native imports with typed signatures and effects at activation. Keep native drivers inside the resident runtime, use safe HAL APIs where available, and isolate unavoidable FFI. Target-independent code does not need a selected target.

External bindings that need runtime-managed services receive a restricted runtime context; native resource operations are not dedicated timer-specific VM instructions. The context carries the owning component identity, monotonic time and access to bounded managed resource operations, without exposing pointers or scheduler internals to Hot Potato code. Decision (2026-12-28): "Restricted context for external bindings".

Decision (2026-12-29): "Wi-Fi + HTTP(S) client first (recommended)". The networking SDK supports Wi-Fi connectivity and bounded HTTP request/response jobs using the existing native worker. Raw TCP/UDP socket APIs and Wi-Fi deployment are deferred. HTTPS must validate the server certificate. Decision (2026-12-29): "Bounded GET first (recommended)". A typed owned GET request contains URL, timeout and maximum response bytes. A successful response contains the HTTP status and an owned byte list; transport, budget, timeout and invalid-request failures use typed errors. Non-success HTTP status codes remain responses, not VM faults. Other HTTP methods, custom headers and request bodies are deferred. The worker reserves the requested maximum response bytes before network I/O; it returns an error rather than truncated success on oversized responses, and does not follow redirects automatically. Timeouts apply to native socket operations and elapsed time is checked between calls (no preemption). When HTTPS is implemented, it must verify the server certificate and use a valid device clock.

Decision (2026-12-29): "Device-owned Wi-Fi configuration (recommended)". Provision credentials through the device CLI, separately from application source and bytecode. The resident runtime owns connectivity across application replacement; application code cannot read saved credentials. Credentials must not enter upload traces or diagnostics.

Decision (2026-12-29): "Persist in device NVS (recommended)". Store the configuration in device-owned non-volatile storage, not app images, and reconnect on boot. Obtain passwords through a masked local CLI prompt, not command-line arguments. Current development flash is unencrypted; encrypted storage remains a separate release/security decision.

The portable deployment runtime now accepts an immutable target binding table alongside core bindings, rejecting duplicate symbolic names. Capability advertisement and full, restart, and differential activation use the same registry. The compiler-to-VM regression verifies these paths; the ESP32 cross-build passes. Actual platform drivers remain open.

Decision (2026-12-29): "Bundle supported target manifests with SDK (recommended)". The active SDK embeds the manifests for supported boards and their generated declarations for offline checking. A target selected in the project manifest or by the CLI determines which declarations are available; target-independent projects see only core declarations. The binding catalog generates each target manifest, its SDK declarations, and the platform registration. Projects can select a target in `[project].target` or with `--target`; the selected declarations participate in the IR cache key, project watch and language-server analysis. The initial board is bundled; a test-only target fixture verifies compile-time visibility and runtime activation.

Decision (2026-12-30): "Yeah we only need HTTP client structures." The size-optimized firmware uses station-mode Wi-Fi and client-only TLS, not SoftAP, enterprise Wi-Fi, or TLS server functionality. Keep on-device panic/backtrace reporting while moving symbolization to host tooling. The size-optimized client-only HTTPS experiment produced a 1,069,344-byte application image, versus 1,346,752 bytes before optimization. A separate HTTP-only experiment with the CA bundle and HTTPS disabled produced 997,360 bytes; the shared ESP-IDF TCP transport still linked the TLS backend. Decision (2026-12-30): "I don't need HTTPS" for the initial SDK. Support plain HTTP on a trusted local network first; defer HTTPS with certificate validation to later work. An isolated safe Rust TCP HTTP client with TLS disabled cross-built successfully at 927,824 bytes (906.1 KiB), leaving 120,752 bytes in the existing 1 MiB factory partition. It saves 69,536 bytes over ESP-IDF HTTP-only; four host loopback regressions passed. Initial prototype decision (2026-12-30): "Adopt Rust HTTP client (recommended)". Use safe Rust TCP sockets over ESP-IDF TCP/IP instead of ESP-IDF HTTP/TLS. Keep bounded framing, typed errors, and timeouts; do not implement features without concrete requirements. Comparison (2026-12-30): with identical optimized firmware settings and TLS disabled, minreq 3.0.0 produced 943,424 bytes and ureq 3.6.0 produced 1,093,248 bytes. Both passed the four shared host loopback regressions. Minreq is 15,600 bytes larger than the prototype and its native timeout is only configurable in seconds. Ureq is 165,424 bytes larger. Decision (2026-12-30): "Yeah, yeah, let's go with it". Select minreq over a bespoke HTTP implementation: the 15 KiB increase is acceptable for the reduced maintenance burden. Use explicit timeout seconds (1–60); a u8 timeout in the symbolic binding signature prevents old millisecond images from activating against the changed contract. Wrap library errors and enforce the existing response budget and no-redirect contract. The integrated minreq firmware cross-build measured 945,360 bytes (923.2 KiB), including the URL, framing and size guards. The fixed 4 MiB flash layout is recorded in [persistent deployment](0016-persistent-deployment-and-power.md).

## Decisions needed

- Extend the scalar ABI to aggregate values, typed results, opaque resource handles, and borrow/ownership lifetimes; implement restricted contextual runtime services.
- Specify manifest schema evolution and capability/ABI compatibility for target-specific driver APIs.
- Specify per-board capabilities, resource and pin mappings, explicitly supported peripherals, and admission criteria for new devices.
- Define hardware rendering and partial-redraw API boundaries based on the e-paper application.

## Acceptance criteria

- Approve ABI ownership, error, and compatibility contracts and manifest schema.
- Verify generated declarations against native registration, capability resolution, and a real target-specific driver including failure and resource cleanup.
- Dynamic native loading remains deferred outside V1.
