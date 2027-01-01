---
title: Command-line reference
description: Hot Potato CLI commands and global options.
---

## Usage

```sh
hotpotato [command] [options]
hotpotato <command> --help
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--version` | No | Off | — | Show the running CLI version. |
| `--info` | No | Off | — | Show the resolved toolchain, platform and selection policy. |
| `--list-clis` | No | Off | — | List installed CLI versions and locations. |
| `--list-sdks` | No | Off | — | List locally available SDK versions and locations. |
| `--check-for-updates` | No | Off | — | Check GitHub for newer eligible CLI releases immediately. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

Use `hotpotato --help` or `hotpotato COMMAND --help` for the installed CLI's options. PowerShell completes commands, applicable file types, options and port names.

Project commands resolve the CLI using `hotpotato.toml`. If an unpinned project has no compatible installed CLI, an interactive terminal offers to pin the newest installed version. Noninteractive commands report the suggested edit without changing the manifest.

Source-file commands use an available CLI explicitly pinned by the nearest project manifest, or the running CLI otherwise. Version, help and device commands work independently of project configuration.

## Commands

| Command | What it does |
| --- | --- |
| [`new`](/tools/cli/new/) | Create a runnable application project. |
| [`compile`](/tools/cli/compile/) | Compile a single source file to bytecode. |
| [`build`](/tools/cli/build/) | Restore and build an application or library project. |
| [`restore`](/tools/cli/restore/) | Restore project dependencies. |
| [`package`](/tools/cli/package/) | Add or remove a project library. |
| [`run`](/tools/cli/run/) | Run a function in the local VM. |
| [`device`](/tools/cli/device/) | Discover, provision and inspect embedded devices. |
| [`upload`](/tools/cli/upload/) | Validate and replace the device application in RAM. |
| [`install`](/tools/cli/install/) | Install an application in flash and start it on boot. |
| [`watch`](/tools/cli/watch/) | Build and replace the application when source changes. |
| [`invoke`](/tools/cli/invoke/) | Invoke a named function in the active Debug device application. |
| [`format`](/tools/cli/format/) | Normalize source whitespace and indentation. |
| [`lsp`](/tools/cli/lsp/) | Run the Hot Potato language server. |
| [`dev`](/tools/cli/dev/) | Inspect source and compiler internals. |

## Diagnostics and protocol tracing

Syntax and compiler failures include diagnostic identifiers, file names and source ranges. Runtime faults report the function and bytecode offset. Exit codes distinguish success from failure. Output uses color in interactive terminals and plain text when redirected.

Use `--trace-protocol` with device commands to see the decoded requests, responses and response times. On supported hardware the trace includes reset reason, main-task stack budget and available native panic output. A complete power loss cannot preserve a serial log. Runtime capabilities are negotiated before image transfer; every image must be compatible.
