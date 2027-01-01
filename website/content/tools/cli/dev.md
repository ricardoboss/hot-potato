---
title: dev
description: Inspect source and compiler internals.
---

## Usage

```sh
hotpotato dev tokens <file> [options]
hotpotato dev parse <file> [options]
hotpotato dev ast <file> [options]
hotpotato dev ir <file> [options]
hotpotato dev highlight <file> [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--trivia` | No | Off | — | Include whitespace and comments (tokens only). |
| `--format` | No | `tree` | `tree`, `mermaid`, `mermaid-url` | Select tree output format (parse and ast only). |
| `--target` | No | Project target, if set | [Target ID](/reference/targets/) | Select device declarations for IR compilation (ir only). |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato dev tokens Hello.hp
hotpotato dev parse Hello.hp
hotpotato dev ast Hello.hp --format mermaid
hotpotato dev ir Hello.hp
hotpotato dev highlight Hello.hp
```

| Subcommand | Output |
| --- | --- |
| `tokens` | Lexical tokens and source locations. |
| `parse` | Grammar-level syntax tree. |
| `ast` | Abstract syntax tree. |
| `ir` | Typed intermediate representation. |
| `highlight` | Syntax-highlighted source. |

Tree diagrams default to left-to-right. The Mermaid Live URL is generated locally, but opening it sends its encoded source information to an external viewer.
