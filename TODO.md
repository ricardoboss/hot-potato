# Open to-dos

## 1. Application lifecycle and event scheduling

- [ ] General inline multi-slot value layouts for structs and payload enums, including typed results.
- [ ] Implement component initialization hooks with typed failure reporting; release replaced instances before initialization.
- [ ] Source-level component-owned timers and typed events, explicit subscriptions, one-shot and periodic operation.
- [ ] Real autonomous timer dispatch on ESP32, including hot reload and fault handling.
- [ ] Child descriptions, immutable configuration, keys, declarative event wiring, and explicit rebuilds.
- [ ] Native worker jobs, typed completion events, cancellation, and cleanup.
- [ ] Per-application resource limits and runtime enforcement.
- [ ] Compiler diagnostics for proven or credible resource-limit violations.
- [ ] Watch hot reload, hot restart, and restart on rude edits.

## 2. Incremental compilation

- [ ] Cache independently compiled modules and source libraries.
- [ ] Track transitive semantic and generic-specialization dependencies.
- [ ] Validate cache integrity and invalidate affected compilation artifacts.
- [ ] Link cached artifacts without adding runtime overhead.
- [ ] Benchmark cold builds, unchanged builds, local changes, and dependency changes.

## 3. First public prerelease candidate

- [ ] Review and settle [provisional architecture decisions](docs/adr/provisional).
- [ ] Confirm the supported feature scope and known limitations.
- [ ] Verify the installer, CLI, firmware, and website examples from a clean installation.
- [ ] Verify lifecycle, timers, differential uploads, and incremental compilation end-to-end.
- [ ] Prepare versioned artifacts, integrity manifest, and release notes from the [changelog](CHANGELOG.md).

## 4. Core language and device SDK

- [ ] Classes, structs, enums, optional values, generic functions and types, ownership and borrow checking.
- [ ] Remaining effect analysis and enforcement.
- [ ] Floating-point, character, immutable strings, borrowed slices, arrays, and collections.
- [ ] Offline target capability manifests.
- [ ] GPIO, SPI, I²C, display drivers, flash, SD, power, and sleep APIs through native bindings.
- [ ] Complete an autonomous e-paper clock application.

## 5. Developer tooling and deployment

- [ ] Editor/IDE support: syntax highlighting, completion, diagnostics, symbol navigation, and manifest-based project/source/dependency model.
- [ ] IDE tooling integration: build/run, discover devices, upload, watch, protocol diagnostics, and debug the running application, runtime and device.
- [ ] Source debugger: breakpoints, stepping, stack and local inspection while the resident runtime remains responsive.
- [ ] Flash application storage and automatic startup.
- [ ] SDK/toolchain version selection and updates.
- [ ] Wi-Fi deployment, additional supported hosts and targets.
- [ ] Evaluate hardware SHA acceleration; add telemetry or heartbeats only when justified by concrete requirements.
