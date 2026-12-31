---
title: run
description: Run a function in the local VM.
---

```sh
hotpotato run Hello.hp Answer
hotpotato run Fibonacci.hpbc Fibonacci 10
hotpotato run . Monitor.Sample
```

Accepts source, an existing bytecode image, or a project. Use a fully qualified function name for project functions; in the current project the explicit input may be omitted. This command runs on the PC, not on a connected device. Native device bindings are not available in the local VM. Use `--target TARGET` to select the target declarations when compiling.
