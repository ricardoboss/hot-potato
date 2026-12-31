---
title: Command-line reference
description: Inspect, format, compile, upload and invoke Hot Potato programs.
---

The `hotpotato` executable is the main development tool. Run `hotpotato help` or `hotpotato help COMMAND` for actual options. PowerShell completes commands, applicable file types, options, and port names. Help, status messages, and wire traces use color in interactive terminals; redirected output remains plain text.

| Command | What it does |
| --- | --- |
| `--version` | Show the running CLI version. |
| `--info` | Show CLI and SDK versions and the active project selection policy. |
| `--list-sdks` | List locally available SDK versions and locations. |
| `dev tokens FILE` | Display lexical tokens and source locations. |
| `dev parse FILE` | Display the full grammar-level syntax tree. |
| `dev ast FILE` | Display abstract syntax without grammar scaffolding. |
| `dev ir FILE` | Compile and display typed intermediate instructions. |
| `dev highlight FILE` | Print syntax-highlighted source. |
| `format [PROJECT-OR-FILES...]` | Preview normalized formatting for a project or source files. |
| `lsp` | Run the standard language server over stdin/stdout for editor integrations. |
| `new NAME [--target TARGET]` | Create a runnable application project in a new directory. |
| `compile FILE` | Write executable HPBC bytecode from one file. |
| `build [PROJECT]` | Restore and build an application or library project. |
| `package add NAME --git URL [--tag TAG]` | Add and restore a Git library (or use `--path DIR`). |
| `package remove NAME` | Remove a dependency and restore the remaining graph. |
| `restore [PROJECT] [--update]` | Restore dependencies; optionally resolve Git references again. |
| `run [INPUT] FUNCTION [ARGS...]` | Run a function from source, bytecode, or an application project. |
| `device list` | List USB serial board candidates without opening them. |
| `device setup [--port PORT]` | Install the resident runtime on the selected board. |
| `device time status [--port PORT]` | Show device UTC, NTP status and local offset. |
| `device time offset +01:00 [--port PORT]` | Persist an explicit local UTC offset independently of the NTP server. |
| `device time configure SERVER [--port PORT]` | Save an NTP server hostname or IPv4 address. Defaults to pool.ntp.org. |
| `upload [INPUT] [--port PORT] [--full]` | Compile and upload source or a project, or upload an existing HPBC image. |
| `install [INPUT] [--configuration CONFIG]` | Install an app in flash (Release by default), activate it and start it on boot. |
| `device app status` | Show the persistent and running application fingerprints. |
| `invoke NAME [ARGS...] [--port PORT]` | Invoke a named function in the active device application. |
| `watch [INPUT] [--port PORT] [--full] [--restart] [--invoke NAME] [--arg VALUE]` | Build and upload source or project changes; `--restart` resets component state; optionally invoke a function. |

Project commands resolve the CLI using `hotpotato.toml`. If an unpinned project has no compatible installed CLI, an interactive terminal offers to pin the newest installed version. Non-interactive commands report the suggested edit without changing the manifest.

Source-file commands use an available CLI explicitly pinned by the nearest project manifest, or the running CLI otherwise. Version, help and device commands work independently of project configuration.

## Syntax inspection

```sh
hotpotato dev tokens examples/basics/Fibonacci.hp
hotpotato dev parse examples/basics/Fibonacci.hp
hotpotato dev ast examples/basics/Fibonacci.hp --format mermaid
hotpotato dev ast examples/basics/Fibonacci.hp --format mermaid-url
```

The two tree commands support `tree`, `mermaid`, and `mermaid-url`. Diagrams default to left-to-right. The Mermaid Live URL is generated locally, but opening it sends its encoded source information to an external viewer.

## Format

Without arguments, format the current project's own source files. Provide a project directory, manifest, or source file paths to select inputs. Use `--check` to fail when a source file needs formatting, and `--write` to change it. These flags are mutually exclusive. Invalid source is never rewritten.

## Compile

```sh
hotpotato compile examples/basics/Fibonacci.hp --output Fibonacci.hpbc
hotpotato run Fibonacci.hpbc Fibonacci 10
```

The output defaults to the input's stem with the `.hpbc` extension.

## Project build

```sh
hotpotato build
hotpotato restore --update
hotpotato run Monitor.Sample
hotpotato upload
hotpotato watch --invoke Monitor.Sample
```

Project commands accept a directory or `hotpotato.toml`; the current project is the default. Use fully qualified function names when invoking project functions. Build output goes under `build/debug/` or `build/release/`. See [Organize a project](/getting-started/projects/).

## Device commands

All device commands use shared discovery: select the only recognized USB serial candidate automatically, prompt when several qualify, or pass --port PORT explicitly. Noninteractive commands with multiple candidates require an explicit port. Use device list to inspect all USB serial adapters.

```sh
hotpotato upload examples/device/Fibonacci.hp
hotpotato invoke Fibonacci 10
```

Upload accepts a source file, compiled `.hpbc` file, or an application project. Every deployable image requires an entry point; Debug invocation accepts public nonblocking functions. Invocation arguments are decimal integers; pass 0 or 1 for boolean inputs. Scalar results print as signed/unsigned values or booleans; structs print named fields, enums and `Result<T, E>` print the active case and its payload, strings print quoted text, and lists print their elements. A void result prints nothing. Opaque native handles are not displayed. Structured results require a Debug build and support up to eight nested type levels.

For example, invoke a function that returns a typed result:

```hotpotato-run Read | Ok(7)
enum ReadError { Unavailable }

public Result<u32, ReadError> Read() {
    return Ok(<u32>7);
}
```

## Protocol debugging

```sh
hotpotato upload examples/device/Fibonacci.hp --trace-protocol
hotpotato invoke Fibonacci 10 --trace-protocol
hotpotato watch examples/device/Fibonacci.hp --invoke Fibonacci --arg 10 --trace-protocol
```

On supported hardware, the trace includes the last reset reason and main-task stack budget. When a connected device crashes, traced commands or watchers report available UART panic output, including its native backtrace. Brownout and power-glitch reasons are reported only when the hardware detects them; a complete power loss cannot preserve a serial log.

Trace output on stderr shows direction, message type, decoded data and response time (for example, `→ Upload: 340 bytes (bytecode v1)` or `→ Patch: 83 bytes → 340 bytes`). The first upload negotiates runtime capabilities; subsequent uploads on the same connection reuse them. Every image must be compatible.

## Watch and upload on save

```sh
hotpotato watch examples/device/Fibonacci.hp --invoke Fibonacci --arg 10
```

The command compiles source changes, including changes in local project dependencies. Uploads send the smallest available transfer on a shared connection; unchanged bytecode sends nothing. Use --full to force a complete transfer. A failed build retains the previous application. Repeat --arg for multiple function arguments. Invoke or upload from another terminal while watch runs; runtime commands share the per-device connection. Stop watch with Ctrl+C. Device setup requires exclusive access.

## Diagnostics

Syntax and compiler failures use source-highlighted diagnostic cards with identifiers, messages, file names and range markers. Runtime faults report the function and bytecode offset. Exit codes distinguish success from failure.

Project templates, a package registry and an integrated debugger are planned.
