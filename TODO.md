# Open to-dos

Physical device acceptance is tracked separately in [hardware verification](docs/hardware-verification.md).

## 0.3.0

Work in this order; settle unresolved contracts in the linked provisional ADRs before implementing them.

1. [ ] Compose shared capability SDKs, platform implementations and board/peripheral profiles; prove the existing HTTP API on ESP32 and Linux with compile-time capability checks and deployment signature validation. [Native ABI and targets](docs/adr/provisional/0012-native-abi-and-targets.md)
2. [ ] Build an independently versioned JSON source library through Git dependencies; prove tagged restore, locked commits and ordinary application integration.
3. [ ] Expose stack high-water and heap headroom through safe target APIs; symbolize native panic addresses using matching firmware debug artifacts.
4. [ ] Release-only bytecode optimization and compact final images; benchmark size, speed and semantic equivalence with Debug.
5. [ ] Support owned immutable component configuration and owned persistent state fields for reusable canvases and buffers. [Lifecycle](docs/adr/provisional/0011-lifecycle-sdk-and-limits.md)
6. [ ] Extend initialization failure callbacks to payload-carrying errors and extend event/job payloads to general classes and native resources.
7. [ ] Complete text/byte-buffer helpers, floating-point, character, immutable string, borrowed slice and collection APIs and semantics. [Language](docs/adr/provisional/0014-language-semantics.md)
8. [ ] Complete class, struct, enum, optional and generic semantics and extend ownership, borrow checking and effect analysis/enforcement to general classes, collections and native resource handles. [Memory](docs/adr/provisional/0010-value-layout-and-memory.md), [ownership and effects](docs/adr/provisional/0015-ownership-effects-and-fault-analysis.md)
9. [ ] Build and distribute independently versioned TimeZone and Graphics source libraries through Git dependencies.

## Later work

### Application lifecycle and event scheduling

- [ ] Refine static resource-limit diagnostics across control flow, call depth, and event rates.
- [ ] Extend interactive watch restart approval to other rude edits.
- [ ] Resolve remaining retained state, power/sleep and multiple-installed-application contracts. [Persistence and power](docs/adr/provisional/0016-persistent-deployment-and-power.md)

### Core language and device SDK

- [ ] Expand bundled target manifests with additional supported boards and capabilities.
- [ ] Expand GPIO, SPI, I²C, display drivers, flash, SD, power and sleep APIs through native bindings.

### Developer tooling and deployment

- [ ] Submit the Zed extension to the official registry once stable enough for less frequent releases; use GitHub releases meanwhile.
- [ ] Extend editor and IDE manifest-based project/source/dependency presentation.
- [ ] IDE tooling integration: build/run, discover devices, upload, watch, protocol diagnostics, and debug the running application, runtime and device.
- [ ] Source debugger: breakpoints, stepping, stack and local inspection while the resident runtime remains responsive. [Editor/debugger](docs/adr/provisional/0018-editor-and-debugger-integration.md)
- [ ] Explicit opt-in update installation and rollback. [Toolchain updates](docs/adr/provisional/0017-toolchain-updates-and-release-channels.md)
- [ ] HTTPS with certificate validation, raw TCP/UDP sockets, Wi-Fi deployment, additional supported hosts and targets.
- [ ] Evaluate hardware SHA acceleration; add telemetry or heartbeats only when justified by concrete requirements.
