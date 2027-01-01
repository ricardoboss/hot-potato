# ADR 0017 — Toolchain updates and release channels

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Versioned toolchain distribution](../0009-packaged-toolchain.md).

## Settled constraints

Versioned Windows bundles are installed per user and validated through an integrity manifest. Every project specifies a compatible SDK range. Decision (2026-12-30): "I want to make sure we get to versioned SDK libraries sooner rather than later." Prioritize independently versioned, statically linked SDK source packages and SDK selection after the clock SDK path, before prerelease verification. Shared on-device bytecode libraries and automated update delivery remain separate decisions.

A public prerelease requires a usable basic native SDK, not only the compiler and runtime foundation. Decision (2026-12-28): "I wouldn't consider releasing a prerelease without the native SDK offering basic features". The exact minimum SDK surface remains to be agreed.

## Accepted SDK selection contract (2026-12-31)

Install SDK source snapshots side by side through versioned toolchain bundles or independent SDK releases. The SDK has an independent semantic
version in `sdk/VERSION`. The shipped integrity manifest covers its core sources, target manifests and target
sources. Select the highest installed SDK that satisfies every project's SDK range in the dependency graph.
Prerelease ranges must explicitly admit prerelease versions.

Decision (2027-01-01): Each SDK declares its supported compiler semantic-version range in `sdk/COMPILER`.
Include that file in the release integrity manifest and SDK source hash. The resolver selects the highest SDK
compatible with both the project requirements and the selected compiler; a locked SDK incompatible with the compiler
requires an explicit update or a compatible CLI. The compiler also checks the contract before parsing SDK sources.
Legacy snapshots without the metadata retain their previous selection behavior. Incompatible compiler versions are reported in resolution errors.

Pin the exact SDK version and deterministic SHA-256 source hash in `hotpotato.lock`. Normal restore and read-only
editor resolution honor a compatible lock; explicit `restore --update` may select another compatible installed version.
Decision (2027-01-01): If a project's SDK requirements exclude the locked version, automatically resolve the highest
compatible installed SDK. Restore/build records the new lock; editor resolution remains read-only. Missing or
checksum-mismatched locked SDKs are still errors. During local dependency overrides, the separate override lock also
records the SDK. No automatic SDK download or registry is required.

Independent SDK releases use tags `sdk/v<version>` matching `sdk/VERSION`, with SDK-only ZIP archives and SHA-256
checksums. The standalone installer validates the release manifest and installs under `sdks/<version>` alongside
the toolchain's `versions/` directory, without changing the selected CLI, PATH or completion. Toolchain installers
continue to bundle their current SDK. Both locations participate in the same project selection and lock policy.

Decision (2027-01-01): Discover GitHub CLI releases tagged `cli/v<version>` after successful interactive human commands, before the CLI exits. Cache the results for 24 hours, share the cache across installed versions, and notify only once per eligible release. Suppress automatic checks for tooling, redirected streams and CI. The user configuration can disable automatic checks or enable prereleases; project prerelease preferences take precedence. `--check-for-updates` runs an explicit fresh check. Never install updates automatically.

The selected source library remains trusted, compiler-provided and statically linked into application bytecode.
Standalone compilation and the browser playground use the SDK embedded in the compiler. Project compilation and
editor tooling use the selected installed snapshot. Source hashing includes all core and target declarations and
target manifests; conflicting contents under the same SDK version are rejected during unlocked selection.

Device compatibility is independent of SDK selection: the host checks the actual advertised native binding ABI
and capability set before transfer, and the VM independently validates native imports before activation.

## Decisions needed

- Define the first public prerelease feature scope, release channels, version naming and artifact publication.
- Specify integrity/signature verification, update discovery, and the explicit install/upgrade/rollback workflow for the future update command.

## Acceptance criteria

- Approve the release and update contracts.
- Validate published artifacts, clean install and upgrade, failure recovery, and version selection against project constraints.
