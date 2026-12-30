---
title: 3. Explore the numeric boundary
description: Observe checked arithmetic and optionally inspect the IR.
---

Use the function from the preceding lesson. Run it with 93 and 94. Index 93 returns `12200160415121876738`; index 94 faults because the next addition exceeds the range of `u64`. Arithmetic is checked rather than silently wrapping.

```sh
hotpotato run Fibonacci.hpbc Fibonacci 93
hotpotato run Fibonacci.hpbc Fibonacci 94
```

Try writing a new function that sums the first `n` positive numbers. Test it with 10: it should return 55.

Optional: inspect the compiler's intermediate representation with `hotpotato dev ir Fibonacci.hp`. The loop becomes a set of control-flow blocks with a backward branch.

Next: [handle numeric ranges](/tutorials/scalars/).
