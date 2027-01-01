---
title: MayBlock
description: Identify operations that may wait and keep the dispatcher responsive.
---

The compiler infers whether a function may block, including through other calls. `[MayBlock]` explicitly declares that possibility when the function contract needs it. Native bindings use the attribute to identify blocking operations.

```hotpotato-run Answer | 42
[MayBlock]
u32 WaitForValue() {
    return 42;
}

public u32 Answer() {
    return WaitForValue();
}
```

The explicit contract is conservative, even when this example returns immediately. The editor shows an inferred `[MayBlock]` on `Answer`.

An entry point, lifecycle hook, timer callback or event handler cannot call a function that may block:

```hotpotato-error HP2012
import Core.Components;

[MayBlock]
void Wait() {}

class App : StatelessComponent {}

[EntryPoint]
ComponentDescription Start() {
    Wait();
    return new App();
}
```

Use [native jobs](/tutorials/jobs/) for blocking device operations. Nonblocking does not guarantee bounded execution time.
