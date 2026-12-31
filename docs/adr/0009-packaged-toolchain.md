# ADR 0009 — Versioned toolchain distribution

- **Status:** Accepted
- **Date:** 2026-12-27

## Decision

The first installable alpha is a Windows x64 ZIP bundle with a PowerShell installer, initially 0.1.0-alpha.1 as recorded in VERSION. Include only the Native AOT CLI, portable host VM, Rust flashing backend, prebuilt supported device runtime, independently versioned SDK source snapshot, PowerShell completion, integrity manifest and required notices. Guides and examples are distributed separately through the repository and website. Application developers do not install the implementation languages' SDKs or build the resident runtime themselves.

Install per user without administrator access. The installer registers PowerShell completion and exposes run, device list, device setup, upload and watch through the main CLI. Device setup, upload, invoke and watch all use shared passive USB discovery. Select the sole recognized candidate automatically, prompt for a selection when several qualify, and allow explicit --port overrides. When multiple candidates qualify in a noninteractive session, require a port. Validate payload checksums and install into a version-specific directory, leaving earlier versions intact. A stable current junction and user PATH entry let future installers select a newer release without changes to the developer's projects.

Include the short Git commit hash in the build version, archive filename, CLI informational/Product Version and installation directory. Record the full SHA in the release manifest and reject packaging from modified source. The owner also requested a future hotpotato update command that checks GitHub releases and offers to install a newer version. The release channel, integrity verification and update workflow are deferred to [ADR 0017](provisional/0017-toolchain-updates-and-release-channels.md). The first bundle supports explicit upgrades with the installer.

## Verification

Run the packaged CLI and VM from a separate disposable installation directory. Verify local compilation, execution, the installed version, and repeat installation/upgrade behavior. Test upload with the existing board runtime; flashing requires a separate explicit device operation.
