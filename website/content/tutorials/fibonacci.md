---
title: Calculate Fibonacci numbers
description: Learn variables, branches, loops, constant evaluation and checked arithmetic.
---

Open `examples/basics/Fibonacci.hp` in your editor. It defines a function with a single unsigned integer parameter.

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

## Run the program

```sh
hotpotato compile examples/basics/Fibonacci.hp --output runtime/target/Fibonacci.hpbc
hotpotato run runtime/target/Fibonacci.hpbc Fibonacci 10
```

Expected: `55`. The two explicit `u64` local variables define the width of arithmetic. The inferred type of `next` is also `u64`.

## Inspect the IR

```sh
hotpotato ir examples/basics/Fibonacci.hp
```

The `if` becomes a conditional branch, the loop becomes control-flow blocks with a back edge, and the constant is computed to 55 on the host. This output is typed IR, not executable bytecode.

## Try a boundary

Call the function with 93 and then 94. The first returns `12200160415121876738`; the second faults because the next addition exceeds the range of `u64`. The VM checks arithmetic instead of allowing silent wraparound.

## Exercise

Create a function that sums the first `n` positive integers using a loop. Compile it, execute it with 10 and confirm the result is 55. Try a deliberately small integer width to observe checked overflow.
