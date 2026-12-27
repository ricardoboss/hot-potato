# Hot Potato for Windows x64

This package contains the native Hot Potato compiler and CLI, the local VM, examples, and the resident classic ESP32 runtime. No .NET SDK, Java, Rust, Cargo or Python installation is needed for use.

## Install

Extract the ZIP and open PowerShell in its directory. Run:

```powershell
.\Install.ps1
```

The installer verifies the payload checksums, stores the version under %LOCALAPPDATA%\HotPotato\versions, and switches the current junction to it. It adds the stable current\bin directory to your user PATH. Restart terminals that were already open. To upgrade, extract and run the installer from a newer bundle; previous versions remain installed.

## Run locally

Copy the examples folder or a single example to any working directory, then run:

```powershell
hotpotato --version
hotpotato compile Fibonacci.hp
hotpotato-vm Fibonacci.hpbc Fibonacci 10
```

Expected result: 55. The browser playground, advanced language features and full component-level hot reload are separate from this installable scalar compiler and VM.

## Optional ESP32

The ESP32 device must already have the resident runtime. If it does not, close serial monitors, connect a supported classic ESP32 over USB, and explicitly run the included firmware setup utility. This replaces the existing firmware; it does not run during installation.

```powershell
hotpotato-flash.ps1 -Port COM3
hotpotato upload Fibonacci.hp --port COM3
hotpotato invoke Fibonacci 10 --port COM3
hotpotato watch Fibonacci.hp --port COM3 --invoke Fibonacci --arg 10
```

Use the actual device port. On save, watch compiles and uploads successfully built bytecode, while invalid source leaves the previous application active. Press Ctrl+C to stop.

## Build a distribution (contributors)

Build the ESP32 release firmware using the toolchain documented in runtime/README.md. Pass the artifact directory containing hotpotato-esp32, bootloader.bin and partition-table.bin to:

```powershell
.\packaging\Build-Windows.ps1 -FirmwareDir <ESP32-release-artifact-directory>
```

The current release version is read from VERSION. The build requires committed source, appends the short Git revision to the bundle name and CLI Product Version, and includes the full revision in release.json. The bundle ZIP and SHA-256 file are in dist/. The pinned Espressif standalone flashing utility is downloaded from its [official release](https://github.com/espressif/esptool/releases/tag/v5.3.1); the vendor license and README are included. Its corresponding source is available from the release link.
