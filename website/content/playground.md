---
title: Playground
description: Compile and execute Hot Potato directly in your browser.
---

```hotpotato-run Fibonacci 10 | 55
[Pure, NoAlloc]
public u64 Fibonacci(u32 index) {
    if (index == 0) {
        return 0;
    }

    u64 previous = 0;
    u64 current = 1;

    for (u32 i = 1; i < index; i++) {
        var next = previous + current;
        previous = current;
        current = next;
    }

    return current;
}
```

Edit the source and run any named function. Native hardware APIs are unavailable in the browser; see [feature status](/reference/status/).
