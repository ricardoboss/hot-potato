# ADR 0013 — Incremental compiler artifacts and linking

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Compiler and deployment](../0007-compiler-and-deployment.md).

## Settled constraints

Cache compilation artifacts on the development host; statically link one application image. Recompile only affected modules and libraries, preserve transitive semantic and generic-specialization dependencies, and add no runtime overhead.

Decision (2026-12-29): "Source-file artifacts (recommended)". Cache lowered functions grouped by source file rather than whole packages. Rebuild the shared declaration model, then link one bytecode image on the host. Unchanged files within a project can reuse their artifacts when their semantic dependencies are unchanged.

Decision (2026-12-29): "Visibility-based invalidation (recommended)". Reuse independent source-file artifacts after ordinary body edits; when visible declarations or type layouts change, conservatively invalidate files that can see the affected API, including lookup ambiguities and transitive layouts. Whole-program checks and constant evaluation still operate on the complete linked program. Precise individual-symbol invalidation can follow the prerelease.

## Decisions needed

- Define the cache artifact format, dependency graph and semantic identities.
- Define cache keys, invalidation of ordinary source changes versus exported API changes, compiler/SDK/target changes, and generic specialization dependencies.
- Define integrity checks, cleanup policy, linking and relocation identities, and determinism requirements.

## Acceptance criteria

- Approve cache boundaries and invalidation/identity rules.
- Verify cold/unchanged/changed-file and changed-dependency builds, cache corruption recovery, identical clean versus cached output, and benchmark save-to-running latency.
