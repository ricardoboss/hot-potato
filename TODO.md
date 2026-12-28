# Open to-dos

## 1. Application lifecycle and event scheduling

- [ ] Extend immutable component configuration to owned values; extend declarative event wiring beyond inline values and one connected handler per output; implement typed parent child-failure handlers.
- [ ] Enforce borrowing, moves, and deterministic cleanup for event payloads and native job inputs and results.
- [ ] Native worker jobs, typed completion events, cancellation, and cleanup.
- [ ] Per-application resource limits and runtime enforcement.
- [ ] Compiler diagnostics for proven or credible resource-limit violations.
- [ ] Watch restart on rude edits and interactive restart approval.
- [ ] Protected component lifecycle and rebuild methods; reject application-global calls to internal rebuild primitives.
- [ ] Distinguish invalid expression statements from unknown identifiers and unsupported whole-description value access.

## 2. Zed syntax highlighting

- [ ] Provide Hot Potato syntax highlighting in Zed before incremental compilation.

## 3. Incremental compilation

- [ ] Cache independently compiled modules and source libraries.
- [ ] Track transitive semantic and generic-specialization dependencies.
- [ ] Validate cache integrity and invalidate affected compilation artifacts.
- [ ] Link cached artifacts without adding runtime overhead.
- [ ] Benchmark cold builds, unchanged builds, local changes, and dependency changes.

## 4. First public prerelease candidate

- [ ] Review and settle [provisional architecture decisions](docs/adr/provisional).
- [ ] Confirm the supported feature scope and known limitations, including a usable basic native SDK.
- [ ] Implement and verify the agreed basic native SDK before public prerelease.
- [ ] Verify the installer, CLI, firmware, and website examples from a clean installation.
- [ ] Verify lifecycle, timers, differential uploads, and incremental compilation end-to-end.
- [ ] Prepare versioned artifacts, integrity manifest, and release notes from the [changelog](CHANGELOG.md).

## 5. Core language and device SDK

- [ ] Classes, structs, enums, optional values, generic functions and types; extend ownership and borrow checking to classes, collections, and native resource handles before expanding the device SDK.
- [ ] Component state auto-properties with asymmetric accessor visibility, including public getters and private setters; debugger access to readable properties.
- [ ] Remaining effect analysis and enforcement.
- [ ] Floating-point, character, immutable strings, borrowed slices, arrays, and collections.
- [ ] Offline target capability manifests.
- [ ] GPIO, SPI, I²C, display drivers, flash, SD, power, and sleep APIs through native bindings.
- [ ] Complete an autonomous e-paper clock application.

## 6. Developer tooling and deployment

- [ ] Editor/IDE support: syntax highlighting, completion, diagnostics, symbol navigation, and manifest-based project/source/dependency model.
- [ ] IDE tooling integration: build/run, discover devices, upload, watch, protocol diagnostics, and debug the running application, runtime and device.
- [ ] Source debugger: breakpoints, stepping, stack and local inspection while the resident runtime remains responsive.
- [ ] Measure and expose stack high-water and heap headroom through safe target APIs; symbolize native panic addresses using the matching firmware debug artifacts.
- [ ] Flash application storage and automatic startup.
- [ ] SDK/toolchain version selection and updates.
- [ ] Wi-Fi deployment, additional supported hosts and targets.
- [ ] Evaluate hardware SHA acceleration; add telemetry or heartbeats only when justified by concrete requirements.
