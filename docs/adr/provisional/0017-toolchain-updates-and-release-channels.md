# ADR 0017 — Explicit toolchain update installation

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Versioned toolchain distribution](../0009-packaged-toolchain.md).

## Settled constraints

Side-by-side CLI and SDK versions, project selection, SDK lock/compiler compatibility, independent release tags, integrity-checked packages and opt-out daily CLI release notifications are accepted and implemented; their contracts are in ADR 0009. The notification never installs anything. Manual installers validate bundles and retain older versions. The initial public prerelease and stable release scope is no longer an open decision.

## Decisions needed

- Define an explicit opt-in update command, artifact selection and authenticity/integrity verification.
- Define interrupted install recovery, version activation, rollback and whether/how separate SDK or extension updates participate. Do not silently modify project pins or firmware.

## Acceptance criteria

- Test upgrade, failed download/verification/install, rollback and project selection under the agreed explicit update workflow.
- Preserve the existing daily notification and manual installation behavior.

Explicit update installation remains later work.
