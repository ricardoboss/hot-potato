---
title: Visual Studio Code
description: Install and configure Hot Potato language support in Visual Studio Code.
---

## Install the extension

1. [Install the Hot Potato CLI](/getting-started/install/) and make sure `hotpotato` is on PATH.
2. Download the VSIX from a [VS Code extension release](https://github.com/ricardoboss/hot-potato/releases). Look for tags beginning with `vscode/v`.
3. Run `code --install-extension hot-potato-<version>.vsix` or choose **Extensions: Install from VSIX** in the command palette.

Open a `.hp` file. The extension launches `hotpotato lsp`, reusing the same compiler-backed features as Zed. Set `hotPotato.cliPath` if the executable is not on PATH and run **Hot Potato: Restart Language Server** after changing it.

Enable inlay hints and format on save in VS Code settings. The extension supports formatting the whole document or modified lines.

The extension is distributed through GitHub Releases, not the Marketplace.
