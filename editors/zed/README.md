# Hot Potato for Zed

Syntax highlighting, brackets, syntax-aware indentation, live diagnostics, import quick fixes and context-aware completion with automatic imports for `.hp` files. The extension runs the installed `hotpotato lsp` executable through the standard Language Server Protocol. Install the CLI first and ensure it is on PATH. The language server reads existing dependencies and keeps unsaved changes in memory; run `hotpotato restore` for missing dependencies. Go to Definition opens project declarations or generated SDK stubs in namespace-aware declaration projects. Hover renders syntax-highlighted signatures and source Markdown, and active-argument signature help displays the corresponding documentation. Source doc-comment identifier references are highlighted. Namespace completion and unused-import hints use standard LSP. Debugging remains planned.

The grammar derives its keyword and punctuation vocabulary from the compiler's ANTLR grammar. Its Tree-sitter parser is intentionally lexical: it tolerates incomplete edits without duplicating compiler semantics.

## Develop locally

Install [Tree-sitter CLI 0.27.3](https://github.com/tree-sitter/tree-sitter/releases/tag/v0.27.3) and Node.js for grammar development. From the repository root:

```powershell
.\editors\zed\Test-Highlight.ps1
```

This regenerates the ABI 15 parser and validates the lexical corpus, SDK, examples, highlighting and indentation queries. Pass `-TreeSitter <path>` if the pinned CLI is not on PATH.

Commit the generated grammar and parser before preparing the dev extension, since Zed fetches the grammar by Git revision.

```powershell
.\editors\zed\Prepare-DevExtension.ps1
```

In Zed, invoke **zed: install dev extension** and select the printed directory. The generated manifest references the local checkout via a file URL. Zed compiles the pinned parser using its WASI SDK and the language-server launcher using Rust's `wasm32-wasip2` target. Install the dev extension again after regenerating and committing the parser.

See [Zed's extension documentation](https://zed.dev/docs/extensions/developing-extensions) for troubleshooting and installation.
