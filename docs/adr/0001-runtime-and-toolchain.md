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
- Favor fast feedback, bounded resource use and energy efficiency over maximal generality.
- Implement the resident runtime in minimal C++ for native ESP-IDF and library interoperability.
- Implement the host-side compiler and developer tooling in C#/.NET.
- Developer diagnostics should identify precise source locations and present the relevant highlighted code, a clear explanation, and related locations or actionable guidance where appropriate. Preserve source-to-bytecode mapping so device faults can be diagnosed against the original application source; the mapping format and storage location remain open.

## Host tooling reference

[STEP](https://github.com/ricardoboss/STEP) is a useful reference for surrounding developer infrastructure, rather than a language or execution-model dependency. Its structured diagnostics, CLI code widgets and syntax highlighting, parsed-tree inspection, and examples with expected successful output and expected diagnostics provide concrete patterns to consider. Native AOT compatibility for fast CLI startup and Spectre.Console for terminal rendering are candidates to confirm during toolchain design. The CLI should expose token inspection, a textual AST tree, raw Mermaid diagram output, an optional locally generated Mermaid Live editor URL, syntax highlighting and source formatting. All AST representations consume the same parsed tree, rather than parsing again. The URL encoder can serialize and compress the diagram locally; opening a link is an explicit developer choice because the diagram may include source text. The CLI must not send source to an external renderer automatically. Command names, formatting rules, and the precise parser/AST architecture remain open. No dependency or reuse decision is implied.

## Consequences

A stack VM has compact instructions and simpler compiler lowering than a register VM. Its additional dispatches and stack traffic may cost execution time and energy; a register VM was considered but is not selected for v1. Virtual registers do not automatically map to physical CPU registers. Bytecode interpretation consumes CPU time and RAM, but applications can be small and the runtime can handle expensive operations directly. Measure development latency, memory, and energy rather than assume the design meets its goals.

## Open

Instruction encoding, value representation, call frames, executable packaging, serial protocol, scheduling limits, and exact build system. No custom bootloader, RTOS, or OS kernel has been selected.
