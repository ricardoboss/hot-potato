---
title: new
description: Create a runnable application project.
---

## Usage

```sh
hotpotato new <name> [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--target` | No | None | [Target ID](/reference/targets/) | Set the new project’s device target. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato new Hello
hotpotato new Clock --target lilygo-t5-v2-4-q299-a
```

Creates a new directory containing a project manifest and source. See [Organize a project](/getting-started/projects/).
