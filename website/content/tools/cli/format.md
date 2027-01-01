---
title: format
description: Normalize source whitespace and indentation.
---

## Usage

```sh
hotpotato format [<project-or-files>...] [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--write` | No | Off | — | Write formatted source back to the files. |
| `--check` | No | Off | — | Fail unless source is already formatted. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato format
hotpotato format --check
hotpotato format Hello.hp --write
```

Without arguments, format previews the current project's own source files. Provide a project directory, manifest, or source paths to select inputs. The `--check` and `--write` flags are mutually exclusive. Invalid source is never rewritten. Formatting preserves line breaks and indents block and unbraced control-flow bodies.
