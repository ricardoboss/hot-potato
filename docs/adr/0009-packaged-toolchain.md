# ADR 0009 — Versioned toolchain distribution

- **Status:** Accepted
- **Date:** 2026-12-27

## Decision

The first installable alpha is a Windows x64 ZIP bundle with a PowerShell installer, initially 0.1.0-alpha.1 as recorded in VERSION. Include only the Native AOT CLI, portable host VM, Rust flashing backend, prebuilt supported device runtime, independently versioned SDK source snapshot, PowerShell completion, integrity manifest and required notices. Guides and examples are distributed separately through the repository and website. Application developers do not install the implementation languages' SDKs or build the resident runtime themselves.

Install per user without administrator access. The installer registers PowerShell completion and exposes run, device list, device setup, upload and watch through the main CLI. Device setup, upload, invoke and watch all use shared passive USB discovery. Select the sole recognized candidate automatically, prompt for a selection when several qualify, and allow explicit --port overrides. When multiple candidates qualify in a noninteractive session, require a port. Validate payload checksums and install into a version-specific directory, leaving earlier versions intact. A stable current junction and user PATH entry select the newest installed semantic version, including prerelease versions, as the launcher. Installing an older release retains that launcher.

Include the short Git commit hash in the build version, archive filename, CLI informational/Product Version and installation directory. Record the full SHA in the release manifest and reject packaging from modified source. The owner also requested a future hotpotato update command that checks GitHub releases and offers to install a newer version. The release channel, integrity verification and update workflow are deferred to [ADR 0017](provisional/0017-toolchain-updates-and-release-channels.md). The first bundle supports explicit upgrades with the installer.

## Project CLI selection (2026-12-31)

Project commands select a locally installed CLI before execution. The root `hotpotato.toml` can specify an exact semantic version in `[toolchain].cli`, an optional `roll-forward` policy and an optional `allow-prerelease` boolean. Without a pin, select the latest stable version across all installed majors. A prerelease pin is explicit intent; an unpinned project needs `allow-prerelease = true` to select an alpha if no stable version is installed. Prerelease scaffolds opt in explicitly.

The default for a pin is `disable`. Policies `patch`, `minor`, `major`, `latestPatch`, `latestMinor` and `latestMajor` support forward selection, never a downgrade. Patch prefers the exact version when available; minor and major choose the nearest permitted major/minor and highest patch. Latest policies choose the highest permitted version. Build metadata can identify an exact build; otherwise it is ignored for semantic precedence. A deterministic metadata ordering breaks ties. CLI and SDK version constraints are independent.

Pass original arguments, current working directory, inherited standard streams and exit code through to the selected CLI, without recursive selection. Source-development executables, version, help, device commands and completion run directly. Source-file commands and LSP use an available explicit CLI pin from the nearest project manifest; otherwise they run directly. Project-required commands enforce the full selection policy. If no compatible installed CLI exists for an unpinned project, offer an exact pin to the newest installed CLI; apply it only after interactive confirmation, then resume the command. Non-interactive commands report the proposed edit without changing the manifest. No releases are downloaded implicitly. Report the selected toolchain, a differing launcher, and selection policy and source in `hotpotato --info`. List installations separately with `--list-clis` and `--list-sdks`.

## Independent package builds (2027-01-01)

Build the Windows host tools and the ESP32 firmware as independent artifacts in parallel, using Windows for Native AOT and Linux for the ESP toolchain. Assemble the existing Windows distribution from both artifacts. Each artifact must identify the same committed revision and product version, and its complete file inventory must pass checksum verification. Preserve the single-command local packaging workflow and separate host/firmware dependency notices.

## Linux distribution (2027-01-01)

Ricardo approved self-contained tar.gz bundles with a shell installer on 2027-01-01. Use the same versioned layout as Windows under `${XDG_DATA_HOME:-$HOME/.local/share}/HotPotato`; expose the current version through `$HOME/.local/bin/hotpotato`. No administrator access, .NET SDK, or PowerShell is required to install. Validate checksums before activation and retain older versions. Do not edit shell startup files automatically.

Use Ubuntu 26.04 CI runners to test the compiler, VM and flasher on Linux as well as Windows. Build Linux release binaries in an Ubuntu 22.04 container (glibc 2.35) and exercise clean installation and execution under Debian 12, the agreed minimum compatibility target. Debian 13 is also a target; Raspberry Pi ARM32 and ARM64 host builds, checked bundles, clean installation, compilation and VM execution passed in emulated Debian 12 containers. ARMv7 and ARM64 bundles may be published as experimental from 0.2.0, with clean installation and execution under Debian emulation required for each release. Physical Raspberry Pi acceptance remains deferred (2027-01-02). The Linux and Windows bundles independently share the verified firmware artifact and their matching SDK snapshot.

## Verification

Run the packaged CLI and VM from a separate disposable installation directory. Verify local compilation, execution, the installed version, and repeat installation/upgrade behavior. Test upload with the existing board runtime; flashing requires a separate explicit device operation.
