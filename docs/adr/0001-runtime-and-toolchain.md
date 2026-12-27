# ADR 0001 — Resident bytecode runtime and custom toolchain

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Context

The project explores what can be done with a microcontroller from a PC, emphasizing quick feedback, constrained memory, and energy efficiency.

Existing native builds require repeated firmware compilation and flashing. A native dynamic loader would reduce runtime overhead but adds linking, ABI and memory-management complexity.

## Decision

- Install a resident embedded runtime on the ESP32.
- Develop a custom statically typed application language and host-side compilation/tooling.
- Compile application logic to compact stack-based bytecode with indexed local-variable slots. The runtime interprets it; normal application changes should not require reflashing the resident firmware.
- Keep expensive hardware and system operations native, including graphics/display and networking.
- Prioritize measured edit-to-running-code latency, particularly incremental build and transfer time. Prefer extra host-side compiler/tooling work over unnecessary runtime overhead, while respecting bounded resources and energy efficiency.
- Implement the resident runtime in Rust, with a portable no_std core using alloc and native ESP-IDF bindings isolated in the device adapter. The decision was revised on 2026-12-27 after evaluating the C++ implementation and porting it to Rust. Rust provides memory-safe native execution and checked arithmetic without a garbage collector; the Xtensa target requires Espressif's Rust toolchain fork. Retain the C ABI for native C/C++ library interoperability.
- Implement the host-side compiler and developer tooling in C# on .NET 11, using the latest stable C# language features.
- Developer diagnostics should identify precise source locations and present the relevant highlighted code, a clear explanation, and related locations or actionable guidance where appropriate. Preserve source-to-bytecode mapping so device faults can be diagnosed against the original application source; the mapping format and storage location remain open.

## Host tooling reference

[STEP](https://github.com/ricardoboss/STEP) is a useful reference for surrounding developer infrastructure, rather than a language or execution-model dependency. Its structured diagnostics, CLI code widgets and syntax highlighting, parsed-tree inspection, and examples with expected successful output and expected diagnostics provide concrete patterns to consider. Native AOT compatibility for fast CLI startup is a tooling goal. Spectre.Console is the preferred terminal rendering library: version 0.57.2 published and rendered AST tree and diagnostic panel examples using Native AOT on .NET 10 for Windows x64. Spectre.Console.Cli 0.57.2 is distinct, emits trimming/AOT warnings due to reflection, and failed at native command registration in a minimal test. Keep command-line parsing separate from rendering; System.CommandLine 3.0.1 is selected for argument parsing; the initial inspection CLI published and ran under Native AOT on .NET 11 for Windows x64 with no build warnings. Manage NuGet package versions centrally and treat Release build warnings as errors across all projects. The CLI should expose token inspection, a textual AST tree, raw Mermaid diagram output, an optional locally generated Mermaid Live editor URL, syntax highlighting and source formatting. All AST representations consume the same parsed tree, rather than parsing again. The URL encoder can serialize and compress the diagram locally; opening a link is an explicit developer choice because the diagram may include source text. The CLI must not send source to an external renderer automatically. Command names, formatting rules, and the precise AST representation remain open.

## Project boundaries

Organize implementation into focused projects/libraries with explicit responsibilities: the ANTLR grammar and generated lexer/parser; the source model, diagnostics and AST construction; semantic analysis and compilation; reusable developer tooling (highlighting, formatting and inspections); CLI commands and terminal presentation; and runtime/native libraries with their binding contracts. Separate tests along the same boundaries. The native firmware/runtime is separate from the C# host tooling, and reusable libraries must not depend on the CLI. Keep handwritten source files cohesive and focused; generated parser files are not a model for handwritten file size. Exact project names and dependency graph are planned during implementation design.

## Parser strategy

Use [ANTLR 4](https://github.com/antlr/antlr4) with its C# target for the lexer and parser. Maintain a declarative grammar and generate C# parsing code automatically using MSBuild. Download the matching ANTLR JAR from the official distribution when absent; pin its version with the NuGet runtime version for reproducible builds. The build should detect changes to grammar inputs or generator settings and regenerate only when needed. Keep generated output separate from handwritten files and avoid requiring developers to manually invoke Java or download tools. Exact target and cache layout remain open. Translate the generated parse tree to a project-owned AST and source diagnostics; do not make generated parser types the compiler's semantic model. The first syntax-only AST and CLI tree/Mermaid exports cover the example programs. As agreed on 2026-12-27, AST node kinds form a closed enum. Generate distinct syntax-rule and token enums from ANTLR metadata as part of the incremental grammar build; retain ANTLR numeric identities, use typed syntax rules directly during AST lowering, and keep presentation labels separate. Semantic binding and richer node contracts still evolve. The grammar pass is driven by the existing examples and targeted invalid inputs before expanding into semantic analysis.

A limited comparison using ANTLR 4.13.1 and a handwritten C# parser verified Native AOT publishing on .NET 10 for Windows x64. Both parsed Fibonacci and a prefix-typed-literal variation; both rejected variants with one and two missing semicolons and identified the same error locations while continuing to the end of the source. This supports adopting ANTLR rather than maintaining a handwritten grammar implementation. It does not establish full-language support, comprehensive recovery, cross-platform AOT compatibility, or production performance. Confirm those incrementally as the grammar and tooling develop.

## Consequences

A stack VM has compact instructions and simpler compiler lowering than a register VM. Its additional dispatches and stack traffic may cost execution time and energy; a register VM was considered but is not selected for v1. Virtual registers do not automatically map to physical CPU registers. Bytecode interpretation consumes CPU time and RAM, but applications can be small and the runtime can handle expensive operations directly. Measure development latency, memory, and energy rather than assume the design meets its goals.

## Open

The [compiler and deployment ADR](0007-compiler-and-deployment.md) defines the typed IR, incremental compilation, static linking, USB deployment and Debug/Release behavior. The [application lifecycle ADR](0002-application-lifecycle.md) defines dispatch and scheduling. Instruction encoding, value representation, call frames, protocol framing, resource budgets and exact build system remain open. No custom bootloader, RTOS, or OS kernel has been selected.
