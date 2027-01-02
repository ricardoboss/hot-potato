# ADR 0019 — Shared compiler-backed language server

- **Status:** Accepted
- **Date:** 2026-12-29

## Requirements

- Editor-independent syntax and semantic support with completion and live compiler diagnostics.
- The first editor integration is the in-repository Zed extension; other clients use the same language server.
- Project analysis does not restore dependencies or modify source, lockfiles, or build caches.

## Settled scope

Decision (2026-12-28): "I really want syntax highlighting in Zed" and "Yeah, agreed. But let's finish the current slice first". Implement Zed syntax highlighting first; broader project-aware language intelligence and debugger integration remain separate work.

Decision (2026-12-29): "Keep the Zed extension in Hot Potato (recommended)". Keep the lightweight Tree-sitter grammar and Zed highlighting queries in this repository. Install locally as a development extension first; publication is deferred.

Decision (2026-12-29): "There's also no auto complete or context aware completions. We can improve that area before we tackle the SDK expansion". Move context-aware editor completion ahead of the basic native SDK milestone.

Decision (2026-12-29): "Shared compiler-backed language server (recommended)". Reuse the compiler's type and project model through a language server launched by the installed Hot Potato toolchain. Zed is the first client; other editors may use the same server. Start with context-aware completion for locals, parameters, members and visible SDK/project symbols, including incomplete unsaved documents. Broader IDE/debugger capabilities remain separate.

Decision (2026-12-29): "The target should be an LSP that can be reused in multiple different editor frontends" and "It should also be able to provide diagnostic feedback and context aware suggestions". Use the standard Language Server Protocol, not a Zed-specific protocol. Live compiler diagnostics and context-aware suggestions on incomplete unsaved documents are in the prerelease tooling scope.

Decision (2026-12-29): "Read-only project snapshots (recommended)". Language analysis resolves the existing local project graph and locked Git cache without network requests, restoring missing snapshots, or changing project files. Missing or damaged dependencies produce an actionable diagnostic; explicit build/restore remains responsible for restoration.

Decision (2026-12-29): "Recovery-aware semantic analysis (recommended)". Editor analysis retains recoverable fragments of the existing parser's concrete tree and uses compiler declaration/type resolution. It does not repair or rewrite source text and does not widen strict build acceptance.

The CLI exposes `hotpotato lsp` using standard Content-Length-framed JSON-RPC on stdin/stdout, with UTF-16 positions and full text document synchronization. Diagnostics compile current editor overlays using a process-local incremental cache; completion uses recovered declarations and existing expression fragments without rewriting source. Zed launches the same executable from PATH.

Decision (2026-12-30): "Explicit imports with quick fixes and auto-import (recommended)". Keep imports scoped to each source file. The language server suggests import edits for unresolved type references using compiler visibility and namespace resolution; accepting an out-of-scope type completion adds the explicit import. It never writes source on its own.

The [documentation-comment contract](0020-documentation-comments.md) defines shared Markdown rendering for the SDK reference and editor. SDK navigation uses on-demand declaration-only stubs generated from the selected SDK snapshot; project navigation resolves to the actual project source.

Decision (2026-12-30): Add import namespace completion and editor-only unused-import hints, Go to Definition across actual project sources and generated SDK declaration projects, and Markdown hovers/signature help. Reuse semantic resolution and do not write or restore the user's source project during analysis.

The LSP transport frames bytes. Source-generated System.Text.Json serializers encode and decode typed protocol messages without reflection or manual JSON field writing (2026-12-30).

Decision (2027-01-01): Support full-document and range formatting through the existing token-preserving formatter; range requests return changes only for the selected lines. This enables format-on-save for modified lines in Zed and other LSP clients.

Decision (2027-01-01): VS Code uses the installed CLI, TextMate highlighting generated from the compiler grammar and independently versioned VSIX assets under `vscode/v<version>` tags. Distribution is through GitHub Releases; Marketplace publication is deferred.

Decision (2027-01-01): Register deterministic diagnostic fixes with one edit generator and reuse it for single, file, recursive directory, and root-project actions. Bulk edits use compiler diagnostics and unsaved source overlays, exclude dependencies, and refuse overlapping edits. Ambiguous fixes remain individual.

## Verification

2026-12-29: The pinned Tree-sitter CLI regenerates the ABI 15 parser and validates the lexical corpus, 49 SDK/example files and highlight/bracket queries. Local development manifest is generated against a committed grammar revision. Verified installation in Zed 1.33.0 on Windows: Zed compiled the WASM grammar, registered Hot Potato for .hp files, and highlighted Sensor.hp (keywords, types, attributes, literals, and function calls) without manual language selection. Verified type-reference highlighting after rebuilding the local extension: Main.hp and Heartbeat.hp show inherited types, generic arguments, return types and construction types; the regression checks every occurrence of the affected names and rejects false type captures for ordinary members.

2026-12-29: Read-only project snapshots, unsaved overlay source rules, strict syntax regression, typed timer member completion, visible project types and lexical scope regressions pass. The CLI-level protocol regression verifies versioned diagnostics, completion for an unsaved project file, clearing diagnostics after correction/close, and no lockfile/build/source writes. The Zed launcher builds for wasm32-wasip2.

Alpha 35: the installed native CLI passed framed protocol tests against a multi-file project, and the Zed development extension rebuilt and launched that executable. An incomplete `timer.` expression offered Tick, Cancel, StartOnce and StartPeriodic; the live error indicator cleared after an unsaved correction. The original source file was not modified.

GitHub release distribution for Zed and VS Code, compiler-backed references/rename, document symbols, ownership/generic hints and scoped fixes are implemented. Source debugger integration, registry publication and richer project presentation remain open in [ADR 0018](provisional/0018-editor-and-debugger-integration.md).
