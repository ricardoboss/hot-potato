---
title: Install Hot Potato
description: Build the CLI and portable VM from source.
---

Hot Potato is a statically typed language and toolchain for programming microcontrollers with a fast edit–build–upload cycle. The host compiler produces a compact bytecode image that runs on a resident VM.

## Prerequisites

- A checkout of the Hot Potato repository.
- [.NET 11 SDK](https://dotnet.microsoft.com/download/dotnet/11.0) and a Java runtime accessible as `java` to build the compiler.
- [Rust and Cargo](https://rustup.rs/) to build the portable VM.
- For device development, a USB-connected ESP32 and the ESP Rust toolchain.

The host tools have been verified on Windows x64. The VM core is portable; other platforms should build from source and run the test suites before relying on them.

## Build the tools

From the repository root:

```sh
dotnet build -c Release
cargo build --manifest-path runtime/Cargo.toml --release
```

The first .NET build downloads the pinned ANTLR generator. Later builds reuse generated code unless input files change.

```sh
dotnet run --project src/HotPotato.Cli -c Release -- --help
```

## Publish a fast-starting CLI

On Windows x64, with the Native AOT prerequisites installed:

```powershell
dotnet publish src/HotPotato.Cli -c Release -r win-x64 -p:PublishAot=true
```

The executable is in `src/HotPotato.Cli/bin/Release/net11.0/win-x64/publish/hotpotato.exe`. Add that directory to your PATH, or use its full path. The rest of the guides use `hotpotato` as shorthand. If not on PATH, replace it with `dotnet run --project src/HotPotato.Cli -c Release --` from the repository root.

The host VM executable is `runtime/target/release/hotpotato-vm.exe` (omit the extension on Unix). Add its directory to PATH as well.


In PowerShell, from the repository root, add both executables to the current terminal session without changing your system PATH:

```powershell
$env:Path = "$PWD\src\HotPotato.Cli\bin\Release\net11.0\win-x64\publish;$PWD\runtime\target\release;$env:Path"
hotpotato --help
```

## Verify the setup

```sh
dotnet test -c Release
cargo test --manifest-path runtime/Cargo.toml --release --locked
```

Continue with [your first program](/getting-started/first-program/).
