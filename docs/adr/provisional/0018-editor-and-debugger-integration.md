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

## Current baseline (2027-01-02)

[ADR 0019](../0019-language-server.md) and [ADR 0020](../0020-documentation-comments.md) cover the shared compiler-backed LSP and documentation model. Diagnostics/completion, imports, definition/references/rename, document symbols, hovers/signature help, generic and ownership hints, whole/range formatting and scoped fixes are implemented. Zed and VS Code use the same installed CLI; independent GitHub releases are in place, registry/Marketplace publication is deferred. Named Debug invocation returns structured values, including owned strings and lists. Source-level stepping/breakpoints and full IDE integration remain unimplemented.

## Decisions needed

- Define editor project/dependency presentation and command integration with the existing CLI/device session.
- Define source debugger transport, debug adapter, breakpoints/stepping, stack/locals inspection and multi-client semantics without blocking the resident runtime.
- Decide registry publication timing for Zed after extension stability; VS Code stays GitHub-only unless its distribution decision changes.

## Acceptance criteria

- Verify a multi-file application and source dependency across the editor's project view and existing semantic navigation.
- Build, upload, watch and debug through the editor, including concurrent sessions, failure diagnostics and a responsive runtime.
