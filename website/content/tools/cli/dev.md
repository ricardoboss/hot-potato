---
title: dev
description: Inspect source and compiler internals.
---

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

The two tree commands support `tree`, `mermaid`, and `mermaid-url`. Diagrams default to left-to-right. The Mermaid Live URL is generated locally, but opening it sends its encoded source information to an external viewer. `dev ir` accepts `--target TARGET`.
