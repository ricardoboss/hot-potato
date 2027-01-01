# Open to-dos

## 0.1.1

Work in list order.

### Bugs

- [ ] Fix large serial deployment requests lost during long synchronous callbacks. Instrumented ESP32 reproduction: a 4,915 ms service interval during a partial 14 KiB install filled the 4 KiB receive buffer and caused 56 UART FIFO overflows; the runtime rejected the incomplete payload. Fix transport flow control rather than only extending deadlines.

### Features

- [ ] Verify the ARMv7/armhf and ARM64/arm64 Linux packages on physical Raspberry Pi 2 and 4 hardware. Cross-builds, package checksums, and clean installation, compilation and VM execution under emulated Debian 12 passed.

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
