# ADR 0001 — Resident bytecode runtime and custom toolchain

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Context

The project explores what can be done with a microcontroller from a PC, emphasizing quick feedback, constrained memory, and energy efficiency.

Existing native builds require repeated firmware compilation and flashing. A native dynamic loader would reduce runtime overhead but adds linking, ABI and memory-management complexity.

## Decision

- Install a resident embedded runtime on the ESP32.
- Develop a custom statically typed application language and host-side compilation/tooling.
- Compile application logic to a compact bytecode that the runtime interprets. Normal application changes should not require reflashing the entire resident firmware.
- Keep expensive hardware and system operations native, including graphics/display and networking.
- Favor fast feedback, bounded resource use and energy efficiency over maximal generality.
- Implement the resident runtime in minimal C++ for native ESP-IDF and library interoperability.
- Implement the host-side compiler and developer tooling in C#/.NET.

## Consequences

Bytecode interpretation consumes CPU time and RAM, but applications can be small and the runtime can handle expensive operations directly. Measure development latency, memory, and energy rather than assume the design meets its goals.

## Open

VM architecture, instruction encoding, executable packaging, serial protocol, scheduling limits, and exact build system. No custom bootloader, RTOS, or OS kernel has been selected.
