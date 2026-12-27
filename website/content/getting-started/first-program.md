---
title: Write your first program
description: Compile a tiny function, run it on the PC, and inspect its output.
---

You don't need a connected board to learn the language. A Hot Potato program can expose named functions; the runner supplies their arguments and prints the returned value.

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

Expected output: `42`. The compiler writes `Hello.hpbc` by default. The native VM runs that image, not the source.

## Change and repeat

Change `40 + 2` to `40 + 3`, compile again and invoke the same function. The result should now be 43. There is no firmware or IDE build involved in compiling this source.

## Inspect the program

```sh
hotpotato tokens Hello.hp
hotpotato ast Hello.hp
hotpotato ir Hello.hp
```

The first shows tokens, the second the abstract syntax tree, and the third typed intermediate instructions. See the [tool reference](/tools/cli/) for the full list.

Next, [install the device runtime](/getting-started/device/) or continue with the [Fibonacci tutorial](/tutorials/fibonacci/).
