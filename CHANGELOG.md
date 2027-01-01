# Changelog

## 0.2.0

### Upgrade from 0.1.0

- Update project CLI and SDK requirements to the 0.2.0 series.
- Rebuild bytecode and flash the matching runtime before deploying; the previous transport and bytecode formats are incompatible.
- Remove former `NonBlocking` attributes from sources; blocking effects are inferred and native contracts use `MayBlock`.

### Changed

- Show `--info` as a compact toolchain table with color in interactive terminals. List installed CLI versions separately with `--list-clis`.

- Bytecode format v2 assumes nonblocking execution and encodes `MayBlock` only; rebuild existing images and update ESP32 firmware before deployment.
- Infer nonblocking execution from transitive calls; remove the `NonBlocking` source attribute and use `MayBlock` for explicitly blocking native contracts.
- Preserve compatible component state and timers across Debug reloads; require explicit restart for incompatible live layouts.
- Build ESP32 firmware and Windows host tools in parallel and verify artifact versions and checksums before assembly.
- Standardize CLI reference pages with usage, options tables and examples.
- Refresh an SDK lock automatically when the manifest requirements exclude the locked version, while preserving compatible locks and keeping editor resolution read-only.
- Declare compiler compatibility in each SDK snapshot, report mismatches before compiling.

### Added

- Offer scoped editor fixes for redundant effect annotations while preserving explicit API boundary contracts.
- Check for newer eligible CLI releases after interactive commands, cache results daily, show one notice per release, and support explicit checks and persistent opt-out.

- Specialize generic functions and component methods on demand, with lossless argument inference, explicit and array-inferred integer const arguments, and editor inlay hints.
- Implement fixed-size inline arrays, checked variable indexing, safe default and literal construction, and compile-time ownership checking for moved and borrowed elements.
- Define arithmetic capabilities through SDK interfaces with static abstract readonly operators and methods; user-defined structs and SDK-declared primitive types share the same contracts.
- Implement fixed-width bitwise operators and checked shift counts, with a matching firmware capability. Generalize leading-zero counting through SDK integer contracts without a native binding.
- Discover project and namespace README files in editor import hovers, and generate SDK reference overviews from Markdown beside SDK declarations.
- Install and run the native CLI, SDK and VM on Linux x64 with rootless versioned tar.gz bundles and standalone SDK installation; test both Windows and Linux in CI. Publish experimental ARMv7 and ARM64 bundles verified under Debian 12 emulation; physical Raspberry Pi verification is deferred.
- Show inferred function effects in editor hovers and `MayBlock` inlay hints; document each effect with working and rejected examples.
- Provide an SDK configuration-change override receiving the previous immutable description.
- Document editor installation in the Tools section and distribute VS Code support as a locally installable VSIX with independent GitHub releases.
- Support whole-document and changed-line formatting through the language server, including Zed’s Modifications mode.
- Offer editor quick fixes for redundant explicit read-only and mutable borrows, preserving comments; provide shared file, directory and project fix-all scopes for deterministic diagnostic edits.
- Make the CLI documentation root a hierarchical overview, group tutorials below Tools, and expand only relevant sidebar groups by default.
- Provide hierarchical document symbols for editor outlines and breadcrumbs, including partially edited declarations.

### Fixed

- Prevent UART receive overflow during long callbacks using mandatory HPD2 receive-credit framing. Update the CLI and ESP32 firmware together.

- Use compact Unix device-session pipe names within socket path limits. Resolve relative packaging paths against the current shell directory.
- Include device operation, port, wire request and failure phase in CLI communication errors.

- Preserve indentation for unbraced control-flow bodies, including nested conditionals and loops.
- Show both read-only and mutable inferred borrows as parameter inlay hints.
- Report context-appropriate ownership errors instead of suggesting borrows when ownership transfer is required.
- Use concrete state class names for state methods and debug property getters, resolving file-scoped state identities without accepting the former description-prefixed names.

## 0.1.0

### Changed

- Keep redirected CLI output and diagnostics plain even when a CI environment enables terminal colors.

- Make packaged Windows VM and flasher self-contained by linking the C runtime statically.

- Infer project name, base namespace and application or library type instead of generating redundant manifest fields.

- Keep project-independent commands available and offer an exact CLI pin when an unpinned project has no compatible installation.

- RAM deployment temporarily waits for native jobs holding owned allocations, preventing object-budget overlap after hot reload.

- Embedded code editors let wheel scrolling reach the page when they cannot scroll further.

- Isolate ESP32 native worker, command dispatch, Wi-Fi initialization, and event service stack frames so networking and component activation work within their stack budgets.

- Use the full 4 MiB ESP32 flash layout with a 1.5 MiB firmware partition and 2,496 KiB reserved for future application storage.

- Optimize ESP32 resident firmware for size, using trace-only Rust backtraces and client-only networking configuration and bounded plain HTTP over safe TCP sockets and httparse, with TLS disabled.

- Component reconciliation and subtree rebuilds use a bounded iterative work stack instead of nested native call frames; fault cleanup no longer recursively drops the component tree. Release activation and the full supported component depth now work on the ESP32 without increasing the native stack budget.
- Local variables and component fields use compact type-width storage, reducing runtime RAM usage and initial field data in bytecode.

### Added

- Publish CLI, SDK and Zed extension releases independently, with separately installable SDKs and versioned CLI and SDK documentation.

- Select side-by-side installed CLI and SDK versions using project policy, lock exact SDK source contents, and expose selection diagnostics with --info and --list-sdks.

- Infer call-scoped read-only and mutable borrows from callee parameters; show inferred mutable access in LSP inlay hints while retaining explicit moves.
- Support postfix typed do-match recovery, scoped yield, block-bodied match arms and value-producing if expressions, with deterministic ownership cleanup.

- Component state auto-properties support asymmetric getter/setter visibility and direct public getter invocation in Debug builds.

- Display named Debug invocation results for structs, enums, Result values, owned strings and lists without exposing handles.

- Compiler-backed Find All References and Rename Symbol through the standard LSP, including unsaved project sources and collision detection.

- Boolean `&&` and `||` support chaining, precedence and short-circuit evaluation using existing conditional branches.

- Install a persistent application in a two-slot flash journal with a Release-by-default `hotpotato install` command, automatic boot activation, and `device app status`. RAM uploads remain independent.

- Generate the SDK API reference from documented source declarations, with compile-checked tutorials for timers, events, jobs, HTTP, e-paper and time. Tutorials now use sequential lessons with runnable checkpoints and grouped navigation.

- Add and remove Git or local-path library packages through `hotpotato package add` and `hotpotato package remove`, restoring dependencies automatically.

- Import quick fixes, auto-import type completion, namespace browsing, unused-import hints, go-to-definition, Markdown hovers, and active-argument signature help use the compiler's project model. SDK definitions open generated declaration-only stubs. Typed LSP messages use source-generated JSON serialization.

- Format and check a project by default, or select source files explicitly. Project-capable command help identifies project inputs.

- Device-owned local UTC offset via `device time offset +01:00`, persisted independently of NTP, and accessible to apps without a firmware time-zone database.

- App project scaffolding via `hotpotato new NAME [--target TARGET]`, with a runnable entry point, compatible SDK range and project-local ignore file.

- Absolute native job scheduling via `Job.Schedule(..., at: ...)` using UTC Unix milliseconds, a UTC-only DateTime, or DateTimeOffset. Jobs reserve normal capacity before time is available and become eligible exactly once when due; invalid calendar deadlines return the original request.
- Read-only live NTP server name and configuration revision bindings; the e-paper clock updates when device configuration changes. Period and colon glyphs now use square dots.

- Hardware-backed UTC clock and automatic NTP synchronization when Wi-Fi connects, with a configurable device-owned server, typed unavailable-clock results, and app-linked Gregorian calendar conversion using explicit UTC offsets.

- E-paper Canvas drawing and scalable monochrome text in app-linked SDK source, with checked core byte-buffer helpers, a native asynchronous owned-frame present job, automatic differential refresh and an explicit full refresh override. The GPIO39 button can switch patterns in the display example.

- General nonblocking native value bindings with verified per-slot move and borrow access, checked native argument/result operations, and pre-transfer compatibility checks.

- Typed buffered HTTP/1.1 requests and responses with standard and custom verbs, compact repeated headers, optional binary bodies, separate response limits, and synchronous typed header collection helpers; the existing GET API remains compatible. Binary POST, repeated headers, refusal, timeout and recovery are verified on the ESP32.

- Device-only watch sessions for diagnostics without any application upload, and optional Wi-Fi configuration waiting.

- Device-owned WPA2 Wi-Fi provisioning with masked password entry, persistent NVS, redacted protocol traces, and reconnect attempts independent of the application.
- Target-specific bounded HTTP GET jobs with owned request strings, timeouts in seconds, budgeted response bytes, HTTP status, and typed errors. Real ESP32 tests verify successful LAN fetch, refused connection, timeout, recovery, and application replacement without restarting the board.
- Bundled target manifests and target-scoped SDK declarations, selected through the project manifest or `--target`; upload validates actual device bindings.
- Owned immutable UTF-8 strings with literals, ordinal equality, explicit cloning, byte length, moves, read-only borrows, typed enum payloads, and native-job transfer.
- Editor-independent language server (`hotpotato lsp`) with read-only project snapshots, unsaved document overlays, live diagnostics, recovery-aware compiler completion, and a Zed launcher.
- Persistent per-source typed IR cache shared by project builds, uploads and watch; declaration changes invalidate visible dependent files conservatively, and watch reuses unchanged parsed source in memory.
- In-repository Zed development extension for Hot Potato syntax highlighting (including type references) and bracket matching.
- Typed child initialization failure callbacks with inferred application error types and guaranteed nonblocking delivery after cleanup; runtime failures remain diagnostics.
- Compiler resource-limit diagnostics for guaranteed local/operand-storage violations and potential timer, event and native-job admission failures.
- Application manifest resource budgets validated against advertised device ceilings; changed effective limits require an explicit hot restart.
- Typed native job scheduling with copyable or list-backed owned requests, no-input calls, ranked completion chains, and typed admission rejection. Owned blocking bindings can only be scheduled as jobs.
- Owned lists and list-backed aggregates in component events, with read-only/mutable borrowers, a single consuming handler, and zero-copy typed rejection recovery.
- Owned list fields in inline structs and tagged enums, with typed handle slots, partial moves, disjoint borrows, borrowed matches and deterministic variant cleanup.
- Chain declarative event connections, with independent handler ranks and atomic queue admission.
- Protected class members and inherited protected component composition and rebuild methods; overrides retain their base visibility.
- Inline and type-generic structs with nested values, field initialization, copy semantics and function parameters/returns.
- Basic tagged enums and the core Result type, including try propagation, void success, uninhabited void errors, and exhaustive flat case matching.
- Component initialization hooks with typed failure diagnostics and resource cleanup before replacing an instance.
- Component-owned one-shot and periodic timers with typed subscriptions, per-event coalescing, and rearming through `TimerTick.Timer`.
- Direct SDK-derived component descriptions, separate runtime-owned state classes, inherited virtual typed initialization, and recursive child reconciliation. The superseded `Component<T>` wrapper and application-level lifecycle attributes are no longer supported.
- Immutable copyable component configuration (including packed structs and tagged enums) via init-only properties, constructors, defaults, and read-only state access through `Description`.
- Leaf components inherit an empty child description without allocating a list; signal-only events use the same typed rejection contract.
- First-class component event declarations, typed inline payload emissions, declarative parent connections, producer-controlled coalescing, and shared rejected-payload results. Connection-only rebuilds retain the child; obsolete queued callbacks are canceled.
- Typed structural sibling keys distinguish value types and preserve live state during keyed reordering.
- Explicit component rebuild requests coalesce and reconcile the requested subtree at the next callback boundary.
- Contextual native SDK bindings with multi-word results and typed capability negotiation.
- Owned lists of copyable inline values, explicit moves, call-scoped read-only and mutable borrows, checked indexing, and deterministic scope cleanup.
- Reset-reason and main-task stack diagnostics in startup and Ping responses; opt-in host capture of hardware panic output.
- `watch --restart` reinitializes all application components after a successful build, even if the image is unchanged.

### Fixed

- Preserve installed versions while upgrading on Windows PowerShell, and keep the active build selected when semantic versions are equal.

- Report invalid standalone value expressions and unsupported whole component description access accurately.
- Increased the ESP32 main task stack and enabled its stack-end guard after discovering an overrun during application initialization.
