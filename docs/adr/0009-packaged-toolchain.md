# ADR 0009 — Versioned toolchain distribution

- **Status:** Accepted (provisional)
- **Date:** 2026-12-27

## Decision

The first installable alpha is a Windows x64 ZIP bundle with a PowerShell installer, initially 0.1.0-alpha.1 as recorded in VERSION. Include a self-contained Native AOT CLI, portable host VM, examples, prebuilt supported device runtime and optional standalone device bootstrap tool. Application developers do not install the implementation languages' SDKs or build the resident runtime themselves.

Install per user without administrator access. Validate payload checksums and install into a version-specific directory, leaving earlier versions intact. A stable current junction and user PATH entry let future installers select a newer release without changes to the developer's projects.

The owner also requested a future hotpotato update command that checks GitHub releases and offers to install a newer version. Defer that command until the release channel, integrity verification and update workflow are designed. The first bundle supports explicit upgrades with the installer.

## Verification

Run the packaged CLI and VM from a separate disposable installation directory. Verify local compilation, execution, the installed version, and repeat installation/upgrade behavior. Test upload with the existing board runtime; flashing requires a separate explicit device operation.
