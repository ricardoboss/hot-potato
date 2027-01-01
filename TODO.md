# Open to-dos

## 0.1.1

Work in list order.

### Developer tooling

- [ ] Support VS Code using the existing Hot Potato language server, syntax highlighting, local CLI/SDK resolution and editor tooling; document installation.
- [ ] Improve SDK upgrade ergonomics: automatically resolve an incompatible lock entry after manifest changes, preserve compatible locks, and report compiler/SDK incompatibility clearly.
- [ ] Discover newer CLI releases on GitHub, respecting the configured prerelease policy; never install updates silently.

### Features

- [ ] Verify the ARMv7/armhf and ARM64/arm64 Linux packages on physical Raspberry Pi 2 and 4 hardware. Cross-builds, package checksums, and clean installation, compilation and VM execution under emulated Debian 12 passed.
- [ ] Implement inferred generic function specialization, SDK-defined arithmetic and bitwise interface constraints, and generalize `Core.Bits.LeadingZeroCount` to integer types; use explicit bit conversions for floating-point representations (see [ADR 0014](docs/adr/provisional/0014-language-semantics.md#generic-numeric-functions-and-bit-operations-2027-01-01)).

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

- [ ] Submit the Zed extension to the official registry once stable enough for less frequent releases; use GitHub releases meanwhile.

- [ ] Extend editor and IDE manifest-based project/source/dependency presentation.
- [ ] IDE tooling integration: build/run, discover devices, upload, watch, protocol diagnostics, and debug the running application, runtime and device.
- [ ] Source debugger: breakpoints, stepping, stack and local inspection while the resident runtime remains responsive.
- [ ] Measure and expose stack high-water and heap headroom through safe target APIs; symbolize native panic addresses using matching firmware debug artifacts.
- [ ] Release-only bytecode optimization and compact final images; benchmark size, speed, and semantic equivalence with Debug.
- [ ] HTTPS with certificate validation, raw TCP/UDP sockets, Wi-Fi deployment, additional supported hosts and targets.
- [ ] Evaluate hardware SHA acceleration; add telemetry or heartbeats only when justified by concrete requirements.
