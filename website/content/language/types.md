---
title: Structured types and text
description: The design of structs, classes, collections, characters and strings.
---

:::note
Inline structs and tagged enums, including owned list fields and concrete generic specializations, execute with compact storage and typed handle slots. Copyable enum payloads remain packed. Fixed-size arrays execute with inline storage. General classes, additional collections and optional value semantics are not implemented yet. Owned immutable UTF-8 strings execute in the VM.
:::

## Structs and classes

A struct is an inline value type. A class owns a separately allocated instance; copies and moves have different ownership semantics.

```hotpotato-run Answer | 42
public struct Pair<TFirst, TSecond> {
    public TFirst First { get; init; }
    public TSecond Second { get; init; }
}

Pair<u8, u8> Make() {
    return new Pair<u8, u8> { First = 20, Second = 22 };
}

public u8 Answer() {
    var pair = Make();
    return pair.First + pair.Second;
}
```

Class members may be `protected`, accessible to the declaring class and derived classes. Overrides preserve the inherited visibility. File-level declarations and struct members cannot be protected.

Properties can have getters, setters and initialization-only access. Required fields must be initialized before an object can be used. Struct equality is structural; a class can implement a pure instance `Equals` method. `===` checks identity rather than value equality.

## Arrays and lists

A fixed array such as `u8[4]` has a compile-time length and inline storage. Lengths use integer literals or const parameters. Array literals initialize every element; a defaultable element type allows safe default initialization instead. Indexing uses a checked `u32` index, and `Length` exposes the declared length.

```hotpotato-run Answer | 42
public u32 Answer() {
    u32[3] values;
    values[1] = 42;
    return values[1];
}
```

Nested fixed arrays and structs use the same inline layout. A named array with owned elements can move an element at a statically known index; reinitialize the element before moving or borrowing the entire array. A variable index can borrow an owned element, conservatively borrowing the whole array. Dynamic moves of owned elements are not permitted.

An explicitly allocated `List<u8>` has a runtime length. Borrowed elements must not survive list resizing. A removed owned value transfers ownership to the remover.

## Characters and strings

Characters use single quotes, strings double quotes. A character represents a Unicode scalar, not a UTF-8 byte; a byte may compare against the ordinal value of a character without narrowing. Producing a byte from a character requires a checked conversion.

Strings own immutable UTF-8 bytes. Literals create a bounded allocation; `move` transfers ownership and `borrow` grants read-only access. `Clone()` creates an independent owned copy. `ByteLength` is the number of UTF-8 bytes, not Unicode characters. Equality compares bytes ordinally.

```hotpotato-run TextBytes | 6
public u32 TextBytes() {
    var text = "\u00e4\U0001f600";
    var copy = text.Clone();
    if (text == copy) {
        return copy.ByteLength;
    }
    return 0;
}
```

Borrowed slices, Unicode scalar iteration, numeric text formatting and interpolation are not implemented yet. The planned interpolation form permits variable names only, such as `$"{name}"`. Double the braces to produce literal braces.

The `examples/text/FirstWord.hp` fixture uses byte offsets and a space comparison. Its library method names are provisional.

## Enums and optional values

Enums can represent plain named cases or carry values. Optional types express absence explicitly rather than relying on sentinel integers. See [generics and errors](/language/generics-errors/).
