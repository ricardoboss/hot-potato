---
title: Organize a project
description: Start with a source file and structure experiments for growth.
---

Today the compiler accepts a single `.hp` source file and emits a single executable `.hpbc` image. A project manifest, dependency resolver and project-level CLI commands are not implemented yet. Do not invent a manifest or assume multiple files are linked automatically.

## A minimal project

```text
sensor-math/
├── src/
│   └── Scale.hp
├── build/
└── README.md
```

Create `build/` yourself. Write a scalar helper in `src/Scale.hp`.

```hotpotato-run Double 21 | 42
[Pure, NoAlloc]
public u32 Double(u32 value) {
    return value * 2;
}
```

```sh
hotpotato format src/Scale.hp --check
hotpotato compile src/Scale.hp --output build/Scale.hpbc
hotpotato run build/Scale.hpbc Double 21
```

The expected result is 42. Add generated images and the build directory to your project's ignore rules. Keep test inputs and expected results separate from the source.

## Growing the project

Keep related functions together until project compilation supports multiple files. Use named functions with explicit parameter and return types instead of hidden global state. The [runtime architecture](/architecture/runtime/) describes the intended component and native library system.

The repository examples are grouped by basics, generics, collections, errors, text and embedded patterns. Every example is tested for parsing; only the supported scalar subset can execute today.
