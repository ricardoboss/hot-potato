# Hot Potato for VS Code

Syntax highlighting, diagnostics, completion, hover, signature help, inlay hints, navigation, references, rename, quick fixes, outline and formatting.

## Installation

1. Install the [Hot Potato CLI](https://hot-potato.ricardoboss.dev/cli/) and make sure `hotpotato` is on PATH.
2. Download the VSIX from a [VS Code release](https://github.com/ricardoboss/hot-potato/releases) (tag `vscode/v<version>`).
3. Run `code --install-extension hot-potato-<version>.vsix` or use **Extensions: Install from VSIX**.

Open a `.hp` file. Configure `hotPotato.cliPath` if necessary and run **Hot Potato: Restart Language Server**.

## Development

Run `npm ci`, `npm run check` and `npm run package`. Regenerate the grammar with `npm run generate` after compiler grammar changes.
