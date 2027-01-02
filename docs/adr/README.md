# Architecture decisions

Accepted decisions are in this directory. Pending design questions are in [provisional](provisional/).

An accepted ADR records a settled contract, not a promise that every feature is implemented. Keep open implementation work in [TODO.md](../../TODO.md). Split genuine unsettled design topics into focused provisional ADRs with the agreed constraints, decisions needed, and acceptance criteria. Promote a provisional ADR only after the outstanding contracts are settled and the required evidence is available.

## Accepted

- [0001 — Resident runtime and toolchain](0001-runtime-and-toolchain.md)
- [0002 — Application lifecycle](0002-application-lifecycle.md)
- [0003 — Native library capabilities](0003-native-libraries.md)
- [0004 — Language and deterministic ownership](0004-language-memory.md)
- [0005 — Hardware abstraction](0005-hardware-abstraction.md)
- [0006 — Function effects](0006-function-effects.md)
- [0007 — Compiler and deployment](0007-compiler-and-deployment.md)
- [0008 — Documentation website and playground](0008-developer-website.md)
- [0009 — Versioned toolchain distribution](0009-packaged-toolchain.md)

- [0013 — Incremental compiler artifacts and linking](0013-incremental-build-cache.md)
- [0019 — Shared compiler-backed language server](0019-language-server.md)
- [0020 — Markdown documentation and scoped references](0020-documentation-comments.md)

## Provisional

- [0010 — Composite representation and application memory](provisional/0010-value-layout-and-memory.md)
- [0011 — Lifecycle SDK and resource contracts](provisional/0011-lifecycle-sdk-and-limits.md)
- [0012 — Native ABI, resources, and target manifests](provisional/0012-native-abi-and-targets.md)
- [0014 — Remaining language and standard-library semantics](provisional/0014-language-semantics.md)
- [0015 — Ownership, effect proofs, and fault cleanup](provisional/0015-ownership-effects-and-fault-analysis.md)
- [0016 — Persistent deployment and power behavior](provisional/0016-persistent-deployment-and-power.md)
- [0017 — Explicit toolchain update installation](provisional/0017-toolchain-updates-and-release-channels.md)
- [0018 — Editor and debugger integration](provisional/0018-editor-and-debugger-integration.md)
