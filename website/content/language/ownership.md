---
title: Ownership and borrowing
description: Understand who owns data, who may access it, and when resources are released.
---

:::note
Ownership and borrow checking are language design commitments, not implemented semantic checks yet.
:::

## Move responsibility explicitly

Owned values have one owner. A `move` transfers that responsibility; the original owner may no longer be used.

```hotpotato
public class Counter {
    public i32 Value { get; init; }
}

public class Box<T>
    where T: class
{
    public T Value { get; init; }
}

public Box<T> BoxObject<T>(move T value)
    where T: class
{
    return new Box<T> {
        Value = move value,
    };
}
```

Simple numbers and recursively copyable values do not need ownership transfers. Copyability is compiler-inferred, not an interface that performs hidden allocation.

## Borrow to access

A read-only borrow permits access without ownership transfer. Mutable borrowing requires exclusive access. Borrow lifetimes end at last use where the compiler can prove it. Do not move an owner while a borrow is live, or allow a borrowed value to outlive its owner.

A returned borrow must be tied to a live owner. Disjoint fields can be borrowed independently when the compiler proves the accesses do not overlap.

## Cleanup

Owned values are cleaned up deterministically when their scope ends. The planned `keep` form retains a value for scope-bound cleanup. Cleanup must not block or fail; use an explicit operation for fallible resource closing.

There is no garbage collector. Native libraries must honor their ownership and effect contracts as well.
