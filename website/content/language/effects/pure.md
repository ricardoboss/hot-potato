---
title: Pure
description: Compute results without observable side effects.
---

`[Pure]` requires computation to depend only on inputs and immutable data, without observable mutation or I/O. It can allocate temporary or returned values.

```hotpotato-run Double 21 | 42
[Pure]
public u32 Double(u32 value) {
    return value * 2;
}
```

Writing through a mutable borrow violates this guarantee:

```hotpotato-error HP2012
[Pure]
void Add(borrow mutable List<u32> values) {
    values.Add(1);
}
```

The compiler reports the effect violation even when `Add` is called indirectly.
