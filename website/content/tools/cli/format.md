---
title: format
description: Normalize source whitespace and indentation.
---

```sh
hotpotato format
hotpotato format --check
hotpotato format Hello.hp --write
```

Without arguments, format previews the current project's own source files. Provide a project directory, manifest, or source paths to select inputs. Use `--check` to fail when a source file needs formatting, and `--write` to change it. These flags are mutually exclusive. Invalid source is never rewritten. Formatting preserves line breaks and indents block and unbraced control-flow bodies.
