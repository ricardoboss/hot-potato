---
title: Generics, callbacks and errors
description: Reusable typed code, explicit constraints and typed error propagation.
---

:::note
Type-generic inline structures, basic tagged enums, Result, try, scoped recovery and flat exhaustive case matching execute. Generic functions, constraints and callable values are not implemented yet.
:::

## Generic parameters

Constraints follow the signature, one `where` clause per constrained parameter. Multiple requirements in one clause are comma-separated. A compile-time integer parameter can specify an array length.

```hotpotato
[Pure, NoAlloc]
public T? TryAt<T, N>(borrow T[N] data, u32 index)
    where T: copyable
    where N: const u32
{
    if (index >= N) {
        return null;
    }

    return data[index];
}
```

The element can be returned as a copy because of its constraint.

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
