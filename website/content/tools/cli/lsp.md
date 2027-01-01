---
title: lsp
description: Run the Hot Potato language server.
---

## Usage

```sh
hotpotato lsp [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato lsp
```

The server uses the standard Language Server Protocol over stdin and stdout. It provides editor diagnostics, completion, hover, navigation, references, rename, inlay hints and document symbols. The Zed extension starts this command automatically; see [Install Hot Potato](/getting-started/install/).
