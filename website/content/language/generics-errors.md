---
title: Generics, callbacks and errors
description: Reusable typed code, explicit constraints and typed error propagation.
---

:::note
Type-generic inline structures, generic functions and component methods, explicit and array-inferred integer const parameters, basic tagged enums, Result, try, scoped recovery and flat exhaustive case matching execute. SDK arithmetic interfaces, static abstract methods and user-defined struct operator implementations execute. Fixed arrays execute; callable values are not implemented yet.
:::

## Generic parameters

Constraints follow the signature, one `where` clause per constrained parameter. Multiple requirements in one clause are comma-separated. The intrinsic constraints are `copyable`, `defaultable`, `class`, `struct` and `enum`. Copyable type parameters may additionally require `defaultable`, `struct` or `enum`. The `class` constraint is planned. An integer `const` parameter takes an explicit compile-time argument or is inferred from a fixed-array argument shape.

```hotpotato-run Answer | 42
T Choose<T>(bool first, T a, T b) where T: copyable {
    if (first) return a;

    return b;
}

public u16 Answer() {
    return Choose(true, <u8>42, <u16>13);
}
```

The compiler selects the smallest common lossless type (`u16`) from the arguments. Generic bodies are checked against their stated constraints even if no call instantiates them. Copyability does not imply arithmetic.

```hotpotato-run Answer | 42
u32 Add<N>(u32 value) where N: const u32 {
    return value + N;
}

public u32 Answer() {
    return Add<2>(40);
}
```

The constant `N` is part of the specialization, not a runtime argument.

Array shape inference fixes the element type and the const length directly from the argument.

```hotpotato-run Answer | 42
T At<T, N>(borrow T[N] values, u32 index)
    where T: copyable
    where N: const u32
{
    return values[index];
}

public u32 Answer() {
    var values = [<u32>7, <u32>42, <u32>13];
    return At(values, 1);
}
```

Here the compiler infers `T = u32` and `N = 3`. Repeated occurrences of a length must agree. Array element types match exactly rather than undergoing implicit element-by-element widening.

## Interface constraints

An interface describes the operations a generic function can perform. Arithmetic contracts live in the SDK, not in the compiler's list of constraint keywords.

```hotpotato-run Answer | 42
import Core.Math;

T Add<T>(borrow T a, borrow T b) where T: IAddition<T> {
    return a + b;
}

public u16 Answer() {
    return Add(<u8>40, <u16>2);
}
```

Addition borrows both values and returns a new result. It does not imply that either operand can be copied. Interfaces can compose other interfaces and require intrinsic constraints where necessary.

Static abstract methods can also supply capabilities. In this example the selected integer's SDK implementation supplies the multiplicative identity.

```hotpotato-run Answer | 42
import Core.Math;

T Increment<T>(borrow T value) where T: INumber<T> {
    return value + T.One();
}

public u32 Answer() {
    return Increment(<u32>41);
}
```

## Callable types

Callable types place the return type before `Function`, followed by the parameter types. Parentheses are mandatory for lambda parameter lists, even for one parameter.

```hotpotato
[Pure, NoAlloc]
public T Apply<T>(T value, [Pure, NoAlloc] T Function(T) transform)
    where T: copyable
{
    return transform(value);
}
```

Callables are designed to be stateless, with effect and ownership constraints visible in their signatures.

## Use typed results for recoverable problems

```hotpotato-run Answer 2 | 10
public enum DivideError {
    DivisionByZero,
}

[Pure, NoAlloc]
public Result<u32, DivideError> Divide(u32 numerator, u32 denominator) {
    if (denominator == 0) {
        return Error(DivideError.DivisionByZero);
    }

    return Ok(numerator / denominator);
}

[Pure, NoAlloc]
public Result<u32, DivideError> DivideTwice(u32 numerator, u32 first, u32 second) {
    var intermediate = try Divide(numerator, first);
    return Divide(intermediate, second);
}

public u32 Answer(u32 first) {
    return match DivideTwice(100, first, 5) {
        Ok(value) => value,
        Error(_) => 0,
    };
}
```

`try` outside scoped recovery propagates a typed error through normal function return, not an exception. `Result<void, E>` represents a fallible operation with no useful success payload. `Result<T, void>` has only an `Ok` case; an `Error` cannot be constructed or propagated into it. `Result<void, void>` has payload-free success only. Use `match` when you need to handle outcomes differently.

## Handle several error types together

A `do` block can use `try` several times. The trailing `match` handles each possible error type, even if several calls produce the same type.

```hotpotato-run Answer 2 | 10
enum DivideError { Zero }
enum InputError { Invalid }

Result<u32, DivideError> Divide(u32 numerator, u32 denominator) {
    if (denominator == 0) { return Error(DivideError.Zero); }
    return Ok(numerator / denominator);
}

Result<void, InputError> Check(u32 number) {
    if (number > 100) { return Error(InputError.Invalid); }
    return Ok();
}

public u32 Answer(u32 first) {
    return do {
        try Check(first);
        var intermediate = try Divide(100, first);
        yield try Divide(intermediate, 5);
    } match {
        Ok(value) => value,
        Error(DivideError _) => 0,
        Error(InputError _) => 0,
    };
}
```

`yield` produces the successful block value; `return` still exits the function. Write `Error(Type name)` to bind an error payload, or `Error(Type _)` to discard it explicitly. Every possible error type must have an arm. If the entire expression is void and the do block has no success payload, the `Ok` arm may be omitted.

Match arms can also contain blocks that use `yield`. Conditional expressions use the same rule:

```hotpotato-run Answer 1 | 42
public u32 Answer(bool first) {
    return if (first) {
        var value = <u32>40;
        yield value + 2;
    } else {
        yield <u32>0;
    };
}
```

A void block may simply fall through. Owned values are cleaned up when their scopes exit; explicit `finally` and `defer` are not implemented. Non-local exits through partially evaluated owned temporaries or active borrows are diagnosed rather than abandoning them.
