---
title: install
description: Install an application in flash and start it on boot.
---

```sh
hotpotato install
hotpotato install --configuration Debug
hotpotato install Program.hpbc
```

Accepts source, a bytecode image, or an application project (current project by default). Release is the default configuration; Debug permits named invocation. The installed application starts automatically after a reboot.

Options: `--configuration Debug|Release`, `--target TARGET`, `--port PORT`, `--trace-protocol`. Check the installed and running app with `hotpotato device app status`.
