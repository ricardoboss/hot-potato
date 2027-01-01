---
title: Ownership and borrowing
description: Understand who owns data, who may access it, and when resources are released.
---

:::note
Owned lists of copyable inline values support moves, call-scoped read-only and mutable borrows, checked access, and deterministic cleanup. Immutable UTF-8 strings support moves, read-only borrows and explicit cloning; mutable string borrows are invalid. General class ownership and stored or returned borrows remain implementation tasks.
:::

Borrowing modes are inferred from the resolved parameter declaration. The language server shows inferred mutable access with an inlay hint; `move` remains explicit.

## Move responsibility explicitly

```hotpotato-run Answer | 42
void Append(borrow mutable List<u32> values) {
    values.Add(32);
}

u32 First(borrow List<u32> values) {
    return values[0];
}

public u32 Answer() {
    var values = new List<u32>();
    values.Add(10);
    Append(values);
    var owned = move values;
    return First(owned) + owned[1];
}
```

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

Simple numbers and recursively copyable values do not need ownership transfers. The compiler infers copyability.

## Borrow to access

A read-only borrow permits access without ownership transfer. A borrow cannot satisfy a return, assignment, or argument that requires ownership; use `move` to transfer an owned value. Mutable borrowing requires exclusive access. Borrow lifetimes end at last use where the compiler can prove it. Do not move an owner while a borrow is live, or allow a borrowed value to outlive its owner.

Matching explicit borrow modifiers on call arguments are accepted; the editor marks redundant modifiers and offers a quick fix that preserves comments.

A returned borrow must be tied to a live owner. Disjoint fields can be borrowed independently when the compiler proves the accesses do not overlap.

## Cleanup

Owned values are cleaned up deterministically when their scope ends. The planned `keep` form retains a value for scope-bound cleanup. Cleanup must not block or fail; use an explicit operation for fallible resource closing.

There is no garbage collector. Native libraries must honor their ownership and effect contracts as well.
