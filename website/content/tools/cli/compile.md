---
title: compile
description: Compile a single source file to bytecode.
---

```sh
hotpotato compile Hello.hp --output Hello.hpbc
hotpotato run Hello.hpbc Answer
```

The output defaults to the input's stem with the `.hpbc` extension. Use `--target TARGET` to select device declarations.
