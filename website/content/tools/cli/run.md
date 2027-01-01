---
title: run
description: Run a function in the local VM.
---

## Usage

```sh
hotpotato run <project-or-file> [<function> [<arguments>...]] [options]
hotpotato run <function> [<arguments>...]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--target` | No | Project target, if set | [Target ID](/reference/targets/) | Select device declarations for compilation. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato run Hello.hp Answer
hotpotato run Fibonacci.hpbc Fibonacci 10
hotpotato run . Monitor.Sample
```

Accepts source, an existing bytecode image, or a project. Use a fully qualified function name for project functions; in the current project the explicit input may be omitted. This command runs on the PC, not on a connected device. Native device bindings are not available in the local VM.
