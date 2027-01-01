---
title: Zed
description: Install and configure Hot Potato language support in Zed.
---

## Install the extension

1. [Install the Hot Potato CLI](/getting-started/install/) and make sure `hotpotato` is on PATH.
2. Download `hot-potato-zed-<version>-source.tar.gz` from a [Zed extension release](https://github.com/ricardoboss/hot-potato/releases). Look for tags beginning with `zed/v`.
3. Extract the archive to a permanent directory.
4. Open Zed, run `zed: install dev extension` from the command palette, and select the extracted `editors/zed` directory containing `extension.toml`.

The extension is not yet published in Zed's extension gallery. Source installation builds the extension with Rust; install [Rust via rustup](https://rustup.rs/) first. Zed downloads the required WebAssembly target and WASI grammar toolchain. The separate binary archive and manifest are intended for the extension registry. See [Zed's extension documentation](https://zed.dev/docs/extensions/developing-extensions) for troubleshooting.

## Editor features

The extension launches `hotpotato lsp` and provides syntax highlighting, completion, live diagnostics, quick fixes, hover documentation, navigation, references and rename. Run `hotpotato restore` if project dependencies are missing.

Enable breadcrumbs, the outline and inferred borrow hints in Zed's settings:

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

Zed can format the entire file or only modified lines on save. Choose **Modifications** in its Format On Save setting to format unstaged changes with the language server.

## Developing the extension

For ordinary extension development, install `editors/zed` directly as a dev extension and rebuild it in Zed whenever the extension code changes. It uses the public pinned grammar. Only when testing unpublished grammar changes, run `./editors/zed/Prepare-DevExtension.ps1` from the repository root and install the printed directory; that manifest pins the local Git revision.
