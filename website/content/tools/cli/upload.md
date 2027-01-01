---
title: upload
description: Validate and replace the device application in RAM.
---

## Usage

```sh
hotpotato upload [<project-or-file>] [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--port` | When selection is ambiguous and noninteractive | Automatic discovery | Serial port | Select a connected serial device. |
| `--trace-protocol` | No | Off | — | Print decoded protocol requests and responses. |
| `--full` | No | Off | — | Send the complete image. |
| `--restart` | No | Off | — | Restart the application and reset its state. |
| `--target` | No | Project target, if set | [Target ID](/reference/targets/) | Select device declarations for compilation. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato upload
hotpotato upload examples/device/Fibonacci.hp
hotpotato upload Program.hpbc --full
```

Accepts source, compiled `.hpbc` or a project (current project by default). Every deployed application needs an entry point. Uploads send the smallest available transfer on a shared connection; unchanged bytecode sends nothing.

For persistent deployment use [install](/tools/cli/install/).
