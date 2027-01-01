---
title: Install Hot Potato
description: Install the CLI, SDK and local runtime to start writing Hot Potato programs.
---

## Prerequisites

- A computer and a text editor of your choice.
- An optional supported embedded device and USB data cable, if you want to run code on hardware.

You do not need .NET, Java, Rust, Cargo, ESP-IDF or a connected device to develop Hot Potato applications.

## Install the toolchain

The [CLI bundle for Windows or Linux x64](https://github.com/ricardoboss/hot-potato/releases) includes:

- The Hot Potato CLI and compiler.
- The Hot Potato SDK, including device runtime images and setup tools.
- The local virtual machine.

Hot Potato’s own source is MIT licensed. Bundles include the license and third-party notices.

### Windows x64

Extract the ZIP into a directory, open PowerShell there, and run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
```

This execution-policy override applies only to the installer process; it does not change Windows settings. The installer makes the CLI available on your user PATH and registers PowerShell tab completion for commands, options, paths and connected ports. If PowerShell blocks profile scripts, completion will become available when your chosen PowerShell policy permits them. Open a new terminal.

### Linux x64

Use the tar.gz bundle on Debian 12 or later, or a compatible glibc-based distribution. The CLI needs the usual native system libraries (ICU, OpenSSL and zlib); for a minimal Debian 12 container, install `libicu72`, `libssl3` and `zlib1g`.

Extract the archive and run from its directory:

```sh
bash Install.sh
```

The installer verifies checksums, stores versions under `${XDG_DATA_HOME:-$HOME/.local/share}/HotPotato`, and links the current CLI from `~/.local/bin`. Add `~/.local/bin` to your PATH if it is not already there.

### Verify

Check the installation:

```sh
hotpotato --version
hotpotato --help
```

## Upgrade

Extract a later bundle and run its installer. The installer keeps the newest installed CLI as the launcher while retaining previous versions and the same user PATH entry. Projects can select compatible installed versions using their [manifest](/getting-started/projects/#cli-version-selection). A future update command will check GitHub for newer releases.

## Choose where to run

Start on your computer with [your first program](/getting-started/first-program/). When you are ready for hardware, [prepare an embedded device](/getting-started/device/).

## Editor support

See [Zed](/tools/editors/zed/) for extension installation and language-server setup.
