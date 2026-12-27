---
title: Write your first program
description: Compile a tiny function, run it on the PC, and inspect its output.
---

## Create a source file

Create a directory for your experiments and a file named `Hello.hp`.

```hotpotato-run Answer | 42
[Pure, NoAlloc]
public u32 Answer() {
    return 40 + 2;
}
```

This function returns a 32-bit unsigned integer. The two attributes express intended guarantees; full transitive effect enforcement is not implemented yet.

Select **Run** in the inline editor to compile and execute the example directly in your browser. Change the return value and run again, or follow the steps below to use your local toolchain.

## Compile and run

In the directory with your file:

```sh
hotpotato compile Hello.hp
hotpotato run Hello.hpbc Answer
```

Expected output: `42`. The compiler writes `Hello.hpbc` by default.

## Change and repeat

Change `40 + 2` to `40 + 3`, compile again and invoke the same function. The result should now be 43.

## Inspect the program

```sh
hotpotato dev tokens Hello.hp
hotpotato dev ast Hello.hp
hotpotato dev ir Hello.hp
```

See the [tool reference](/tools/cli/).

Next, [install the device runtime](/getting-started/device/) or continue with the [Fibonacci tutorial](/tutorials/fibonacci/).
