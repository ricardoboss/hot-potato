# ADR 0017 — Toolchain updates and release channels

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Versioned toolchain distribution](../0009-packaged-toolchain.md).

## Settled constraints

Versioned Windows bundles are installed per user and validated through an integrity manifest. Every project specifies a compatible SDK range; the active SDK is verified across the dependency graph. Decision (2026-12-30): "I want to make sure we get to versioned SDK libraries sooner rather than later." Prioritize independently versioned, statically linked SDK source packages and SDK selection after the clock SDK path, before prerelease verification. Shared on-device bytecode libraries and automated update delivery remain separate decisions.

A public prerelease requires a usable basic native SDK, not only the compiler and runtime foundation. Decision (2026-12-28): "I wouldn't consider releasing a prerelease without the native SDK offering basic features". The exact minimum SDK surface remains to be agreed.

## Decisions needed

- Define the first public prerelease feature scope, release channels, version naming and artifact publication.
- Define SDK selection and version compatibility behavior across installed toolchains.
- Specify integrity/signature verification, update discovery, and the explicit install/upgrade/rollback workflow for the future update command.

## Acceptance criteria

- Approve the release and update contracts.
- Validate published artifacts, clean install and upgrade, failure recovery, and version selection against project constraints.
