# ADR 0018 — Editor and debugger integration

- **Status:** Proposed
- **Date:** 2026-12-28

## Requirements

- Syntax highlighting, autocomplete, diagnostics, symbol navigation and understanding of Hot Potato code.
- Open a manifest-based Hot Potato project and present its source tree, dependencies and SDK.
- Integrate build/run, device discovery, deployment/upload, watch and protocol diagnostics with the CLI.
- Debug a running application, runtime and device; support breakpoints, stepping, stack/locals inspection while the resident runtime stays responsive.

## Decisions needed

- Select the first supported editor/IDE; consider JetBrains Rider/RustRover, VS Code, and Zed.
- Choose how to share language intelligence and project integration rather than duplicating parser, compiler and resolver behavior across editor plugins.
- Define debugger transport, debug adapter and IDE integration boundaries, including multi-client behavior.

## Acceptance criteria

- Approve the editor and shared tooling architecture.
- Open a real multi-file project, resolve a source dependency, show highlighting/completion/diagnostics and navigate symbols.
- Build, upload, watch and debug a running application through the editor with the existing device/session semantics.
