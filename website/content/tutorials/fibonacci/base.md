---
title: 1. Return the first values
description: Use parameters, conditions and return values.
---

A Fibonacci sequence starts with 0 and 1. Start with a function that returns those values for the first two indices. `u32` describes an unsigned 32-bit index and `u64` an unsigned 64-bit result.

```hotpotato-run Fibonacci 0 | 0
public u64 Fibonacci(u32 index) {
    if (index == 0) {
        return 0;
    }
    return 1;
}
```

Run it with 0 and then 1. A conditional `if` selects the first return. This is intentionally incomplete for indices above 1; the next lesson adds the sequence.

Next: [build the loop](/tutorials/fibonacci/loop/).
