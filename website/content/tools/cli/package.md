---
title: package
description: Add or remove a project library.
---

## Usage

```sh
hotpotato package add <name> [options]
hotpotato package remove <name> [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--project` | No | `.` | Directory or manifest | Project directory or manifest for either subcommand. |
| `--path` | One of path or git | — | Directory | Local library directory relative to the project (add only). |
| `--git` | One of path or git | — | URL or path | Git repository URL or local repository path (add only). |
| `--branch` | No | Repository default | Branch name | Git branch (add only). |
| `--tag` | No | — | Tag name | Git tag (add only). |
| `--rev` | No | — | Commit hash | Git commit (add only). |
| `--subdir` | No | Repository root | Relative directory | Library directory inside the Git repository (add only). |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

### Add

```sh
hotpotato package add MyLibrary --path ../MyLibrary
hotpotato package add MyLibrary --git https://example.com/library.git --tag v1.0.0
```

Select a local library using `--path`, or a Git repository using `--git`. For Git dependencies, use `--branch`, `--tag`, or `--rev` to select a reference, and `--subdir` for a library inside the repository.

### Remove

```sh
hotpotato package remove MyLibrary
```

Both commands restore the resulting dependency graph.
