# Hot Potato distribution

The distribution contains the native Hot Potato compiler and CLI, the local VM, standalone Rust flashing backend, resident classic ESP32 runtime, completion script, integrity manifest and required third-party notices. The build collects notices from the exact NuGet, Rust and ESP-IDF component inventory, includes the standard-library notices, and verifies the dependency license files. SDK Markdown ships alongside the declarations; tutorials and examples live in the source repository and website.

## Install

### Windows x64

Extract the ZIP and open PowerShell in its directory. Run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
```

The process-only execution-policy override does not change Windows settings. The installer verifies checksums, stores the build under %LOCALAPPDATA%\HotPotato\versions, and keeps the current junction pointed at the newest installed semantic release. It adds the stable current\bin directory to your user PATH and registers the PowerShell completion script in your user profile. Restart any open terminals. Use -NoCompletion to leave your profile unchanged; dot-source hotpotato-completion.ps1 manually from the installed bin directory. For an upgrade, extract and run the installer from a later bundle; previous versions remain installed.

### Linux x64, experimental ARMv7 and ARM64

Extract the tar.gz bundle and run `bash Install.sh`. The installer verifies the payload and installs side-by-side versions under `${XDG_DATA_HOME:-$HOME/.local/share}/HotPotato`, with a launcher in `~/.local/bin`. Add that directory to PATH if needed. No administrator access, .NET or PowerShell is required. Debian 12-compatible binaries are built in an Ubuntu 22.04 container. A minimal Debian 12 container needs `libicu72`, `libssl3` and `zlib1g`.

## Run locally

Copy the Fibonacci example from the repository into a working directory, then run:

```powershell
hotpotato --version
hotpotato run Fibonacci.hp Fibonacci 10
```

Expected result: 55.

## Optional ESP32

List connected USB serial device candidates without resetting or flashing any board:

```powershell
hotpotato device list
```

Copy the device version of Fibonacci (`examples/device/Fibonacci.hp`) into your working directory. To install the resident runtime once, confirm the firmware replacement. If the device already runs the matching runtime, skip this command.

```powershell
hotpotato device setup
hotpotato upload Fibonacci.hp --trace-protocol
hotpotato invoke Fibonacci 10 --trace-protocol
hotpotato watch Fibonacci.hp --invoke Fibonacci --arg 10 --trace-protocol
```

One recognized USB serial candidate is selected automatically; if several qualify, choose one or pass --port COM3 explicitly. On save, watch uploads successful builds using the smallest available transfer. Use --full to force a complete transfer. Invoke or upload from another terminal without stopping watch. Device setup needs exclusive access. Press Ctrl+C to stop watch.

## Build a distribution (contributors)

Set up the compiler, Rust and ESP toolchains as documented in the repository. Run from the repository root:

```powershell
.\packaging\Build-Windows.ps1
```

The build automatically resolves the ESP toolchain libclang directory and exposes its DLL dependencies in the build process. The release version is read from VERSION, and the same build version is embedded in the CLI and Rust VM. The build requires committed source, appends the short Git revision to the bundle name and Product Version, and includes the full revision in release.json. The bundle ZIP and SHA-256 file are in dist/. After a successful build, only the new bundle and two most recent previous generated bundles with checksums are retained. Other artifacts are untouched. Espressif's standalone image converter is a checksum-pinned build-time dependency only; it is not installed with Hot Potato.

The release workflow builds Windows and Linux host tools independently of the ESP32 firmware, then assembles platform-specific bundles from the matching artifacts. The Linux host build runs in an Ubuntu 22.04 container to retain Debian 12 compatibility. To reproduce the separate stages locally:

```powershell
.\packaging\Build-WindowsHost.ps1 -OutputDirectory dist/host
.\packaging\Build-Firmware.ps1 -OutputDirectory dist/firmware
.\packaging\Build-Windows.ps1 -HostArtifacts dist/host -FirmwareArtifacts dist/firmware
```

Each stage records the complete source revision, product version and file checksums. Assembly rejects mismatched or modified artifacts. On Linux, source the espup export script before the firmware build. Run `pwsh -File packaging/Test-ReleaseArtifacts.ps1` to exercise this integrity contract.

Before the next public release, run the manual release preview to verify the Linux firmware job, cross-platform assembly and timing. A successful local Windows bundle does not exercise the Linux runner.

## Raspberry Pi package candidates

ARMv7 and ARM64 releases are experimental until verified on physical Raspberry Pi hardware. The release workflow checks both through clean installation, project build and VM execution in emulated Debian 12 containers. Build the ARM cross-toolchain image from the Linux x64 build image:

```sh
docker build -f packaging/LinuxHost.Dockerfile --build-arg DOTNET_VERSION=11.0.100 --build-arg RUST_VERSION=1.99.1 -t hotpotato-linux-build:local packaging
docker build -f packaging/LinuxArmHost.Dockerfile -t hotpotato-linux-arm-build:local packaging
```

In the ARM build container, use a committed checkout and the matching firmware artifact:

```sh
pwsh -File packaging/Build-Host.ps1 -Platform linux-x64 -OutputDirectory dist/host-x64
pwsh -File packaging/Build-Host.ps1 -Platform linux-arm64 -OutputDirectory dist/host-arm64
pwsh -File packaging/Build-Linux.ps1 -Platform linux-arm64 -HostArtifacts dist/host-arm64 -AssemblyHostArtifacts dist/host-x64 -FirmwareArtifacts dist/firmware
```

For Raspberry Pi 2 use `linux-arm` instead of `linux-arm64`. The assembly tool runs on x64; the packaged host tools run on the target architecture. Verify installation and execution in the intended environment. A cross-build alone is not hardware acceptance.

## Clean-install acceptance (maintainers)

On Windows with Windows Sandbox enabled, run the offline first-user smoke test against a built bundle:

```powershell
.\packaging\Test-WindowsSandbox.ps1 -Bundle .\dist\hotpotato-VERSION-win-x64.zip
```

The test uses a blank Sandbox with the bundle mapped read-only, writes results to a separate directory, and leaves the existing installation untouched. Close the Sandbox after inspecting the result.

## Release preview

Run the CLI release workflow manually against a branch without publishing a GitHub release or deploying Pages:

```sh
gh workflow run cli-release.yml --ref <branch>
```

The preview runs the same tests, Windows and Linux x64/ARM packaging, and documentation build as a tag-triggered release and uploads the candidate artifacts. Only a matching `cli/v<version>` tag push enables publication and deployment.
