---
title: Install Hot Potato
description: Install the CLI, SDK and local runtime to start writing Hot Potato programs.
---

## Prerequisites

- A computer and a text editor of your choice.
- An optional supported embedded device and USB data cable, if you want to run code on hardware.

You do not need .NET, Java, Rust, Cargo, ESP-IDF or a connected device to develop Hot Potato applications.

## Install the toolchain

The Windows x64 alpha distribution is a ZIP bundle with an installer that provides:

- The Hot Potato CLI and compiler.
- The Hot Potato SDK, including device runtime images and setup tools.
- The local virtual machine.

Hot Potato’s own source is MIT licensed. Bundles include the license and third-party notices.

Extract the downloaded bundle into a directory, open PowerShell there, and run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
```

This execution-policy override applies only to the installer process; it does not change Windows settings. The installer makes the CLI available on your user PATH and registers PowerShell tab completion for commands, options, paths and connected ports. If PowerShell blocks profile scripts, completion will become available when your chosen PowerShell policy permits them. Open a new terminal and check the installation:

```sh
hotpotato --version
hotpotato --help
```

:::note
The alpha package is currently built from the repository; public downloads are not available yet. If you have not received a bundle, use the [browser playground](/playground/) or [build Hot Potato from source](/reference/build-from-source/).
:::

## Upgrade

Extract a later bundle and run its installer. The installer keeps the newest installed CLI as the launcher while retaining previous versions and the same user PATH entry. Projects can select compatible installed versions using their [manifest](/getting-started/projects/#cli-version-selection). A future update command will check GitHub for newer releases.

## Choose where to run

Start on your computer with [your first program](/getting-started/first-program/). When you are ready for hardware, [prepare an embedded device](/getting-started/device/).

## Zed language support

In a source checkout, run `.\editors\zed\Prepare-DevExtension.ps1` from the repository root. In Zed, invoke **zed: install dev extension** and select the printed directory. The extension adds syntax highlighting, bracket matching, syntax-aware indentation, live compiler diagnostics, import quick fixes and context-aware completion with automatic imports for `.hp` files. Install the Hot Potato CLI first so Zed can launch `hotpotato lsp` from PATH. Opening a project never restores Git dependencies or changes its files: run `hotpotato restore` if a dependency is missing. Go to Definition opens project source and generates version-matched SDK declaration projects on demand. Find All References and Rename Symbol use resolved project declarations across saved and unsaved files; rename checks the edited snapshot for collisions and does not edit SDK stubs. Hover displays syntax-highlighted signatures and source Markdown; signature help renders the active argument documentation, and source documentation identifier references are highlighted. Namespace completion browses available imports, and unused imports receive an editor hint. Debugging remains planned.
