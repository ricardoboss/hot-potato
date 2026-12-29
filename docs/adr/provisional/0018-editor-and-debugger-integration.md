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

Decision (2026-12-29): "Keep the Zed extension in Hot Potato (recommended)". Keep the lightweight Tree-sitter grammar and Zed highlighting queries in this repository. Install locally as a development extension first; publication and language-server integration are deferred.

Decision (2026-12-29): "Skip icons for now". Defer the optional Zed icon theme for Hot Potato files; syntax highlighting does not depend on it.

Decision (2026-12-29): "There's also no auto complete or context aware completions. We can improve that area before we tackle the SDK expansion". Move context-aware editor completion ahead of the basic native SDK milestone.

Decision (2026-12-29): "Shared compiler-backed language server (recommended)". Reuse the compiler's type and project model through a language server launched by the installed Hot Potato toolchain. Zed is the first client; other editors may use the same server. Start with context-aware completion for locals, parameters, members and visible SDK/project symbols, including incomplete unsaved documents. Broader IDE/debugger capabilities remain separate.

Decision (2026-12-29): "The target should be an LSP that can be reused in multiple different editor frontends" and "It should also be able to provide diagnostic feedback and context aware suggestions". Use the standard Language Server Protocol, not a Zed-specific protocol. Live compiler diagnostics and context-aware suggestions on incomplete unsaved documents are in the prerelease tooling scope.

Decision (2026-12-29): "Read-only project snapshots (recommended)". Language analysis resolves the existing local project graph and locked Git cache without network requests, restoring missing snapshots, or changing project files. Missing or damaged dependencies produce an actionable diagnostic; explicit build/restore remains responsible for restoration.

Decision (2026-12-29): "Recovery-aware semantic analysis (recommended)". Editor analysis retains recoverable fragments of the existing parser's concrete tree and uses compiler declaration/type resolution. It does not repair or rewrite source text and does not widen strict build acceptance.

The CLI exposes `hotpotato lsp` using standard Content-Length-framed JSON-RPC on stdin/stdout, with UTF-16 positions and full text document synchronization. Diagnostics compile current editor overlays using a process-local incremental cache; completion uses recovered declarations and existing expression fragments without rewriting source. Zed launches the same executable from PATH.

## Decisions needed

- Decide publication and distribution of the Zed extension; other editor integrations remain open.
- Verify editor navigation and additional LSP features beyond diagnostics/completion.
- Define debugger transport, debug adapter and IDE integration boundaries, including multi-client behavior.

## Acceptance criteria

- Approve the editor and shared tooling architecture.
- Open a real multi-file project, resolve a source dependency, show highlighting/completion/diagnostics and navigate symbols.
- Build, upload, watch and debug a running application through the editor with the existing device/session semantics.

2026-12-29: The pinned Tree-sitter CLI regenerates the ABI 15 parser and validates the lexical corpus, 49 SDK/example files and highlight/bracket queries. Local development manifest is generated against a committed grammar revision. Verified installation in Zed 1.33.0 on Windows: Zed compiled the WASM grammar, registered Hot Potato for .hp files, and highlighted Sensor.hp (keywords, types, attributes, literals, and function calls) without manual language selection. Verified type-reference highlighting after rebuilding the local extension: Main.hp and Heartbeat.hp show inherited types, generic arguments, return types and construction types; the regression checks every occurrence of the affected names and rejects false type captures for ordinary members.

2026-12-29: Read-only project snapshots, unsaved overlay source rules, strict syntax regression, typed timer member completion, visible project types and lexical scope regressions pass. The CLI-level protocol regression verifies versioned diagnostics, completion for an unsaved project file, clearing diagnostics after correction/close, and no lockfile/build/source writes. The Zed launcher builds for wasm32-wasip2.
