---
title: Error reference
description: Compiler diagnostic codes, causes, and fixes.
---

## HP1001 — Unrecognized character {#hp1001}

The lexer encountered a character that does not belong to a Hot Potato token.

```hotpotato-error HP1001
i32 Answer() { return @42; }
```

Remove the unexpected character.

```diff HP1001
- i32 Answer() { return @42; }
+ i32 Answer() { return 4; }
```

## HP1002 — Unexpected token {#hp1002}

The parser encountered a token that does not fit the grammar, or an expected token is missing.

```hotpotato-error HP1002
i32 Answer() { return 42 }
```

Add the missing statement terminator.

```diff HP1002
- i32 Answer() { return 42 }
+ i32 Answer() { return 42; }
```

## HP1003 — Invalid character literal {#hp1003}

A character literal must contain exactly one Unicode scalar value.

```hotpotato-error HP1003
char Letter() { return 'ab'; }
```

Use a single character, or a string literal for multiple characters.

```diff HP1003
- char Letter() { return 'ab'; }
+ char Letter() { return 'a'; }
```

## HP1004 — Invalid literal escape or scalar {#hp1004}

The literal contains an invalid escape sequence or Unicode scalar value.

```hotpotato-error HP1004
char Letter() { return '\q'; }
```

Use a supported escape, or omit the backslash if you intended a literal character.

```diff HP1004
- char Letter() { return '\q'; }
+ char Letter() { return 'q'; }
```

## HP1005 — Invalid interpolation {#hp1005}

String interpolation accepts a single variable name inside each pair of braces. Literal braces must be doubled.

```hotpotato-error HP1005
string Describe(i32 x) { return $"Value: {x + 1}"; }
```

Evaluate the expression before interpolating it.

```diff HP1005
- string Describe(i32 x) { return $"Value: {x + 1}"; }
+ string Describe(i32 x) {
+     var next = x + 1;
+     return $"Value: {next}";
+ }
```

## HP1006 — Invalid generic constraint {#hp1006}

A where clause must refer to a declared generic parameter, and each parameter can have at most one where clause.

```hotpotato-error HP1006
void F<T>() where U: class { }
```

Use the declared parameter.

```diff HP1006
- void F<T>() where U: class { }
+ void F<T>() where T: class { }
```

## HP2001 — Feature not implemented yet {#hp2001}

The syntax is recognized, but the compiler does not yet support the feature in executable programs.

```hotpotato-error HP2001
char Answer() { return '4'; }
```

Use an implemented feature if it fits your program. See [feature status](/reference/status/).

```diff HP2001
- char Answer() { return '4'; }
+ i32 Answer() { return 42; }
```

## HP2002 — Incompatible type {#hp2002}

An expression, declaration, or operator uses an incompatible type. Implicit numeric conversions must be lossless for the entire source type.

```hotpotato-error HP2002
u8 Answer() { return <u32>42; }
```

Use a value with the required type or an explicit checked conversion.

```diff HP2002
- u8 Answer() { return <u32>42; }
+ u8 Answer() { return <u8>42; }
```

## HP2003 — Duplicate declaration {#hp2003}

A name appears more than once in the relevant scope, or a local shadows another local.

```hotpotato-error HP2003
i32 Answer(i32 x, i32 x) { return x; }
```

Give each declaration a distinct name.

```diff HP2003
- i32 Answer(i32 x, i32 x) { return x; }
+ i32 Answer(i32 x, i32 y) { return x + y; }
```

## HP2004 — Unknown identifier {#hp2004}

The referenced local, constant, function or imported namespace does not exist or is inaccessible.

```hotpotato-error HP2004
i32 Answer() {
    return result;
}
```

Declare the identifier or correct its name.

```diff HP2004
  i32 Answer() {
+     var result = 42;
      return result;
  }
```

## HP2005 — Invalid arguments {#hp2005}

A call omits a required argument, supplies too many positional arguments, or uses an unknown or duplicate named argument.

```hotpotato-error HP2005
i32 Double(i32 x) { return x * 2; }
i32 Answer() { return Double(); }
```

Pass the required argument.

```diff HP2005
  i32 Double(i32 x) { return x * 2; }
- i32 Answer() { return Double(); }
+ i32 Answer() { return Double(21); }
```

## HP2006 — Missing return value {#hp2006}

A non-void function must return a value on every reachable path.

```hotpotato-error HP2006
i32 Answer(bool ready) {
    if (ready) { return 42; }
}
```

Return a value on the remaining path.

```diff HP2006
  i32 Answer(bool ready) {
      if (ready) { return 42; }
+     return 0;
  }
```

## HP2007 — Unused local {#hp2007}

A local variable is declared but never read.

```hotpotato-error HP2007
i32 Answer() {
    var result = 42;
    return 0;
}
```

Use the variable or remove its declaration.

```diff HP2007
  i32 Answer() {
      var result = 42;
-     return 0;
+     return result;
  }
```

## HP2008 — Unused result {#hp2008}

A non-void expression result cannot be discarded implicitly. A bare value expression (such as a variable or a property read) is not a valid statement.

```hotpotato-error HP2008
i32 Get() { return 42; }
void Run() { Get(); }
```

Use the result or explicitly discard it.

```diff HP2008
  i32 Get() { return 42; }
- void Run() { Get(); }
+ void Run() { _ = Get(); }
```

## HP2009 — Modification of constant {#hp2009}

A local declared with const cannot be modified.

```hotpotato-error HP2009
i32 Answer() {
    const i32 x = 1;
    x = 42;
    return x;
}
```

Use a mutable local if its value must change.

```diff HP2009
  i32 Answer() {
-     const i32 x = 1;
+     i32 x = 1;
      x = 42;
      return x;
  }
```

## HP2010 — Invalid compile-time arithmetic {#hp2010}

A statically known arithmetic operation fails, for example because of overflow or division by zero.

```hotpotato-error HP2010
u8 Answer() { return <u8>255 + <u8>1; }
```

Use a type that can represent the result, or correct the expression.

```diff HP2010
- u8 Answer() { return <u8>255 + <u8>1; }
+ u16 Answer() { return <u16>255 + <u16>1; }
```

## HP2011 — Constant evaluation failed {#hp2011}

The compiler could not evaluate a constant initializer, for example because constants depend on each other cyclically.

```hotpotato-error HP2011
const i32 A = B;
const i32 B = A;
```

Break the dependency cycle.

```diff HP2011
  const i32 A = B;
- const i32 B = A;
+ const i32 B = 42;
```

## HP2012 — Effect contract violation {#hp2012}

A function violates its Pure, ReadOnly or NoAlloc contract, or a context requires nonblocking execution but the function may block, directly or indirectly.

```hotpotato-error HP2012
import Core.Components;
class Counter : StatefulComponent<CounterState> {}
class CounterState : ComponentState<Counter, void> {
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    i32 count;
    [ReadOnly]
    void Reset() { count = 0; }
}
```

Remove the guarantee if mutation is intentional, or make the function read-only.

```diff HP2012
  import Core.Components;
  class Counter : StatefulComponent<CounterState> {}
  class CounterState : ComponentState<Counter, void> {
      protected override List<ComponentDescription> DescribeChildren() { return []; }
      i32 count;
-     [ReadOnly]
      void Reset() { count = 0; }
  }
```


## HP2013 — Resource storage exceeds the application limit {#hp2013}

An application declares a resource budget smaller than a function's required local storage or a call's required operand stack. Increase the corresponding `localBytes` or `stackValues` limit in the project manifest, or reduce storage required by the function.

## HP2014 — Possible resource admission rejection {#hp2014}

The configured finite budget may reject a timer creation, event connection or job submission. Increase the relevant limit or handle the typed rejection. This warning does not prevent building the application.

## Device communication

Device errors identify the operation and port. Wire failures also identify the request, phase and elapsed time; for example, an installation can fail while negotiating runtime capabilities rather than while writing flash.

Use `--trace-protocol` on the failing device command for decoded exchanges and boot diagnostics. Wi-Fi credentials are not included in the trace.
