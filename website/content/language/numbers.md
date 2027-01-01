---
title: Numbers and control flow
description: Integer widths, literals, checked conversions and expression rules.
---

## Scalar types

| Type | Meaning |
| --- | --- |
| `bool` | Boolean |
| `i8`, `i16`, `i32`, `i64` | Signed integers with fixed widths |
| `u8`, `u16`, `u32`, `u64` | Unsigned integers with fixed widths |
| `void` | No returned value |

These are executable. Floating-point types `f32` and `f64`, `char` and `string` are in the grammar but not yet executable.

## Literals and conversions

An explicit numeric type precedes the literal: `<u32>42`. When the intended type is clear from context, an ordinary number is enough.

```hotpotato-run Wider | 755
public u64 Wider() {
    u8 small = 255;
    var wider = <u64>500;
    return wider + small;
}
```

Lossless implicit conversions are allowed. A potentially lossy conversion uses an explicit checked cast, such as `(u8)wider`. It faults if the value cannot fit.

## Arithmetic and comparisons

The scalar compiler supports arithmetic, comparisons, conditions, locals, calls and loops. Integer overflow and division by zero fault. Bitwise AND, OR, XOR, complement and shifts preserve the operand width. Signed right shifts extend the sign bit; left shifts deliberately discard shifted-out bits. Shift counts outside zero through width minus one fault. Compound bitwise assignments are not implemented yet.

The SDK's `LeadingZeroCount` works across all eight supported integer widths, including signed values.

```hotpotato-run Answer | 8
import Core.Bits;

public u32 Answer() {
    return LeadingZeroCount(<u8>0);
}
```

Nested generic closing brackets can be adjacent; a shift operator must have adjacent characters. Whitespace does not resolve a generic-call ambiguity; parenthesize a comparison if necessary.

## Mutations and blocks

```hotpotato
for (u32 i = 0; i < 10; i++) {
    // Loop body.
}
```

Use assignments and increments as statements or loop updates. Do not use `x++` or `x = y` as the value of an argument, a condition or another expression.

The compiler rejects unused locals. Use a meaningful result or deliberately discard it where the language allows; non-void results should not be silently lost.
