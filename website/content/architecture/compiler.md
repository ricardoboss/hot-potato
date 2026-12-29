---
title: Compiler architecture
description: Follow source text through syntax, semantic analysis, IR and bytecode.
---

The C#/.NET 11 toolchain separates each compilation stage.

```text
.hp source → ANTLR lexer/parser → syntax tree → AST
                                             ↓
                                      semantic binding
                                             ↓
                                     typed control-flow IR
                                             ↓
                                      bytecode emitter → HPBC
```

## Syntax

ANTLR generates the lexer and parser from the grammar project. Syntax nodes retain generated rule and token identities, and the syntax-only AST drops grammar scaffolding while preserving meaningful structure and source spans.

The CLI's `dev tokens`, `dev parse` and `dev ast` commands expose these stages independently. Parsing successfully does not establish type or ownership correctness.

## Semantics

The compiler collects signatures and constants, resolves primitive types and binds supported function bodies. It lowers conditionals and loops to typed control-flow blocks and can precompute compile-time-known scalar constants. Ownership, effects and generics require more semantic passes.

`hotpotato dev ir` shows typed local slots and control-flow instructions.

## Bytecode

A statically linked image contains a format signature, version, function declarations, typed local-slot metadata and instructions. The VM operates on the encoded instructions, not the AST. Source locations are tracked by the compiler separately.

The compiler currently emits straightforward instructions rather than aggressively optimizing control flow. The project resolver restores a dependency graph, discovers sources and derives namespaces from each manifest and directory structure. Semantic binding enforces package and file visibility before statically linking source libraries. A project-local cache reuses typed IR for unchanged source files and conservative visible-declaration fingerprints invalidate dependent artifacts. Watch also retains ASTs and IR in memory. Whole-program checks and bytecode linking still run on the host; offline target manifests remain planned.

## Project boundaries

| Project | Role |
| --- | --- |
| HotPotato.Grammar | Generated ANTLR code |
| HotPotato.Syntax | Source model, diagnostics, trees |
| HotPotato.Compiler | Semantic analysis and IR |
| HotPotato.Projects | TOML manifests, dependency resolution, source discovery and project watch |
| HotPotato.Bytecode | Image emission |
| HotPotato.Tooling | Inspection, formatting, graphs |
| HotPotato.Cli | Developer command interface |

See `docs/bytecode.md` and `docs/adr/` in the repository for the technical contracts.
