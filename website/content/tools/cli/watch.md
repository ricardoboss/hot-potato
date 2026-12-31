---
title: watch
description: Build and replace the application when source changes.
---

```sh
hotpotato watch examples/device/Fibonacci.hp --invoke Fibonacci --arg 10
hotpotato watch --device-only --trace-protocol
```

Compiles source changes, including changes in local project dependencies. A failed build retains the previous application. Uploads send the smallest available transfer on a shared connection; unchanged bytecode sends nothing.

- `--full`: send the complete image on every successful build.
- `--restart`: reinitialize application state after every successful build.
- `--device-only`: watch diagnostics without compiling or uploading.
- `--invoke NAME` and repeated `--arg VALUE`: invoke a function after deployment.
- `--target TARGET`, `--port PORT` and `--trace-protocol`: select target, device and protocol tracing.

Invoke or upload from another terminal while watch runs. Stop watch with Ctrl+C. Device setup requires exclusive access.
