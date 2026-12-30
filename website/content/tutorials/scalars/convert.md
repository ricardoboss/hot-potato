---
title: 2. Convert between integer widths
description: Widen losslessly and narrow with explicit checks.
---

A signed integer can be negative, so `i32` can represent a negative difference. A widening conversion from `i8` to `i64` preserves every possible input, so it needs no cast. Narrowing from `u32` to `u8` may lose information; the cast is explicit and checked.

```hotpotato-run Widen -128 | -128
public i32 Difference(i32 a, i32 b) {
    return a - b;
}

public u64 AsWide(u32 value) {
    return value;
}

public u8 Narrow(u32 value) {
    return (u8)value;
}

public i64 Widen(i8 value) {
    return value;
}
```

Try `Difference 3 5` and `Narrow 255` using the run controls. Expect -2 and 255.

Next: [trigger a checked fault](/tutorials/scalars/fault/).
