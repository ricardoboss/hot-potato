---
title: 1. Upload and invoke
description: Deploy a minimal application and call its function.
---

Create a file called `Answer.hp`:

```hotpotato-run Answer | 42
import Core.Components;

class Application : StatelessComponent {}

[EntryPoint, NonBlocking]
public ComponentDescription Start() {
    return new Application();
}

[NonBlocking]
public u32 Answer() {
    return 42;
}
```

`Start` is the entry point; it gives the runtime a component description. `Answer` is a public function that returns a number when invoked.

```sh
hotpotato upload Answer.hp
hotpotato invoke Answer
```

Expected: 42. Change 42 to 43 and repeat the two commands. To separate compilation and transfer, use `hotpotato compile Answer.hp` then `hotpotato upload Answer.hpbc`.

Next: [change code while it runs](/tutorials/device-loop/watch/).
