# Open to-dos

## 0.1.1

Work in list order.

### Bugs

- [ ] Preserve indentation for unbraced control-flow bodies in the formatter.
- [ ] Fix syntax highlighting in Zed documentation popups.
- [ ] Show inferred read-only and mutable borrow inlay hints in Zed.
- [ ] Correct misleading ownership diagnostics and suggest only valid fixes.
- [ ] Preserve distinct component and state member identities, including named debugger invocation.

### Developer tooling

- [ ] Add editor quick fixes for redundant explicit borrows.
- [ ] Provide Zed breadcrumbs and document symbols.
- [ ] Add actionable context to CLI and device communication errors across commands.
- [ ] Reduce packaging time with parallel independent builds and reusable dependency caches.
- [ ] Discover newer CLI releases on GitHub, respecting the configured prerelease policy; never install updates silently.

### Features

- [ ] Refine component configuration, state lifecycle and hot reload using Flutter's separation of configuration and state.
- [ ] Support the CLI and local VM on Linux x64, with a usable Linux release package and CI workflows exercising both Linux and Windows.
- [ ] Tentatively include Debian on Raspberry Pi 2 (ARMv7/armhf) and Raspberry Pi 4 (ARM64/arm64); confirm toolchain, package and hardware acceptance before committing to the release scope.
- [ ] Generalize `Core.Bits.LeadingZeroCount` to numeric types; investigate inferred generic arguments and the `numeric` constraint. Define floating-point semantics before expanding the API.
- [ ] Investigate a Markdown discovery convention for namespace and project documentation, shared by generated references and editor tooling.

## Later work

### Application lifecycle and event scheduling

- [ ] Settle remaining [provisional architecture decisions](docs/adr/provisional).
- [ ] Extend immutable component configuration to owned values; extend initialization failure callbacks to payload-carrying error enums.
- [ ] Support owned component state fields so reusable canvases and buffers can be retained between separate timer callbacks.
- [ ] Extend event and job payloads to general classes and native resources as their ownership is implemented.
- [ ] Refine static resource-limit diagnostics across control flow, call depth, and event rates.
- [ ] Extend interactive watch restart approval to other rude edits.
- [ ] Verify RTC retention through loss of power and autonomous timer-triggered server fetch, rendering, display refresh and graceful failure on the target device.

### Core language and device SDK

- [ ] Complete remaining text and byte-buffer helpers.
- [ ] Extend classes, structs, enums, optional values and generics; extend ownership and borrow checking to general classes, collections and native resource handles beyond the basic SDK.
- [ ] Complete remaining effect analysis and enforcement.
- [ ] Extend floating-point, character, immutable strings, borrowed slices, arrays and collections.
- [ ] Expand bundled target manifests with additional supported boards and capabilities.
- [ ] Expand GPIO, SPI, I²C, display drivers, flash, SD, power and sleep APIs through native bindings.

### Developer tooling and deployment

- [ ] Extend editor and IDE manifest-based project/source/dependency presentation.
- [ ] IDE tooling integration: build/run, discover devices, upload, watch, protocol diagnostics, and debug the running application, runtime and device.
- [ ] Source debugger: breakpoints, stepping, stack and local inspection while the resident runtime remains responsive.
- [ ] Measure and expose stack high-water and heap headroom through safe target APIs; symbolize native panic addresses using matching firmware debug artifacts.
- [ ] Release-only bytecode optimization and compact final images; benchmark size, speed, and semantic equivalence with Debug.
- [ ] HTTPS with certificate validation, raw TCP/UDP sockets, Wi-Fi deployment, additional supported hosts and targets.
- [ ] Evaluate hardware SHA acceleration; add telemetry or heartbeats only when justified by concrete requirements.
