---
title: Install Hot Potato
description: Install the CLI, SDK and local runtime to start writing Hot Potato programs.
---

Hot Potato runs on your computer as well as on embedded devices. You only need the Hot Potato toolchain to start writing and running programs.

## Prerequisites

- A computer and a text editor of your choice.
- An optional supported embedded device and USB data cable, if you want to run code on hardware.

You do not need .NET, Java, Rust, Cargo, ESP-IDF or a connected device to develop Hot Potato applications.

## Install the toolchain

The planned distribution provides an installer or setup script that installs:

- The Hot Potato CLI and compiler.
- The Hot Potato SDK, including standard libraries and target definitions.
- The local virtual machine, so you can run programs without hardware.
- The tools and runtime images needed to prepare supported embedded devices.

The installer makes the command-line tools available on your PATH. Open a terminal and check the installation:

```sh
hotpotato --help
```

:::note
The packaged installer is planned, not available yet. To try the toolchain before its release, use the [browser playground](/playground/) or [build Hot Potato from source](/reference/build-from-source/).
:::

## Choose where to run

Start on your computer with [your first program](/getting-started/first-program/). When you are ready for hardware, [prepare an embedded device](/getting-started/device/). The language and VM core are the same in both environments.
