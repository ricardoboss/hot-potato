---
title: Command-line reference
description: Inspect, format, compile, upload and invoke Hot Potato programs.
---

The `hotpotato` executable is the main development tool. Run `hotpotato help` or `hotpotato help COMMAND` for actual options. PowerShell completes commands, applicable file types, options, and port names. Help, status messages, and wire traces use color in interactive terminals; redirected output remains plain text.

| Command | What it does |
| --- | --- |
| `tokens FILE` | Display lexical tokens and source locations. |
| `parse FILE` | Display the full grammar-level syntax tree. |
| `ast FILE` | Display abstract syntax without grammar scaffolding. |
| `ir FILE` | Compile and display typed intermediate instructions. |
| `highlight FILE` | Print syntax-highlighted source. |
| `format FILE` | Preview normalized formatting. |
| `compile FILE` | Write executable HPBC bytecode. |
| `run FILE FUNCTION [ARGS...]` | Compile source or run existing bytecode on the local VM. |
| `device list` | List USB serial board candidates without opening them. |
| `device setup [--port PORT]` | Install the resident runtime on the selected board. |
| `upload FILE [--port PORT]` | Compile source or upload an existing HPBC image into device RAM. |
| `invoke NAME [ARGS...] [--port PORT]` | Invoke a named function in the active device application. |
| `watch FILE [--port PORT] [--invoke NAME] [--arg VALUE]` | Compile and upload on save; optionally invoke a function. |

## Syntax inspection

```sh
hotpotato tokens examples/basics/Fibonacci.hp
hotpotato parse examples/basics/Fibonacci.hp
hotpotato ast examples/basics/Fibonacci.hp --format mermaid
hotpotato ast examples/basics/Fibonacci.hp --format mermaid-url
```

The two tree commands support `tree`, `mermaid`, and `mermaid-url`. Diagrams default to left-to-right. The Mermaid Live URL is generated locally, but opening it sends its encoded source information to an external viewer.

## Format

Use `--check` to fail when a source file needs formatting, and `--write` to change it. These flags are mutually exclusive. Invalid source is never rewritten.

## Compile

```sh
hotpotato compile examples/basics/Fibonacci.hp --output Fibonacci.hpbc
hotpotato run Fibonacci.hpbc Fibonacci 10
```

The output defaults to the input's stem with the `.hpbc` extension. The CLI invokes the portable Rust VM; no separate command is necessary.

## Device commands

All device commands use shared discovery: select the only recognized USB serial candidate automatically, prompt when several qualify, or pass --port PORT explicitly. Noninteractive commands with multiple candidates require an explicit port. Use device list to inspect all USB serial adapters.

```sh
hotpotato upload examples/basics/Fibonacci.hp
hotpotato invoke Fibonacci 10
```

Upload accepts a source file or a compiled `.hpbc` file. Invocation arguments are decimal integers; pass 0 or 1 for boolean inputs. Results are printed as signed/unsigned values or booleans. A void result prints nothing.

## Protocol debugging

```sh
hotpotato upload Fibonacci.hp --trace-protocol
hotpotato invoke Fibonacci 10 --trace-protocol
hotpotato watch Fibonacci.hp --invoke Fibonacci --arg 10 --trace-protocol
```

Tracing displays decoded outgoing and incoming messages, timing, payload lengths, checksums and runtime responses on stderr. The upload first queries runtime capabilities and rejects any bytecode format the runtime does not advertise. The product version identifies the build, rather than determining bytecode compatibility.

## Watch and upload on save

```sh
hotpotato watch Fibonacci.hp --invoke Fibonacci --arg 10
```

The command compiles once, keeps the serial connection open, and recompiles after a source save. A successful build replaces the RAM image; a failed build reports diagnostics and retains the previous application. The optional invocation prints the result after each successful upload. Repeat --arg for multiple scalar arguments. Press Ctrl+C to stop and release the port.

## Diagnostics

Syntax and compiler failures use source-highlighted diagnostic cards with identifiers, messages, file names and range markers. Runtime faults report the function and bytecode offset. Exit codes distinguish success from failure.

Project creation, package management and an integrated debugger are planned.
