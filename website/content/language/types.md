---
title: Structured types and text
description: The design of structs, classes, collections, characters and strings.
---

:::note
This page describes accepted language design. Structured values and text currently parse but are not yet supported by the semantic compiler and VM.
:::

## Structs and classes

A struct is an inline value type. A class owns a separately allocated instance; copies and moves have different ownership semantics.

```hotpotato
public struct Pair<TFirst, TSecond> {
    public TFirst First { get; init; }
    public TSecond Second { get; init; }
}
```

Properties can have getters, setters and initialization-only access. Required fields must be initialized before an object can be used. Struct equality is structural; a class can implement a pure instance `Equals` method. `===` checks identity rather than value equality.

## Arrays and lists

A fixed array such as `u8[4]` has a compile-time length and inline storage. An explicitly allocated `List<u8>` has a runtime length. Borrowed elements must not survive list resizing. A removed owned value transfers ownership to the remover.

## Characters and strings

Characters use single quotes, strings double quotes. A character represents a Unicode scalar, not a UTF-8 byte; a byte may compare against the ordinal value of a character without narrowing. Producing a byte from a character requires a checked conversion.

Immutable strings use UTF-8. A slice is a borrowed view; byte-oriented operations do not decode characters or copy the string. The planned interpolation form permits variable names only, such as `$"{name}"`. Double the braces to produce literal braces.

The `examples/text/FirstWord.hp` fixture uses byte offsets and a space comparison. Its library method names are provisional.

## Enums and optional values

Enums can represent plain named cases or carry values. Optional types express absence explicitly rather than relying on sentinel integers. See [generics and errors](/language/generics-errors/).
