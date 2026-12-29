# ADR 0018 — Editor and debugger integration

- **Status:** Proposed
- **Date:** 2026-12-28

The initial shared language-server and Zed completion/diagnostics contract is settled in [ADR 0019](../0019-language-server.md).

## Requirements

- Richer project, source tree, dependency and SDK presentation; symbol navigation.
- Integrate build/run, device discovery, deployment/upload, watch and protocol diagnostics with the CLI.
- Debug a running application, runtime and device; support breakpoints, stepping, stack/locals inspection while the resident runtime stays responsive.

## Settled constraints

Decision (2026-12-29): "Skip icons for now". Defer the optional Zed icon theme for Hot Potato files; the language server and highlighting do not depend on it.

## Decisions needed

- Define publication and distribution of the Zed extension and additional editor integrations.
- Define symbol navigation and additional LSP features beyond diagnostics/completion.
- Define debugger transport, debug adapter and IDE integration boundaries, including multi-client behavior.

## Acceptance criteria

- Approve the remaining editor and debugging architecture.
- Open a real multi-file project, resolve a source dependency and navigate symbols.
- Build, upload, watch and debug a running application through the editor with existing device/session semantics.
