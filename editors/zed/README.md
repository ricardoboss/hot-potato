# Hot Potato for Zed

Syntax highlighting, brackets, syntax-aware indentation, live diagnostics, import and redundant-borrow quick fixes and context-aware completion with automatic imports for `.hp` files. The extension runs the installed `hotpotato lsp` executable through the standard Language Server Protocol. Install the CLI first and ensure it is on PATH. The language server reads existing dependencies and keeps unsaved changes in memory; run `hotpotato restore` for missing dependencies. Go to Definition opens project declarations or generated SDK stubs in namespace-aware declaration projects. Hover renders syntax-highlighted signatures and source Markdown, and active-argument signature help displays the corresponding documentation. Source doc-comment identifier references are highlighted. Enable Hot Potato's LSP document symbols for breadcrumbs and the outline, and inlay hints for inferred borrows, with the following Zed language settings:

```json
{
    "languages": {
        "Hot Potato": {
            "document_symbols": "on",
            "inlay_hints": { "enabled": true }
        }
    }
}
```

 Namespace completion and unused-import hints use standard LSP. Debugging remains planned.

The grammar derives its keyword and punctuation vocabulary from the compiler's ANTLR grammar. Its Tree-sitter parser is intentionally lexical: it tolerates incomplete edits without duplicating compiler semantics.

## Develop locally

Install [Tree-sitter CLI 0.27.3](https://github.com/tree-sitter/tree-sitter/releases/tag/v0.27.3) and Node.js for grammar development. From the repository root:

```powershell
.\editors\zed\Test-Highlight.ps1
```

This regenerates the ABI 15 parser and validates the lexical corpus, SDK, examples, highlighting and indentation queries. Pass `-TreeSitter <path>` if the pinned CLI is not on PATH.

For ordinary extension development, install `editors/zed` directly as a dev extension. It uses the public manifest's pinned grammar; Zed recompiles its Rust launcher and queries directly from this directory. Only unpublished grammar changes need the local preparation helper. Commit the regenerated parser before preparing that local copy.

```powershell
.\editors\zed\Prepare-DevExtension.ps1
```

In Zed, invoke **zed: install dev extension** and select the printed directory. A generated dev copy uses a local file URL and the current Git commit; the public manifest stays unchanged. Zed compiles the pinned parser using its WASI SDK and the language-server launcher using Rust's `wasm32-wasip2` target. Run the helper again after regenerating and committing an unpublished grammar. Install the printed directory only for that local grammar workflow.

See [Zed's extension documentation](https://zed.dev/docs/extensions/developing-extensions) for troubleshooting and installation.

## Release the extension

The Zed extension has its own SemVer in `extension.toml`, independent of the CLI, runtime and SDK releases.
The Rust package version in `Cargo.toml` and `Cargo.lock` must match it.

1. Regenerate and commit the Tree-sitter grammar, if changed. Update the manifest's grammar revision to the commit
   containing the generated grammar; the release validates that the pinned tree matches the tagged grammar.
2. Update the extension and Rust package versions together, and commit them.
3. Tag that commit as `zed/v<version>` (for example, `zed/v0.1.0`) and push the tag to the public repository.

The Zed release workflow runs the upstream Zed extension builder and attaches the compiled extension archive and
its manifest, a source archive, and `THIRD-PARTY-NOTICES.txt` to a GitHub Release. The notices retain the project,
Tree-sitter and actual Wasm-target Cargo dependency licenses; the source archive also includes them.
Zed releases never replace the repository's Latest CLI release;
prerelease versions are marked as such. It does not publish to the Zed extension gallery
or bundle the Hot Potato CLI. For a source installation, select the released source archive's `editors/zed`
directory as a dev extension (its manifest points at the released public grammar). Install the CLI independently.

A GitHub Release is not a Zed registry release. Publishing to the gallery requires a separate reviewed pull request
to [zed-industries/extensions](https://github.com/zed-industries/extensions), using the public repository as a
submodule, `path = "editors/zed"`, and the same extension version. See the [official publishing
guide](https://zed.dev/docs/extensions/publishing/publishing-guide). The upstream [extension
builder](https://github.com/zed-industries/zed/blob/main/crates/extension_cli/src/main.rs) creates the registry-format
binary archive and metadata.
