# Open to-dos

## First public release priorities

After Alpha 49, focus on first-release readiness: clean installation, fast feedback, intuitive tooling, progressive tutorials, and website polish. Defer feature expansion.

The initial SDK must support an autonomous e-paper clock workflow. Limit remaining ownership and language work to concrete release blockers.

## 1. Basic native SDK and public prerelease

- [ ] Settle release-scope [provisional architecture decisions](docs/adr/provisional) and confirm exact SDK APIs and known limitations.
- [ ] Complete remaining text and byte-buffer helpers needed by the concrete initial native SDK (owned immutable UTF-8 strings and byte lists are implemented).
- [ ] Verify RTC retention through warm device reset and loss of power (NTP, calendar conversion, RTC holdover and recovery verified on hardware).
- [ ] Verify autonomous timer-triggered server fetch, rendering, display refresh and graceful failure on the target device.
- [ ] Verify the release-candidate firmware and website examples. Clean offline Windows Sandbox installation and first-user CLI workflow passed; rerun the acceptance test for the published bundle.
- [ ] Verify lifecycle, timers, differential uploads, incremental compilation, and both Debug and Release builds end-to-end.
- [ ] Prepare versioned artifacts, integrity manifest, third-party notices, and release notes from the [changelog](CHANGELOG.md).

## Deferred work

### 0.1.1 platform support

- [ ] Support the CLI and local VM on Linux x64, with a usable Linux release package and CI workflows that execute on both Linux and Windows.
- [ ] Tentatively include Debian on Raspberry Pi 2 (ARMv7/armhf) and Raspberry Pi 4 (ARM64/arm64); confirm toolchain, package and hardware acceptance before committing to the release scope.

### 0.1.1 investigations

- [ ] Generalize `Core.Bits.LeadingZeroCount` to numeric types; investigate inferred generic arguments and the `numeric` constraint. Define floating-point semantics before expanding the API.
- [ ] Investigate a Markdown discovery convention for namespace and project documentation, shared by generated references and editor tooling.

## 2. Application lifecycle and event scheduling refinements

- [ ] Extend immutable component configuration to owned values; extend initialization failure callbacks to payload-carrying error enums.
- [ ] Support owned component state fields so reusable canvases and buffers can be retained between separate timer callbacks.
- [ ] Extend event and job payloads to general classes and native resources as their ownership is implemented, beyond the basic SDK requirements.
- [ ] Refine static resource-limit diagnostics across control flow, call depth, and event rates.
- [ ] Extend interactive watch restart approval to other rude edits.

## 3. Core language and device SDK

- [ ] Classes, structs, enums, optional values, generic functions and types; extend ownership and borrow checking to general classes, collections, and native resource handles beyond the basic SDK.
- [ ] Remaining effect analysis and enforcement.
- [ ] Floating-point, character, immutable strings, borrowed slices, arrays, and collections.
- [ ] Expand bundled target manifests with additional supported boards and capabilities.
- [ ] GPIO, SPI, I²C, display drivers, flash, SD, power, and sleep APIs through native bindings.

## 4. Developer tooling and deployment

- [ ] Check for newer CLI releases on GitHub, respecting the configured prerelease policy; never install updates silently.

- [ ] Extend editor/IDE support with symbol navigation and richer manifest-based project/source/dependency presentation.
- [ ] IDE tooling integration: build/run, discover devices, upload, watch, protocol diagnostics, and debug the running application, runtime and device.
- [ ] Source debugger: breakpoints, stepping, stack and local inspection while the resident runtime remains responsive.
- [ ] Measure and expose stack high-water and heap headroom through safe target APIs; symbolize native panic addresses using the matching firmware debug artifacts.
- [ ] Release-only bytecode optimization and compact final images; benchmark size, speed, and semantic equivalence with Debug.
- [ ] HTTPS with certificate validation, raw TCP/UDP sockets, Wi-Fi deployment, additional supported hosts and targets.
- [ ] Evaluate hardware SHA acceleration; add telemetry or heartbeats only when justified by concrete requirements.
