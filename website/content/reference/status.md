---
title: Feature status
description: Know which features you can run today and which are design fixtures.
---

Hot Potato is an experimental toolchain. The syntax baseline is broader than the executable subset.

| Area | Status |
| --- | --- |
| Lexing, parsing, syntax AST, Mermaid inspection | Implemented |
| Formatting and source-highlighted diagnostics | Implemented |
| Zed syntax highlighting | Local development extension; installed and verified in Zed on Windows. Grammar and queries validated against SDK and examples |
| Language server | Standard stdio LSP with read-only project snapshots, unsaved document overlays, compiler diagnostics, unused-import hints, namespace completion, import quick fixes, auto-import, scoped Markdown hover, signature help, go-to-definition, find references and rename; native CLI protocol regressions verify navigation and generated SDK declarations; debugging remains planned |
| Signed and unsigned integer operations, booleans, local slots, functions, scalar control flow | Executable subset including fixed-width bitwise operations and checked shift counts |
| Compile-time scalar constant evaluation | Implemented for supported expressions |
| Host bytecode VM and classic ESP32 VM | Tested on PC and physical ESP32 |
| Browser-only playground | C# compiler and Rust VM run in WebAssembly |
| Complete RAM image upload and named invocation over USB | Implemented; Debug results include structs, enums, Result values, strings and lists |
| Shared host queue, correlated USB responses and live deployment notifications | Implemented and tested with autonomous timer events |
| Float and character execution | Not implemented yet |
| Immutable UTF-8 strings | Owned literals, byte length, clone, ordinal equality, scoped borrows/moves and typed job payloads execute; timer-driven string event verified on ESP32; interpolation, slices and owned component fields remain planned |
| SDK-derived descriptions and separate state classes | Compile and execute component trees with immutable copyable configuration, typed structural keys, and protected lifecycle methods |
| Inline structs and type-generic struct specialization | Executable: field initialization, access, value copying, parameters and returns |
| Basic tagged enums, Result and try | Executable: typed payloads, payload-free success, propagation, scoped do-match, yield and block-bodied matching |
| Abstract and virtual method contracts, explicit overrides | Generic base binding, inherited default implementations and inherited effect checks; concrete base storage and ordinary class instances are not implemented yet |
| Fixed-size arrays | Inline copyable and owned values, safe default/literal construction, checked indexing, fixed-index moves and conservative variable-index borrows |
| Owned lists of copyable inline values | Executable: allocation, append, length, indexing, explicit moves, call-scoped borrows and scope cleanup |
| Ordinary classes, nested owned values, optional value semantics | Inline structs and tagged enums can own strings and lists with partial moves, disjoint borrows and active-variant cleanup; general classes, nested collections and optional value semantics remain in development |
| Generated native SDK declarations, symbolic native bindings | Implemented for typed target and portable resource bindings |
| Generic functions and component methods | Demand-driven specialization, argument-only lossless inference, explicit integer const arguments, readonly SDK interface operator and static method contracts; fixed-array shape inference; class constraints remain planned |
| Lambdas, device-specific native libraries and general borrowing | Implementation incomplete; list ownership and effect contracts verified |
| Windows and Linux x64 installers, unified CLI, local VM and ESP32 runtime bundle | Built and tested locally; Debian 12 and 13 clean installation verified |
| Experimental Linux ARMv7 and ARM64 packages | Cross-built and tested in emulated Debian 12; physical Raspberry Pi verification pending |
| Automatic tool updates, target detection and richer SDK libraries | Planned |
| Multi-file applications and source libraries, local/Git dependencies, lockfiles, project watch | Implemented |
| Native binding capability negotiation | Scalar and contextual multi-word signatures implemented; target registry advertisement and activation verified in the host VM |
| Offline target capability manifests | Bundled board manifests, project/CLI target selection and target-scoped SDK declarations; native binding activation verified with a host target fixture; actual hardware SDK APIs remain planned |
| Application resource limits | Application limits and interactive restart verified on ESP32; compiler checks frame/operand floors and warns about timer, event and job admission risks |
| Portable ranked scheduler, timer queue and application fault boundary | Implemented and tested on the host; checked object storage preserves live-owner allocations, cleans up removed owners, and accounts for detached worker-owned memory |
| Source entry point, root activation, state preservation and Debug invocation | Implemented and tested on the host |
| Component state auto-properties | Scalar get/set properties with asymmetric accessor visibility, defaults, and Debug-only public getter invocation |
| Immutable copyable component configuration | Scalar, struct and enum init-only properties, defaults, constructors and `Description.Property` execute on the host |
| Typed value keys | Host regression preserves state and timers across keyed sibling reordering; duplicate sibling keys are rejected |
| Persistent component-owned event sources | First-class event declarations, inline typed emission, declarative connections, coalescing and atomic rewiring execute on the host. Chained connections support separately ranked subscribers. Owned lists and list-backed aggregates support readonly/mutable borrows, a single consumer and typed rejection; general class/native resource payloads remain in development |
| Native worker jobs | One typed request or no request, ranked completion chains, atomic reservations and typed rejection execute in the host VM. Owned strings, lists and their aggregates move across the worker boundary without copying. A blocking worker and concurrent timer dispatch are verified on ESP32; application-specific device drivers remain open |
| Typed TimerTick dispatch, retained callback rebinding, incremental UART receive | Portable tests and ESP32 cross-build pass |
| Component initialization hooks and typed parent failure callbacks | Verified on ESP32 |
| Source-level timer creation, typed subscriptions, one-shot and periodic operation | Implemented and verified on ESP32, including hot reload and failure recovery |
| Hardware reset diagnostics and opt-in native panic capture | Verified on ESP32 |
| Compatible code and configuration reload | Portable compiler-to-VM coverage verifies retained state, configuration-change overrides, persistent timer subscriptions, obsolete native work cancellation and incompatible-layout restart rejection. Hardware verification remains pending. |
| Heterogeneous child lists and component reconciliation | Verified on ESP32, including explicit rebuilds and retained sibling timers |
| Automatic compile and complete RAM-image upload on save | Implemented and tested on hardware |
| Differential binary uploads in RAM | Implemented |
| Persistent installation and auto-start | Portable journal recovery, installation tests and ESP32 cross-build pass; hardware reboot verification pending |
| Incremental compiler cache | Implemented and benchmarked with Debug watch on ESP32 |
| Release builds and cold replacement | Cold replacement and full-depth component activation verified on ESP32; optimized bytecode remains planned |
| E-paper panel support | App-linked owned canvas and text, full and panel-specific differential refresh, unchanged-frame skipping, and GPIO39 input verified on the initial board. The visual regression confirms changes on the glass, not just BUSY completion. |
| Wi-Fi connectivity and bounded HTTP client jobs | Device-owned NVS provisioning, Wi-Fi reconnect, bounded GET, refused connection, timeout and recovery verified on ESP32. Typed headers and binary POST, refusal, timeout, and recovery are verified on ESP32; standard and extension methods pass host regressions. Clock synchronization uses automatic SNTP after Wi-Fi connects |
| UTC clock and calendar conversion | Hardware-backed UTC clock and NTP holdover verified on ESP32. UTC-only DateTime and separate DateTimeOffset convert in app-linked SDK code, with explicit offsets. Automatic timezone/DST data is deferred. |
| Absolute UTC native jobs | `Job.Schedule(..., at: ...)` accepts UTC Unix milliseconds, DateTime or DateTimeOffset. Portable regressions and physical ESP32 dispatch verified; UTC and DateTime jobs completed 14 ms and 10 ms after their deadlines without early execution. |
| Release optimization, flash persistence, raw sockets and Wi-Fi deployment | Planned |

Use `hotpotato compile FILE` for individual files and `hotpotato build` for projects.

If you encounter a bug, record a small source file, the exact command and its output. Include the host platform and target chip when relevant.
