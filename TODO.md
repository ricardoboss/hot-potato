# Open to-dos

## First public prerelease priorities

Scope decision (2026-12-29): "Defer it and prioritize shipping", then "No wait, finish the in-flight work first". Defer the remaining lifecycle refinements and broader language/tooling work. The initial SDK must support an autonomous e-paper clock workflow. Only ownership and language functionality necessary for that workflow is a prerelease prerequisite.

## 1. Release deployment stack safety

- [ ] Resolve the ESP32 stack-canary fault when replacing a near-limit Debug image with a Release application containing child timer initializers; verify guarded activation and recovery on hardware at the advertised component depth.

## 2. Shared language server

- [ ] Implement a standard editor-independent LSP server before expanding the native SDK, with live compiler diagnostics and context-aware suggestions for locals, members, imported types and incomplete source.
- [ ] Settle the shared language-intelligence design in the [editor ADR](docs/adr/provisional/0018-editor-and-debugger-integration.md); verify on a real Hot Potato project.

## 3. Basic native SDK and public prerelease

- [ ] Settle release-scope [provisional architecture decisions](docs/adr/provisional) and confirm exact SDK APIs and known limitations.
- [ ] Implement the minimal string/buffer and ownership support needed for native SDK APIs.
- [ ] Implement and verify time, networking/server fetch and e-paper display control through native bindings; reuse the existing timer/event/job foundation.
- [ ] Verify autonomous timer-triggered server fetch, rendering, display refresh and graceful failure on the target device.
- [ ] Verify the installer, CLI, firmware, and website examples from a clean installation.
- [ ] Verify lifecycle, timers, differential uploads, incremental compilation, and both Debug and Release builds end-to-end.
- [ ] Prepare versioned artifacts, integrity manifest, and release notes from the [changelog](CHANGELOG.md).

## Deferred work

## 4. Application lifecycle and event scheduling refinements

- [ ] Extend immutable component configuration to owned values; extend initialization failure callbacks to payload-carrying error enums.
- [ ] Extend event and job payloads to general classes and native resources as their ownership is implemented, beyond the basic SDK requirements.
- [ ] Refine static resource-limit diagnostics across control flow, call depth, and event rates.
- [ ] Extend interactive watch restart approval to other rude edits.

## 5. Core language and device SDK

- [ ] Classes, structs, enums, optional values, generic functions and types; extend ownership and borrow checking to general classes, collections, and native resource handles beyond the basic SDK.
- [ ] Component state auto-properties with asymmetric accessor visibility, including public getters and private setters; debugger access to readable properties.
- [ ] Remaining effect analysis and enforcement.
- [ ] Floating-point, character, immutable strings, borrowed slices, arrays, and collections.
- [ ] Offline target capability manifests.
- [ ] GPIO, SPI, I²C, display drivers, flash, SD, power, and sleep APIs through native bindings.

## 6. Developer tooling and deployment

- [ ] Extend editor/IDE support with symbol navigation and richer manifest-based project/source/dependency presentation.
- [ ] IDE tooling integration: build/run, discover devices, upload, watch, protocol diagnostics, and debug the running application, runtime and device.
- [ ] Source debugger: breakpoints, stepping, stack and local inspection while the resident runtime remains responsive.
- [ ] Measure and expose stack high-water and heap headroom through safe target APIs; symbolize native panic addresses using the matching firmware debug artifacts.
- [ ] Release-only bytecode optimization and compact final images; benchmark size, speed, and semantic equivalence with Debug.
- [ ] Flash application storage and automatic startup.
- [ ] SDK/toolchain version selection and updates.
- [ ] Wi-Fi deployment, additional supported hosts and targets.
- [ ] Evaluate hardware SHA acceleration; add telemetry or heartbeats only when justified by concrete requirements.
