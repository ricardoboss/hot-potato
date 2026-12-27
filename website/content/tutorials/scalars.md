---
title: Handle numeric ranges
description: Work with fixed-width integers, functions, conversions and runtime faults.
---

Hot Potato makes integer widths explicit. Write a file called `Ranges.hp`:

```hotpotato-run Add 2 3 | 5
public u8 Add(u8 a, u8 b) {
    return a + b;
}

public i32 Difference(i32 a, i32 b) {
    return a - b;
}

public u8 Narrow(u32 value) {
    return (u8)value;
}

public i64 Widen(i8 value) {
    return value;
}
```

## Compile and try it

```sh
hotpotato compile Ranges.hp
hotpotato run Ranges.hpbc Add 2 3
hotpotato run Ranges.hpbc Difference 3 5
hotpotato run Ranges.hpbc Narrow 255
hotpotato run Ranges.hpbc Widen -128
```

Expected results: 5, -2, 255 and -128.

A widening conversion from `i8` to `i64` is lossless and needs no cast. Narrowing from `u32` to `u8` must be explicit and is checked.

## Trigger a fault

```sh
hotpotato run Ranges.hpbc Add 255 1
hotpotato run Ranges.hpbc Narrow 256
```

The first fails with integer overflow and the second with a checked conversion error. Both give a nonzero exit code. This is a VM fault, not a typed recoverable `Result`; the source-level Result model is part of the language design, not yet executable.
