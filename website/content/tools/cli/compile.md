---
title: compile
description: Compile a single source file to bytecode.
---

## Usage

```sh
hotpotato compile <file> [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--output` | No | Input stem + `.hpbc` | File path | Bytecode output path. |
| `--target` | No | Project target, if set | [Target ID](/reference/targets/) | Select device declarations for compilation. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato compile Hello.hp --output Hello.hpbc
hotpotato run Hello.hpbc Answer
```

The resulting bytecode can be run in the local VM or uploaded to a compatible device.
