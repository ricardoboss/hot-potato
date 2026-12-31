---
title: build
description: Restore and build an application or library project.
---

```sh
hotpotato build
hotpotato build --configuration Release
hotpotato build path/to/project
```

Pass a project directory or `hotpotato.toml`; the current project is the default. Debug is the default configuration, and output goes under `build/debug/` or `build/release/`. Use `--target TARGET` to override the project target. See [Organize a project](/getting-started/projects/).
