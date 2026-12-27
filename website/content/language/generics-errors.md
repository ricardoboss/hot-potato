---
title: Generics, callbacks and errors
description: Reusable typed code, explicit constraints and typed error propagation.
---

:::note
These features have parser coverage but are not yet supported by executable code generation.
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

```hotpotato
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
```

`try` propagates a typed error through normal function return, not an exception. `Result<void, E>` represents a fallible operation with no useful success payload. Use `match` when you need to handle outcomes differently.
