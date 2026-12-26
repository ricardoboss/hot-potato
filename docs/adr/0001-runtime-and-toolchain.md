# ADR 0001 — Resident bytecode runtime and custom toolchain

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Context

The project explores what can be done with a microcontroller from a PC, emphasizing quick feedback, constrained memory, and energy efficiency. Ricardo: “The project isn't the clock itself. The project is exploring what I can do with a microcontroller from my PC, starting from scratch basically.”

Existing native builds require repeated firmware compilation and flashing. A native dynamic loader would reduce runtime overhead but adds linking, ABI and memory-management complexity.

## Decision

- Install a resident embedded runtime on the ESP32.
- Develop a custom statically typed application language and host-side compilation/tooling.
- Compile application logic to a compact bytecode that the runtime interprets. Normal application changes should not require reflashing the entire resident firmware.
- Keep expensive hardware and system operations native, including graphics/display and networking.
- Favor fast feedback, bounded resource use and energy efficiency over maximal generality.

Ricardo: “I think ... interpreting bytecode might be the way to go here.” Native code is still useful at the library boundary; an instruction-set design and compiler aren't yet chosen.

## Consequences

Bytecode interpretation consumes CPU time and RAM, but applications can be small and the runtime can handle expensive operations directly. Measure development latency, memory, and energy rather than assume the design meets its goals.

## Open

VM architecture, instruction encoding, host/compiler implementation language, runtime implementation language, executable packaging, serial protocol, scheduling limits, and exact build system. No custom bootloader, RTOS, or OS kernel has been selected.
