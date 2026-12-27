---
title: Runtime architecture
description: The portable VM, native driver boundary, application lifecycle and hot reload.
---

## What runs where

```text
Development host                  ESP32
┌──────────────────────┐           ┌──────────────────────────┐
│ C# compiler + CLI    │  USB      │ Resident Rust VM         │
│ source → HPBC        │ ─────────▶│ active application (RAM) │
│ PC Rust VM (testing) │ ◀─────────│ results / diagnostics    │
└──────────────────────┘           │ ESP-IDF + native drivers │
                                   └──────────────────────────┘
```

The same dependency-free, memory-safe Rust VM core runs on the PC and the ESP32. The device adapter provides UART transport through ESP-IDF. The VM validates structural bytecode, checks integer operations and enforces instruction, stack and call-depth budgets.

## Stack machine

The operand stack stores temporary scalar values; numbered slots store local variables. A frame tracks a call's instruction pointer and local/stack bases. Instructions push, load, store, compute, branch, invoke and return. A function call creates a VM frame rather than recursing through native Rust calls.

Bytecode uses typed instructions and local-slot declarations; every operand does not need its own dynamic type tag. The program borrows instruction bytes from the loaded image.

## Upload and invocation today

The device receives a full bounded, checksummed image, validates it and atomically replaces the previous RAM image. Invalid or interrupted uploads preserve the previous image. Invocations run one at a time; a checked fault ends the invocation without restarting the VM.

This is not yet the final event-driven runtime.

## Planned application and component lifecycle

An application will return a declarative tree of explicitly connected stateful or stateless components, inspired by Flutter. Each component owns its own state; no arbitrary shared global state. Rebuild requests are explicit. Stateless components can be optimized, and unchanged component instances may survive a Debug reload. If a component's behavior changes, replace the whole component and discard its old state.

Events carry typed data. Hot Potato handlers execute serially and must be nonblocking. Numeric rank expresses queue priority: smaller numbers run first, with stable ordering as the default. Blocking native functions can run in jobs; completion handlers can receive sequential borrows, with a single ownership-consuming handler at the end. Old jobs must not invoke handlers from newer code versions.

## Deployment and hot reload

- Debug defaults to volatile RAM and supports planned differential uploads and fine-grained code versioning.
- Release defaults to flash, without hot-reload version machinery.
- Developers may opt into flash for Debug.
- Native libraries and firmware remain installed between application updates.
- The host plans to compile offline against a target manifest and automatically upload successful edits on save.

Only full RAM-image replacement and named invocation are implemented today. The component lifecycle, scheduler, job API, driver ABI, differential hot reload and persistent application deployment remain design work.

See `docs/adr/0002-application-lifecycle.md`, `docs/adr/0003-native-libraries.md` and `docs/adr/0007-compiler-and-deployment.md` for the detailed decisions.
