# Hot Potato

A live-programmable embedded runtime, compiler, and development workflow for a microcontroller. An e-paper information display is an intended first example, not the limit of the project.

## Goals

- Fast edit → compile → transfer → run feedback. A sub-ten-second development loop is an initial aspiration, not a measured result.
- Custom language and tooling; compact bytecode rather than rebuilding the complete firmware for ordinary application edits.
- Keep hardware operations native and minimize resident firmware size, RAM use, execution overhead, and battery drain.
- Update the active application without rebooting the resident runtime. Debug hot reload retains unchanged component instances; Release uses cold application replacement.

## Hardware

Initial target: LILYGO T5 V2.4 Q299-A with DEPG0213BN black/white e-paper panel (250 × 122 landscape), ESP32-D0WD-V3 revision 3.1, and microSD slot. Resource and power budgets must be measured on the target hardware.

## Developer documentation

The [documentation website](website) contains installation guides, runnable tutorials, a language tour, style guidance, CLI reference and runtime architecture. It is generated with .NET/Razor and Markdown, with a browser-only playground using the same C# compiler and Rust VM. See the [website build instructions](website/README.md).

For local Zed language support, see the [development extension](editors/zed).

## Project tracking

[Open to-dos](TODO.md) · [Changelog](CHANGELOG.md) · [Publishing releases](docs/releasing.md)

## Building the toolchain

Install the .NET 11 SDK and a Java runtime accessible as `java`. From the repository root:

```sh
dotnet build
dotnet test
```

The first build downloads the pinned ANTLR generator into the grammar project's ignored intermediate directory and generates C# source. Later builds regenerate only when the grammar, generator, or generation configuration changes. NuGet versions, including the matching ANTLR generator and runtime, are centrally managed in `Directory.Packages.props`. All projects treat warnings as errors in Release builds.

- `src/HotPotato.Grammar`: declarative ANTLR grammar and automatically generated code.
- `src/HotPotato.Syntax`: source spans, tokens, diagnostics, parse service, grammar-level syntax tree and syntax-only AST independent of generated ANTLR types.
- `src/HotPotato.Compiler`: primitive-type semantic analysis, typed control-flow IR, and compile-time constant evaluation.
- src/HotPotato.Bytecode: typed IR emission, statically linked bytecode, and host source maps.
- src/HotPotato.Tooling: reusable syntax and IR inspection and Mermaid serialization.
- `src/HotPotato.Cli`: command-line arguments and terminal rendering using System.CommandLine and Spectre.Console.
- `tests/HotPotato.Syntax.Tests`: tests discovering every `.hp` example and negative fixtures in `Failures/`; each invalid source requires a `.hp.diagnostics.json` sidecar with exact diagnostic code, message, line, column and span length.
- `tests/HotPotato.Compiler.Tests`: typed IR, numeric conversions, compile-time constants and semantic failure cases.
- 	ests/HotPotato.Bytecode.Tests: bytecode encoding, determinism and instruction targets.
- 	ests/HotPotato.Tooling.Tests: Mermaid generation, URL round-trip and example formatter tests.
- `tests/HotPotato.Cli.Tests`: integration tests invoking the actual CLI and validating output, errors, and explicit file formatting.

### Inspecting source

```sh
dotnet run --project src/HotPotato.Cli -- dev tokens examples/basics/Fibonacci.hp
dotnet run --project src/HotPotato.Cli -- dev parse examples/basics/Fibonacci.hp
dotnet run --project src/HotPotato.Cli -- dev parse examples/basics/Fibonacci.hp --format mermaid
dotnet run --project src/HotPotato.Cli -- dev parse examples/basics/Fibonacci.hp --format mermaid-url
dotnet run --project src/HotPotato.Cli -- dev ast examples/basics/Fibonacci.hp
dotnet run --project src/HotPotato.Cli -- dev ir examples/basics/Fibonacci.hp
dotnet run --project src/HotPotato.Cli -- dev ast examples/basics/Fibonacci.hp --format mermaid-url
dotnet run --project src/HotPotato.Cli -- dev highlight examples/text/FirstWord.hp
dotnet run --project src/HotPotato.Cli -- format examples/basics/Fibonacci.hp
dotnet run --project src/HotPotato.Cli -- format examples/basics/Fibonacci.hp --check
```

The `dev parse` command displays the grammar-level syntax tree; `dev ast` displays the abstract syntax tree without punctuation or expression-precedence scaffolding. It is syntax-only, not a bound or typed semantic model. Mermaid URLs are generated locally; opening a link can disclose source information to the external viewer. Lexical inspection and highlighting do not require a successful parse. Syntax diagnostics use stderr and include a syntax-highlighted source snippet with marked ranges and the source path. The formatter preserves tokens, comments, and existing line breaks while normalizing horizontal whitespace and four-space indentation. It accepts a project or source files, defaulting to the current project's own sources. It previews by default; `--check` reports files needing changes, and `--write` explicitly updates them. Invalid syntax is never rewritten. Native AOT publication has been verified on Windows x64; publish for the intended host platform.

The compiler lowers scalar functions to typed local-slot IR and evaluates compile-time-known constants. Use `dev ir` to inspect the IR. TOML projects support multiple source files and source libraries with local or locked Git dependencies. SDK-derived component descriptions, runtime-owned state classes, typed child lists, timers, owned lists and selected native bindings compile to bytecode. General class ownership, immutable configuration and the remaining lifecycle features are in progress. See the [feature status](website/content/reference/status.md).

### Compiling and running bytecode

Build the portable Rust VM using Cargo and the stable Rust toolchain, then compile and run an example from the repository root:

```sh
cargo build --manifest-path runtime/Cargo.toml --release
dotnet run --project src/HotPotato.Cli -c Release -- compile examples/basics/Fibonacci.hp --output runtime/target/Fibonacci.hpbc
```

On Windows:

```powershell
runtime/target/release/hotpotato-vm.exe runtime/target/Fibonacci.hpbc Fibonacci 10
```

On Unix, omit the `.exe` extension. The result is `55`. Use `cargo test --manifest-path runtime/Cargo.toml --release` for VM unit tests and compiler-to-VM checks, including invalid images, checked overflow, conversions, and function calls.

See the [runtime walkthrough](runtime) and the [bytecode format](docs/bytecode.md). The same library runs on the ESP32 using ESP-IDF resident firmware. Once installed, the `upload` and `invoke` commands deploy and execute bytecode over USB without reflashing. Differential bytecode uploads, component-preserving reload and contextual native timer bindings are implemented; device-specific driver libraries remain implementation tasks.

## C# formatting

Restore the pinned JetBrains cleanup tool and use the repository's 120-column chop settings for C# only:

```sh
dotnet tool restore
dotnet jb cleanupcode HotPotato.slnx "--profile=Built-in: Reformat Code" --no-build "--include=**/*.cs"
```

## SDK bindings

The shared binding catalog is `sdk/native-bindings.json`. Regenerate the SDK declarations and Rust registration from the repository root:

```sh
dotnet run --file tools/GenerateBindings.cs
dotnet run --file tools/GenerateBindings.cs -- --check
```

The current portable SDK exposes scalar native helpers and runtime-owned timers. Blocking native jobs support one typed request and ranked completions; owned bindings run only on the native worker. Target-specific driver bindings and native resource types are planned.

## Device worker regression

Run the isolated ESP32 test fixture against an attached development board with the Windows bundle installed:

```powershell
.\tools\Test-DeviceJobs.ps1 -Port COM3 -Esptool C:\path\to\esptool.exe -RestoreProject examples/projects/event-monitor
.\tools\Test-DeviceHttp.ps1 -Port COM3 -ServerAddress 192.168.1.10 -RestoreProject examples/projects/event-monitor
```

This test temporarily flashes a firmware with a test-only blocking binding, verifies that timers progress while the worker runs and that owned completion payloads reach their handlers, then restores the installed production firmware and specified application. The test-only binding is excluded from normal builds.

## Deployment benchmarks

See [measurements and the benchmark command](benchmarks/README.md) for compile and transfer latency.

## Installable Windows bundle

See [packaging](packaging/README.md) to build the versioned alpha ZIP containing the native CLI, portable VM, resident ESP32 firmware and installer.

The board's display SDK uses the selected SSD1680 crate and its verified DEPG0213BN-specific partial waveform. Compile and upload the button-driven example using the matching installed toolchain:

~~~powershell
hotpotato upload examples/device/Display.hp --target lilygo-t5-v2-4-q299-a
.\tools\Test-DeviceDisplay.ps1 -Port COM3
~~~

The regression checks full, differential, identical-frame skip and forced full refreshes, alongside timer progress. Pass -ConfirmVisual to pause at each visible pattern and require confirmation. BUSY completion or a successful job result alone cannot establish that pixels changed. The driver comparison fixture and measurements are retained in repository history and the native-target ADR.

## Architecture decisions

See [architecture decision records](docs/adr).

These are living design records. Update the relevant ADR as decisions evolve; do not create competing records for the same topic simply because a detail changes. Status **Accepted (provisional)** records an agreement in the design discussion, not a completed implementation.

## Design tracks

- **Language design:** source syntax, types, ownership, initialization, effects, and observable behavior. Validate these semantics independently of the VM implementation, using [language design review cases](docs/language-validation.md).
- **Runtime design:** bytecode execution, verification, allocation, scheduling, native capabilities, application lifecycle, hardware abstraction and safe reload. The runtime implements the language contract without dictating source syntax.
- **Toolchain design:** compilation, project/dependency resolution, deployment, diagnostics, debugger, and developer workflow. It connects the source language to the runtime.

The tracks have separate decisions and validation criteria; cross-cutting guarantees such as faults, effect contracts and state compatibility must agree at their boundary.

## Open design questions

- Language syntax, type system details, bytecode format and instruction encoding.
- Runtime SDK configuration and boot infrastructure.
- USB protocol framing, debugger and diagnostics implementation, including staged update validation and interruption recovery.
- Memory budgets, stack/heap layout, verification, actual power measurements, and state compatibility representation.
- UI representation and e-paper redraw rules; declarative component composition and identity are decided, but rendering details remain open.
- Application flash layout and commit mechanics; optional microSD use for assets, saved state or logs. Debug defaults to RAM with optional flash persistence; Release defaults to flash.
- Native library ABI and versioning, and the precise development/production deployment target.
- How state survives deep sleep or power loss (distinct from hot reload with the runtime awake).

## Language examples

See [example programs](examples) for small, runtime-independent language design exercises.

## Reference implementations

- [ESP32forth](https://esp32forth.appspot.com/) — on-device interactive language.
- [Espruino](https://www.espruino.com/ESP32) — live code changes through a serial REPL.
- [Espressif ELF Loader](https://components.espressif.com/components/espressif/elf_loader/versions/2.1.0/readme) — independently loaded native modules.

- [.NET nanoFramework](https://nanoframework.net/) — embedded CLR, separately deployed managed applications, native interop, and [deployment compatibility checks](https://docs.nanoframework.net/content/architecture/deployment.html). Unlike Hot Potato, it has a garbage collector.

These are inspiration, not chosen dependencies.

## License

Hot Potato's original source is licensed under the [MIT License](LICENSE). Third-party components retain their respective licenses. The DEPG0213BN [waveform provenance notice](packaging/licenses/GxEPD2-calibration.txt) identifies the upstream GPL-3.0 reference; MIT does not grant rights to any upstream material.
