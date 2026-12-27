# Hot Potato language examples

These are provisional source-language examples for paper validation, not executable programs yet. The compiler, host test runner, standard library and runtime entry points are not implemented. The file extension and illustrative library APIs are not final decisions. Expected results describe the intended behavior, not test runs.

| Example | Tutorial inspiration | Expected behavior |
|---|---|---|
| [Fibonacci](Fibonacci.hp) | [Zig language overview](https://ziglang.org/learn/overview/) | Fibonacci(0) = 0; Fibonacci(10) = 55; Fibonacci(93) = 12200160415121876738; higher indexes eventually fault on checked overflow. |
| [Fibonacci sequence](FibonacciSequence.hp) | [Go Tour: Fibonacci closure](https://go.dev/tour/moretypes/26) | FirstTen returns 0, 1, 1, 2, 3, 5, 8, 13, 21, 34. Explicit mutable struct state replaces deferred captured lambdas. |
| [Fibonacci list](FibonacciList.hp) | [C# data collections tutorial](https://learn.microsoft.com/en-us/dotnet/csharp/tour-of-csharp/tutorials/arrays-and-collections) | FirstTwenty returns 20 values, starting at 0 and ending at 4181. The list is explicitly allocated and ownership moves out of the function. |
| [FizzBuzz](FizzBuzz.hp) | [Rust By Example: functions](https://doc.rust-lang.org/rust-by-example/fn.html) | FizzBuzz(1) = "1", (3) = "Fizz", (5) = "Buzz", (15) = "FizzBuzz". |
| [Checked division](CheckedDivision.hp) | [Rust By Example: Result](https://doc.rust-lang.org/rust-by-example/std/result.html) | Divide(10, 2) = Ok(5); Divide(10, 0) = Error(DivisionByZero). DivideTwice(100, 2, 5) = Ok(10); failures propagate using try. |
| [Square root](SquareRoot.hp) | [Go Tour: loops and functions](https://go.dev/tour/flowcontrol/8) | SquareRoot(0) = 0; SquareRoot(4) is 2; SquareRoot(2) approximates 1.41421356. Named iteration count can be overridden. |

The examples are independent adaptations of familiar exercises, not copies of tutorial source code. Each exposes functions with meaningful return values instead of assuming a console, main function, or device-specific runtime entry point.

## Design review observations

- The typed literal form and contextual typing make numeric widths visible without constructor-style syntax.
- Fibonacci exposes the checked overflow contract, the benefit of compile-time evaluation, and why explicit state is useful without closures.
- A fixed array needs complete initialization; recursively defaultable numeric elements satisfy that rule. A list uses explicit construction and length/capacity semantics.
- The generic list API names (Add and indexing), exact string interpolation notation, string literal ownership/promotion, contextual enum construction, wildcard pattern spelling, and test harness naming are illustrative and still need specification.
- The examples deliberately avoid native calls and hidden global mutable state. They can become positive fixtures for a future compiler, paired with negative fixtures for invalid casts, unused returns, moved owners, and illegal borrows.
