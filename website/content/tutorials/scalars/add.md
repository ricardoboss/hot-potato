---
title: 1. Add two small numbers
description: Add unsigned 8-bit values.
---

An unsigned 8-bit integer (`u8`) can represent 0 through 255. This function accepts two `u8` parameters and returns their sum as a `u8`.

```hotpotato-run Add 2 3 | 5
public u8 Add(u8 a, u8 b) {
    return a + b;
}
```

Run with 2 and 3, then try 200 and 55. Both sums fit.

Next: [convert between widths](/tutorials/scalars/convert/).
