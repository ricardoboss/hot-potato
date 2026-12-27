---
title: Playground
description: Compile and execute Hot Potato directly in your browser.
---

Edit this example, change its function and arguments, and select Run. Both the actual C# compiler and the shared Rust VM execute in WebAssembly. Nothing is sent to a server.

## Try it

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

Try 20, then 94 to see checked overflow. You can also add another function and invoke it by name. Native hardware APIs are not available in the browser. See [feature status](/reference/status/) for the executable subset.
