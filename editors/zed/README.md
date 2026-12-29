# Hot Potato for Zed

Syntax highlighting for `.hp` files, matching brackets and line comments. Type resolution, completion, diagnostics and the debugger belong to the separate language-server work.

The grammar derives its keyword and punctuation vocabulary from the compiler's ANTLR grammar. Its Tree-sitter parser is intentionally lexical: it tolerates incomplete edits without duplicating compiler semantics.

## Develop locally

Install [Tree-sitter CLI 0.27.3](https://github.com/tree-sitter/tree-sitter/releases/tag/v0.27.3) and Node.js for grammar development. From the repository root:

```powershell
.\editors\zed\Test-Highlight.ps1
```

This regenerates the ABI 15 parser and validates the lexical corpus, SDK, examples and highlighting queries. Pass `-TreeSitter <path>` if the pinned CLI is not on PATH.

Commit the generated grammar and parser before preparing the dev extension, since Zed fetches the grammar by Git revision.

```powershell
.\editors\zed\Prepare-DevExtension.ps1
```

In Zed, invoke **zed: install dev extension** and select the printed directory. The generated manifest references the local checkout via a file URL. Zed compiles the pinned parser using its WASI SDK. Install the dev extension again after regenerating and committing the parser.

See [Zed's extension documentation](https://zed.dev/docs/extensions/developing-extensions) for troubleshooting and installation.
