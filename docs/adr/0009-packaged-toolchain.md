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

Pass original arguments, current working directory, inherited standard streams and exit code through to the selected CLI, without recursive selection. Source-development executables, version, help, device commands and completion run directly. Source-file commands and LSP use an available explicit CLI pin from the nearest project manifest; otherwise they run directly. Project-required commands enforce the full selection policy. If no compatible installed CLI exists for an unpinned project, offer an exact pin to the newest installed CLI; apply it only after interactive confirmation, then resume the command. Non-interactive commands report the proposed edit without changing the manifest. No releases are downloaded implicitly. Report the launcher, selected version and selection source in `hotpotato --info`.

## Independent package builds (2027-01-01)

Build the Windows host tools and the ESP32 firmware as independent artifacts in parallel, using Windows for Native AOT and Linux for the ESP toolchain. Assemble the existing Windows distribution from both artifacts. Each artifact must identify the same committed revision and product version, and its complete file inventory must pass checksum verification. Preserve the single-command local packaging workflow and separate host/firmware dependency notices.

## Verification

Run the packaged CLI and VM from a separate disposable installation directory. Verify local compilation, execution, the installed version, and repeat installation/upgrade behavior. Test upload with the existing board runtime; flashing requires a separate explicit device operation.
