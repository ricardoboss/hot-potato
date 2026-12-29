# ADR 0018 — Editor and debugger integration

- **Status:** Proposed
- **Date:** 2026-12-28

## Requirements

- Syntax highlighting, autocomplete, diagnostics, symbol navigation and understanding of Hot Potato code.
- Open a manifest-based Hot Potato project and present its source tree, dependencies and SDK.
- Integrate build/run, device discovery, deployment/upload, watch and protocol diagnostics with the CLI.
- Debug a running application, runtime and device; support breakpoints, stepping, stack/locals inspection while the resident runtime stays responsive.

## Settled scope

Decision (2026-12-28): "I really want syntax highlighting in Zed" and "Yeah, agreed. But let's finish the current slice first". Implement Zed syntax highlighting first; broader project-aware language intelligence and debugger integration remain separate work.

## Decisions needed

- Choose the implementation and distribution of the Zed syntax extension; other editor integrations remain open.
- Choose how to share language intelligence and project integration rather than duplicating parser, compiler and resolver behavior across editor plugins.
- Define debugger transport, debug adapter and IDE integration boundaries, including multi-client behavior.

## Acceptance criteria

- Approve the editor and shared tooling architecture.
- Open a real multi-file project, resolve a source dependency, show highlighting/completion/diagnostics and navigate symbols.
- Build, upload, watch and debug a running application through the editor with the existing device/session semantics.
