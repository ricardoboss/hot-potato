---
title: NoAlloc
description: Execute without heap allocations.
---

`[NoAlloc]` requires that the function and everything it calls avoid allocating heap storage.

```hotpotato-run Double 21 | 42
[NoAlloc]
public u32 Double(u32 value) {
    return value * 2;
}
```

Creating a dynamic list violates that guarantee, even if the list is released before returning:

```hotpotato-error HP2012
[NoAlloc]
u32 Count() {
    var values = new List<u32>();
    values.Add(1);
    return values.Length;
}
```
