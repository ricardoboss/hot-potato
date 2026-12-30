---
title: 2. Build the Fibonacci loop
description: Calculate the next value with a loop and two local variables.
---

Each later Fibonacci number is the sum of the two previous values. Keep those values in `previous` and `current`. For each iteration, calculate `next`, then shift the pair forward.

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

public const u64 TenthFibonacci = Fibonacci(10);
```

Run the example with 10: the answer is 55. The compiler infers the type of `next` from the expression. `[Pure, NoAlloc]` says the function has no observable side effects or allocations, allowing the constant at the bottom to be computed during compilation.

Save the code as `Fibonacci.hp` if you want to use the CLI:

```sh
hotpotato compile Fibonacci.hp
hotpotato run Fibonacci.hpbc Fibonacci 10
```

Next: [explore the numeric boundary](/tutorials/fibonacci/limits/).
