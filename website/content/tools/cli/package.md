---
title: package
description: Add or remove a project library.
---

## Add

```sh
hotpotato package add MyLibrary --path ../MyLibrary
hotpotato package add MyLibrary --git https://example.com/library.git --tag v1.0.0
```

Select a local library using `--path`, or a Git repository using `--git`. For Git dependencies, use `--branch`, `--tag`, or `--rev` to select a reference, and `--subdir` for a library inside the repository.

## Remove

```sh
hotpotato package remove MyLibrary
```

Both commands restore the resulting dependency graph. Use `--project PROJECT` to select a project other than the current one.
