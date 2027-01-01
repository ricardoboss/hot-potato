---
title: restore
description: Restore project dependencies.
---

## Usage

```sh
hotpotato restore [<project>] [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--update` | No | Off | — | Resolve compatible SDK and Git dependencies again and update the lockfile. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato restore
hotpotato restore --update
hotpotato restore path/to/project
```

The current project is the default.
