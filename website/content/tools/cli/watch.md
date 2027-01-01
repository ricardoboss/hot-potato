---
title: watch
description: Build and replace the application when source changes.
---

## Usage

```sh
hotpotato watch [<project-or-file>] [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--port` | When selection is ambiguous and noninteractive | Automatic discovery | Serial port | Select a connected serial device. |
| `--trace-protocol` | No | Off | — | Print decoded protocol requests and responses. |
| `--device-only` | No | Off | — | Watch device diagnostics without compiling or uploading. |
| `--full` | No | Off | — | Send the complete image after each successful build. |
| `--restart` | No | Off | — | Reinitialize application state after each successful build. |
| `--target` | No | Project target, if set | [Target ID](/reference/targets/) | Select device declarations for compilation. |
| `--invoke` | No | None | Function name | Invoke a function after a successful upload. |
| `--arg` | No | None | Scalar value | Supply function arguments; repeat for multiple values. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato watch examples/device/Fibonacci.hp --invoke Fibonacci --arg 10
hotpotato watch --device-only --trace-protocol
```

Compiles source changes, including changes in local project dependencies. A failed build retains the previous application. Uploads send the smallest available transfer on a shared connection; unchanged bytecode sends nothing.

Invoke or upload from another terminal while watch runs. Stop watch with Ctrl+C. Device setup requires exclusive access.
