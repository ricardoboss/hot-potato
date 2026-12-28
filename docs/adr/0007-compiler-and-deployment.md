# ADR 0007 — Incremental compiler and application deployment

- **Status:** Accepted (provisional)
- **Date:** 2026-12-27

## Context

The primary engineering metric is latency from a source edit to running changed code on the device, especially build and transfer time. Prefer complexity on the development host when it reduces that latency without unnecessary device overhead. Target a sub-ten-second feedback loop initially; measure rather than assume it. Firmware and native drivers should not change for normal Hot Potato application edits.

## Decision

### Compile and link on the host

- Keep the syntax AST independent of the semantic model. Bind declarations and check types, initialization, ownership, borrow lifetimes and transitive effects before emitting executable bytecode.
- Lower into a separate typed intermediate representation (IR) with typed local slots and control-flow blocks. Ownership transfers and cleanup are explicit, including on early exits. Do not require SSA in V1; it can be introduced as an optimization pass later. Preserve source locations through lowering and expose IR through the CLI.
- Independently cache compilation artifacts for Hot Potato modules and libraries. Recompile only affected code; track transitive semantic/interface/effect and generic-specialization dependencies so invalidation remains correct. Statically link one application bytecode image on the PC, independent of the resident firmware and its native bindings. Perform specialization and unused-code elimination as appropriate; no runtime dynamic linker for Hot Potato libraries in V1.
- Compile offline against a versioned target capability manifest containing native signatures, ABI and memory profile. Compare the connected device's actual capabilities, compatibility and available resources before transfer.
- Emit compact stack-based bytecode with indexed local-variable slots. Use the same portable Rust VM core on the host and ESP32, with test native bindings on the host and an ESP-IDF target adapter on the device.

### Deploy and run

- Debug builds support differential uploads. Start with binary copy/insert deltas: reconstruct a separate complete image, validate its SHA-256 fingerprint and bytecode, then atomically activate it. Keep the last confirmed image in the shared host session; a new session starts with a full upload. Skip identical images, fall back to a full image when a delta is no smaller or its base differs, and support --full as an explicit override. Stable function/type/constant identities are reserved for later component-level replacement. An invalid patch or failed compilation must leave the previous application running.
- Release builds use a compact fully linked image without hot-reload version machinery. Replace and restart the application without reflashing the resident runtime.
- Debug applications run from volatile RAM by default; allow developers to explicitly choose flash persistence for Debug as well. Release defaults to persistent flash and starts automatically on boot. Persistence is independent of hot-reload eligibility. A persistent upload must leave a valid bootable application image.
- Use USB serial as the first transport, with a binary framed protocol independent of the transport. Encode capabilities as tagged, length-delimited binary fields. Ignore unknown tags and handle missing optional features as unavailable. Reserve required fields for fundamental compatibility. Format text only for human-readable traces. Defer Wi-Fi deployment; the same logical protocol should be reusable. After differential uploads and before implementing event scheduling, introduce full-duplex messaging with correlated responses and unsolicited device notifications, including runtime faults. Retain HPD1 and evolve the unshipped framing directly. The shared PC session owns a FIFO request queue; the device executes requests serially while notifications can arrive independently. Nonzero correlation IDs route request outcomes to their callers; zero identifies unsolicited notifications. Successful full or differential deployments use one correlated ApplicationChanged message carrying the new SHA-256 fingerprint, delivered to the caller and broadcast to other watchers. Deployment failures are private to the requester. Runtime faults and future autonomous application crashes/output are broadcast live, without history or replay. Disconnect, request timeout or RuntimeStarted notification invalidates the session and cached image; never automatically replay an ambiguous operation.
- The main CLI manages connection, compilation, upload, local execution, device discovery and firmware flashing through one entry point. It negotiates the image format against explicitly advertised runtime capabilities before upload; an unrecognized capability response is rejected. Product provenance is distinct from bytecode compatibility. An opt-in decoded protocol trace streams requests and responses to stderr. A persistent development/watch command recompiles and uploads successful Debug changes automatically on save, keeps the connection open and reports source-linked runtime diagnostics. Compilation failures must not stop the running application. Once component lifecycle is implemented, watch defaults to component-preserving reload; --restart reinitializes all application components, and --restart-on-rude-edit automatically restarts for changes that cannot safely preserve state. Without that option, prompt for a restart interactively or report the rejected change; retain the old application until approved. Share one host-side serial session per port through a current-user local named pipe; runtime commands reuse active sessions or own an ad-hoc session. Serialize complete requests. Cache negotiated runtime capabilities for the physical connection lifetime and validate every image against them. Device setup reserves exclusive access and relies on the operating system to reject ports opened by other programs.

### Verification boundary

V1 assumes a trusted compiler and development host over USB. Check image/patch format, compatibility, section bounds, instruction operands, stack and native imports at load time before activation. Do not duplicate source-level ownership and effect analysis on the device. Required execution-time checks (including checked arithmetic, access bounds and runtime resource budgets) remain in the VM. Full semantic verification of arbitrary third-party bytecode is deferred; V1 is not an untrusted-code sandbox.

### Validation

Use the portable host VM for automated compiler-to-execution tests and native binding test doubles, and the actual ESP32 for deployment, timing and memory measurements. Inspect compilation stages and source-linked execution failures through the CLI. Benchmark cold build, incremental build, transfer, activation, total save-to-output latency and device overhead separately. Validate interrupted or rejected updates and verify normal application changes leave the native firmware intact.

## Open

IR instruction contracts, compilation artifact/cache format and invalidation implementation, linking and bytecode encodings, VM call frames and value layout, section layout/identity and relocation strategy, differential protocol framing and interruption recovery, flash allocation/commit mechanics, native ABI and manifest schemas, exact resource accounting and benchmark workloads. The first implementation milestone can use a small language subset; the full V1 language contract and component lifecycle still require implementation and tests.

## Implementation evidence

2026-12-27: Complete RAM-image upload and named scalar invocation are implemented with a [checksummed binary protocol](../deployment-protocol.md). The physical ESP32 accepted two different images without reflashing, and retained the previous image after invalid or incomplete transfers. Differential updates, component replacement and persistent deployment remain separate work.

2026-12-27: Watch mode compiles the saved source and uploads the complete RAM image over a persistent USB connection. On hardware, a saved scalar change returned 43 after 10 ms compile and upload (excluding the debounce and invocation); an invalid save preserved the 43 result. 2026-12-28: Watch, differential uploads, correlated messaging, restart detection and USB disconnection are verified on hardware. Multi-file projects and manifests are prioritized next, followed by a larger-program differential-upload benchmark, component lifecycle/event scheduling and state-aware reload, then native driver bindings. The project manifest format, source discovery and cross-file visibility remain open design questions.
