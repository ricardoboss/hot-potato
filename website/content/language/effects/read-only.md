---
title: ReadOnly
description: Read values without modifying observable state.
---

`[ReadOnly]` prevents observable mutation through the function or its callees. It is not a promise of purity or allocation-free execution.

```hotpotato-run First | 42
[ReadOnly]
u32 Read(borrow List<u32> values) {
    return values[0];
}

public u32 First() {
    var values = new List<u32>();
    values.Add(42);
    return Read(values);
}
```

Appending to a borrowed list violates the contract:

```hotpotato-error HP2012
[ReadOnly]
void Add(borrow mutable List<u32> values) {
    values.Add(1);
}
```
