---
title: install
description: Install an application in flash and start it on boot.
---

## Usage

```sh
hotpotato install [<project-or-file>] [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--port` | When selection is ambiguous and noninteractive | Automatic discovery | Serial port | Select a connected serial device. |
| `--configuration` | No | `Release` | `Debug`, `Release` | Select build configuration. |
| `--trace-protocol` | No | Off | — | Print decoded protocol requests and responses. |
| `--target` | No | Project target, if set | [Target ID](/reference/targets/) | Select device declarations for compilation. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato install
hotpotato install --configuration Debug
hotpotato install Program.hpbc
```

Accepts source, a bytecode image, or an application project (current project by default). Debug permits named invocation. The installed application starts automatically after a reboot.

Check the installed and running app with `hotpotato device app status`.
