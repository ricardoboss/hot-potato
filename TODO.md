# Open to-dos

## First public prerelease priorities

Scope decision (2026-12-29): "Defer it and prioritize shipping", then "No wait, finish the in-flight work first". Defer the remaining lifecycle refinements and broader language/tooling work. The initial SDK must support an autonomous e-paper clock workflow. Only ownership and language functionality necessary for that workflow is a prerelease prerequisite.

## 1. Basic native SDK and public prerelease

- [ ] Settle release-scope [provisional architecture decisions](docs/adr/provisional) and confirm exact SDK APIs and known limitations.
- [ ] Complete remaining text and byte-buffer helpers needed by the concrete initial native SDK (owned immutable UTF-8 strings and byte lists are implemented).
- [ ] Verify RTC retention through warm device reset and loss of power (NTP, calendar conversion, RTC holdover and recovery verified on hardware).
- [ ] Verify autonomous timer-triggered server fetch, rendering, display refresh and graceful failure on the target device.
- [ ] Versioned SDK source libraries: package version selection, compatibility with firmware bindings and reproducible dependency resolution; evaluate shared on-device bytecode storage separately. Priority decision (2026-12-30): "I want to make sure we get to versioned SDK libraries sooner rather than later."
- [ ] Verify the installer, CLI, firmware, and website examples from a clean installation.
- [ ] Verify lifecycle, timers, differential uploads, incremental compilation, and both Debug and Release builds end-to-end.
- [ ] Prepare versioned artifacts, integrity manifest, third-party license/provenance review (including panel calibration data), and release notes from the [changelog](CHANGELOG.md).

## Next package gate (2026-12-31)

- [x] Implement short-circuit `&&` and `||` with chaining and normal precedence.
- [ ] Compiler-backed Rename Symbol and Find All References across resolved project symbols (including open unsaved files).
- [ ] Prevent object-budget exhaustion when hot reload replaces a component whose native job still owns its old canvas or other owned payload. Reproduced by starting a present job, replacing a 4×4 rectangle with 6×6, then drawing before the old canvas returns.
- [ ] Support typed multi-word values in named invocation results, including structured `Result<T, E>` and struct values, without exposing opaque handles or leaking owned payloads.
- [ ] Keep the three newest successful generated release archives; prune older archives only after packaging succeeds.

## Deferred work

## 2. Application lifecycle and event scheduling refinements

- [ ] Extend immutable component configuration to owned values; extend initialization failure callbacks to payload-carrying error enums.
- [ ] Support owned component state fields so reusable canvases and buffers can be retained between separate timer callbacks.
- [ ] Extend event and job payloads to general classes and native resources as their ownership is implemented, beyond the basic SDK requirements.
- [ ] Refine static resource-limit diagnostics across control flow, call depth, and event rates.
- [ ] Extend interactive watch restart approval to other rude edits.

## 3. Core language and device SDK

- [ ] Classes, structs, enums, optional values, generic functions and types; extend ownership and borrow checking to general classes, collections, and native resource handles beyond the basic SDK.
- [ ] Component state auto-properties with asymmetric accessor visibility, including public getters and private setters; debugger access to readable properties.
- [ ] Scoped expression blocks and `yield` for multiline match arms, conditional expressions and typed `do { ... } match { ... }` recovery. Settle the precise inferred outcome representation and cleanup semantics.
- [ ] Infer borrowed and mutable-borrowed arguments from the resolved callee parameter; retain explicit `move` and explicit borrow expressions for local bindings. Provide LSP inlay hints for inferred mutable borrows.
- [ ] Remaining effect analysis and enforcement.
- [ ] Floating-point, character, immutable strings, borrowed slices, arrays, and collections.
- [ ] Expand bundled target manifests with additional supported boards and capabilities.
- [ ] GPIO, SPI, I²C, display drivers, flash, SD, power, and sleep APIs through native bindings.

## 4. Developer tooling and deployment

- [ ] Extend editor/IDE support with symbol navigation and richer manifest-based project/source/dependency presentation.
- [ ] IDE tooling integration: build/run, discover devices, upload, watch, protocol diagnostics, and debug the running application, runtime and device.
- [ ] Source debugger: breakpoints, stepping, stack and local inspection while the resident runtime remains responsive.
- [ ] Measure and expose stack high-water and heap headroom through safe target APIs; symbolize native panic addresses using the matching firmware debug artifacts.
- [ ] Release-only bytecode optimization and compact final images; benchmark size, speed, and semantic equivalence with Debug.
- [ ] HTTPS with certificate validation, raw TCP/UDP sockets, Wi-Fi deployment, additional supported hosts and targets.
- [ ] Evaluate hardware SHA acceleration; add telemetry or heartbeats only when justified by concrete requirements.
