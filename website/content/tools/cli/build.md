---
title: build
description: Restore and build an application or library project.
---

## Usage

```sh
hotpotato build [<project>] [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--configuration` | No | `Debug` | `Debug`, `Release` | Select the build configuration. |
| `--target` | No | Project target, if set | [Target ID](/reference/targets/) | Select device declarations for compilation. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato build
hotpotato build --configuration Release
hotpotato build path/to/project
```

Pass a project directory or `hotpotato.toml`; the current project is the default. Output goes under `build/debug/` or `build/release/`. See [Organize a project](/getting-started/projects/).
