# ADR 0013 — Incremental compiler artifacts and linking

- **Status:** Accepted
- **Date:** 2026-12-28
- **Accepted:** 2026-12-29
- **Extends:** [Compiler and deployment](0007-compiler-and-deployment.md).

## Decision

Cache compilation artifacts on the development host; statically link one application image. Recompile affected source files and libraries, preserve transitive semantic and generic-specialization dependencies, and add no device-side runtime overhead.

Decision (2026-12-29): "Source-file artifacts (recommended)". Cache lowered functions grouped by source file rather than whole packages. Rebuild the shared declaration model, then link one bytecode image on the host. Unchanged files within a project can reuse their artifacts when their semantic dependencies are unchanged.

Decision (2026-12-29): "Visibility-based invalidation (recommended)". Reuse independent source-file artifacts after ordinary body edits; when visible declarations or type layouts change, conservatively invalidate files that can see the affected API, including lookup ambiguities and transitive layouts. Whole-program checks and constant evaluation still operate on the complete linked program. Precise individual-symbol invalidation can follow the prerelease.

Decision (2026-12-29): "Persistent project-local IR cache (recommended)". Store versioned lowered IR artifacts in the ignored project build directory so builds, uploads and watch can reuse them. Validate identity and content integrity; discard corrupt or incompatible entries and compile normally. No device cache or bytecode-format change.

## Host cache contract

- One replaceable artifact per source identity (package, namespace, relative and source-map paths) in `build/cache/ir`. The artifact contains source-generated JSON for typed IR with a SHA-256 key and payload digest; writes replace the previous file atomically. Old artifacts for removed files are not linked and can be cleared by removing the ignored build cache. Delete the cache to force a clean build.
- The key includes compiler, syntax and grammar module identities, the embedded SDK content, source contents and the expected symbolic function sequence. Hash the declarations of the source's package and visible transitive dependency packages, including imports, generic type declarations, fields, defaults, signatures and effects, but exclude ordinary function bodies. Inherited component methods additionally depend on the description and state packages. Target-dependent compilation inputs must participate in the key when introduced.
- Cache file-local successful lowering only; rerun declaration binding, whole-program effect and resource analysis, constant evaluation, component fingerprints and the final link. Reconstruct the original function order to preserve relocation identities and source maps. Debug and Release share typed IR, while final emission chooses the configuration.
- Treat missing, corrupt and unreadable artifacts as misses; never require a cache for successful compilation. The cache is local to the trusted compiler host, not a way to accept untrusted IR. Watch retains parsed syntax and verified typed IR in memory for the current project snapshot; removed sources leave the in-memory cache.

## Implementation evidence

- Clean and cached bytecode and source maps match across cold, unchanged, local-body and transitive generic layout edits. A new visible ambiguous declaration produces a compilation error; damaged artifacts rebuild; a warm watch reuses unchanged syntax and IR.
- The actual ranked native-job fixture builds twice with the same cache artifact and identical verified bytecode; Release excludes debug invocation independently of cache reuse.
- The Native AOT CLI was tested with independent process builds and on the ESP32. A 750-function unchanged host build improved from 404 to 285 ms (median of three samples). Small standalone builds remained similar. A 32,737-byte five-file ESP32 application uploaded successfully; median 81-byte patch compile-and-upload improved from 242 to 178 ms. No runtime image format changed. See [measurements](../../benchmarks/README.md).
