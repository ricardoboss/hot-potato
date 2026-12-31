---
title: upload
description: Validate and replace the device application in RAM.
---

```sh
hotpotato upload
hotpotato upload examples/device/Fibonacci.hp
hotpotato upload Program.hpbc --full
```

Accepts source, compiled `.hpbc` or a project (current project by default). Every deployed application needs an entry point. Uploads send the smallest available transfer on a shared connection; unchanged bytecode sends nothing. `--full` sends the entire image and `--restart` resets application state.

Use `--target TARGET`, `--port PORT` or `--trace-protocol` as needed. For persistent deployment use [install](/tools/cli/install/).
