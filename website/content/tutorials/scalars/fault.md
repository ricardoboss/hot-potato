---
title: 3. Trigger a checked fault
description: Observe integer overflow and failed narrowing.
---

Save a file named `Ranges.hp` with this code:

```hotpotato-run Add 2 3 | 5
public u8 Add(u8 a, u8 b) {
    return a + b;
}

public u8 Narrow(u32 value) {
    return (u8)value;
}
```

Try `Add 255 1` and `Narrow 256` in the playground, or use:

```sh
hotpotato compile Ranges.hp
hotpotato run Ranges.hpbc Add 255 1
hotpotato run Ranges.hpbc Narrow 256
```

The first faults with integer overflow; the second with a checked conversion error. Both give a nonzero exit code in the CLI. These are VM faults, not the recoverable typed `Result` values covered in the [error handling guide](/language/generics-errors/).

Next: [replace an app over USB](/tutorials/device-loop/).
