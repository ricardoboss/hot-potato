---
title: Language tour
description: An example-based introduction to Hot Potato syntax and its safety model.
---

Hot Potato uses familiar C-family syntax, statically inferred types, explicit resource ownership and checked arithmetic. This tour separates executable features from the accepted language design.

## Variables and functions

```hotpotato-run Double 21 | 42
public u32 Double(u32 value) {
    var result = value * 2;
    return result;
}
```

Variables are mutable by default; `var` infers a fixed type, not a dynamic type. Functions specify parameter and return types before their names. Both functions and local declarations execute in the scalar subset.

## Named arguments and defaults

```hotpotato-run Answer | 1243
i32 Combine(i32 first = 1, { i32 a, i32 b = 4, i32 c }) {
    return first * 1000 + a * 100 + b * 10 + c;
}

public i32 Answer() {
    return Combine(c: 3, a: 2);
}
```

Named parameters without defaults are required. Explicit arguments are evaluated in written order; defaults are evaluated at compile time in the declaration's scope.

## Conditions and loops

```hotpotato-run Sum 10 | 45
public u32 Sum(u32 count) {
    u32 sum = 0;

    for (u32 i = 0; i < count; i++) {
        sum = sum + i;
    }

    return sum;
}
```

Use braces for blocks and semicolons for statements. Assignment and increment are statements, not values passed to another expression. See [numbers and control flow](/language/numbers/).

### Boolean expressions

```hotpotato-run Check 0 | true
bool NonZero(i32 value) {
    return value != 0;
}

public bool Check(i32 value) {
    return value == 0 || NonZero(value) && 10 / value > 1;
}
```

`&&` and `||` require boolean operands, evaluate left to right, and skip the right operand when the left determines the result. `&&` binds more tightly than `||`. `!` negates a boolean. Parentheses override precedence.

## Constants

```hotpotato
public const u32 Answer = <u32>42;
```

`const` makes a value immutable. For supported compile-time-known calculations, the compiler evaluates the expression before producing bytecode.

## Effects

Combine compiler contracts in one attribute list, such as `[Pure, NoAlloc]`. The goal is to infer all provable guarantees; explicit annotations request enforcement. Full effect checking is planned. See [effects](/language/effects/).

## Structured values, generics and errors

Classes, structs, enums, borrowed references, fixed arrays, generics and typed results are part of the accepted grammar. The parser and formatter can process their examples, but these semantics are not yet executable. Read [structured types](/language/types/), [ownership](/language/ownership/), and [generics and errors](/language/generics-errors/) for the design.

## Next steps

Try the runnable [Fibonacci tutorial](/tutorials/fibonacci/) and the [style guide](/language/style/). Check [feature status](/reference/status/) before using a feature in a real device program.
