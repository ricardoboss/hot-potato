---
title: Install Hot Potato
description: Install the CLI, SDK and local runtime to start writing Hot Potato programs.
---

## Prerequisites

- A computer and a text editor of your choice.
- An optional supported embedded device and USB data cable, if you want to run code on hardware.

You do not need .NET, Java, Rust, Cargo, ESP-IDF or a connected device to develop Hot Potato applications.

## Install the toolchain

The [Windows x64 CLI bundle](https://github.com/ricardoboss/hot-potato/releases) includes:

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

## Upgrade

Extract a later bundle and run its installer. The installer keeps the newest installed CLI as the launcher while retaining previous versions and the same user PATH entry. Projects can select compatible installed versions using their [manifest](/getting-started/projects/#cli-version-selection). A future update command will check GitHub for newer releases.

## Choose where to run

Start on your computer with [your first program](/getting-started/first-program/). When you are ready for hardware, [prepare an embedded device](/getting-started/device/).

## Zed language support

In a source checkout, run `.\editors\zed\Prepare-DevExtension.ps1` from the repository root. In Zed, invoke **zed: install dev extension** and select the printed directory (not `editors/zed`). Install the CLI first so Zed can launch `hotpotato lsp` from PATH. The extension supports syntax highlighting, completion, diagnostics, quick fixes, hover, navigation, references and rename. Enable `document_symbols` and `inlay_hints` for Hot Potato in your Zed settings to show breadcrumbs, the outline and inferred borrows:

```json
{
    "languages": {
        "Hot Potato": {
            "document_symbols": "on",
            "inlay_hints": { "enabled": true }
        }
    }
}
```

 Run `hotpotato restore` if a project dependency is missing.
