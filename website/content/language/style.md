---
title: Effective Hot Potato
description: DOs and DON'Ts for readable, predictable embedded code.
---

Readable code exposes types, lifetimes and possible failure without unnecessary ceremony.

## Format consistently

**DO** use four-space indentation, consistent spaces around operators, and braces around blocks.

**DO** put each entry on its own line in multiline argument, initializer or match lists. Include an optional trailing comma where useful; it keeps later edits small.

**DO** use one comma-separated attribute list.

```hotpotato-run Twice 21 | 42
[Pure, NoAlloc]
public u32 Twice(u32 value) {
    return value * 2;
}
```

**DON'T** mix indentation or rely on spacing to change expression meaning. The formatter normalizes horizontal whitespace and indentation, without restructuring all lines.

```sh
hotpotato format MyProgram.hp
hotpotato format MyProgram.hp --check
hotpotato format MyProgram.hp --write
```

The first previews, the second fails when changes are required, and the third writes. It refuses to modify invalid source.

## Apply editor fixes

The language server offers quick fixes for compiler diagnostics. For deterministic fixes, such as redundant explicit borrows, choose the individual occurrence or all occurrences in the file, directory (including subdirectories), or project. Project fixes exclude dependencies and include unsaved editor changes.

## Make numeric intent clear

**DO** use `var` when the type is evident and the width isn't ambiguous. Specify a type or prefix literal when width matters.

**DON'T** narrow implicitly or rely on overflow wrapping.

```hotpotato
u64 elapsed = 1000;
var half = elapsed / 2;
```

## Handle values deliberately

**DO** keep mutations in standalone statements. **DON'T** sneak assignment or increment into function arguments.

**DO** name values for their meaning and avoid unused locals. Prefer functions with focused responsibilities and explicit input values.

## Plan for embedded resources

The following practices apply to the accepted ownership/effect model, which is not yet fully enforced:

- **DO** borrow data when ownership need not change; explicitly move owned objects to transfer them.
- **DON'T** retain references beyond the lifetime of their owner.
- **DO** return typed results for expected failures; avoid using faults as ordinary control flow.
- **DO** keep event handlers nonblocking and put slow native work into jobs.
- **DON'T** store unrelated global mutable state. Keep state with its component.

## Naming

Use PascalCase for types and functions, camelCase for locals and parameters, and meaningful names for constants.
