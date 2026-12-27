# Hot Potato language examples

These are provisional source-language examples, now exercised by the syntax parser test suite, not executable programs yet. Semantic analysis, bytecode compilation, standard library and runtime entry points are not implemented. The file extension and illustrative library APIs are not final decisions. Expected results describe the intended behavior, not test runs.

Examples are organized by topic: basics, collections, generics, errors, text, and embedded. Future multi-file example projects can live in their own subdirectories (for example projects/ExampleName/src/); syntax and formatting tests recursively discover source files, preserving relative paths. Whole-project compilation and execution tests will be added when package manifests and the compiler are implemented.

## Basics

| Example | Tutorial inspiration | Expected behavior |
|---|---|---|
| [Fibonacci](basics/Fibonacci.hp) | [Zig language overview](https://ziglang.org/learn/overview/) | Fibonacci(0) = 0; Fibonacci(10) = 55; Fibonacci(93) = 12200160415121876738; higher indexes eventually fault on checked overflow. |
| [Fibonacci sequence](basics/FibonacciSequence.hp) | [Go Tour: Fibonacci closure](https://go.dev/tour/moretypes/26) | FirstTen returns 0, 1, 1, 2, 3, 5, 8, 13, 21, 34. Explicit mutable struct state replaces deferred captured lambdas. |
| [FizzBuzz](basics/FizzBuzz.hp) | [Rust By Example: functions](https://doc.rust-lang.org/rust-by-example/fn.html) | FizzBuzz(1) = "1", (3) = "Fizz", (5) = "Buzz", (15) = "FizzBuzz". |
| [Square root](basics/SquareRoot.hp) | [Go Tour: loops and functions](https://go.dev/tour/flowcontrol/8) | SquareRoot(0) = 0; SquareRoot(4) is 2; SquareRoot(2) approximates 1.41421356. Named iteration count can be overridden. |

| [Class equality](basics/ClassEquality.hp) | Hot Potato class equality design | CompareStations returns true: distinct objects compare equal by station ID, but identity comparison still distinguishes them. |

## Collections

| Example | Tutorial inspiration | Expected behavior |
|---|---|---|
| [Fibonacci list](collections/FibonacciList.hp) | [C# data collections tutorial](https://learn.microsoft.com/en-us/dotnet/csharp/tour-of-csharp/tutorials/arrays-and-collections) | FirstTwenty returns 20 values, starting at 0 and ending at 4181. The list is explicitly allocated and ownership moves out of the function. |

## Generics

| Example | Tutorial inspiration | Expected behavior |
|---|---|---|
| [Generic pair](generics/GenericPair.hp) | [The Rust Book: generic data types](https://doc.rust-lang.org/book/ch10-01-syntax.html) | MakePair creates an inline pair containing 42 and true. |
| [Generic fixed buffer](generics/GenericBuffer.hp) | [Rust By Example: arrays and slices](https://doc.rust-lang.org/rust-by-example/primitives/array.html) | ReadBuffer(2) returns Some(30); ReadBuffer(4) returns None. Type and length specialize at compile time. |
| [Generic owner](generics/GenericOwner.hp) | [Rust By Example: ownership and moves](https://doc.rust-lang.org/stable/rust-by-example/scope/move.html), [C# object initializers](https://learn.microsoft.com/en-us/dotnet/csharp/programming-guide/classes-and-structs/object-and-collection-initializers) | ReadCounter returns 7. A generic class stores an explicitly moved owner; the original variable is no longer available. |
| [Generic callback](generics/GenericCallback.hp) | [C# delegates and lambdas](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/types/delegates-lambdas) | ApplyBoth returns 15; callables carry no state and must satisfy the effect contract. Callable types use return-first Function syntax. |

## Errors

| Example | Tutorial inspiration | Expected behavior |
|---|---|---|
| [Checked division](errors/CheckedDivision.hp) | [Rust By Example: Result](https://doc.rust-lang.org/rust-by-example/std/result.html) | Divide(10, 2) = Ok(5); Divide(10, 0) = Error(DivisionByZero). DivideTwice(100, 2, 5) = Ok(10); failures propagate using try. |
| [Nested outcome](errors/NestedOutcome.hp) | [The Rust Book: generic enums](https://doc.rust-lang.org/book/ch10-01-syntax.html) | DescribeLookup(false, false) = -1; (true, false) = 0; (true, true) = 12. |

## Text

| Example | Tutorial inspiration | Expected behavior |
|---|---|---|
| [First word](text/FirstWord.hp) | [The Rust Book: the slice type](https://doc.rust-lang.org/book/ch04-03-slices.html) | FirstWord("hello world") borrows "hello" without allocating; a string with no spaces yields a full-string slice. |

## Embedded tutorial adaptations

These examples isolate application logic and illustrate native calls through ordinary namespace imports. The native wrappers receive already initialized hardware handles from their caller. Hardware namespace names, signatures, error types and manifest schema are provisional; event registration, scheduling and concrete resource opening/lifetimes remain runtime/native-library design work.

| Example | Tutorial inspiration | Expected behavior |
|---|---|---|
| [Blink](embedded/Blink.hp) | [Arduino Blink Without Delay](https://docs.arduino.cc/built-in-examples/digital/BlinkWithoutDelay/), [Raspberry Pi Pico examples](https://github.com/raspberrypi/pico-examples) | With default period, LED is on at 0 ms, off at 500 ms, on at 1000 ms. No blocking. |
| [Debounce](embedded/Debounce.hp) | [Arduino Debounce](https://docs.arduino.cc/built-in-examples/digital/Debounce) | A new sampled input must stay stable for the configured interval before the output changes. |
| [Analog scaling](embedded/AnalogScale.hp) | [Arduino built-in examples](https://docs.arduino.cc/built-in-examples/) | ScaleSample(0) = Ok(0); ScaleSample(4095) = Ok(255); ScaleSample(4096) = Error(InvalidRange). |

The [ESP-IDF GPIO example](https://github.com/espressif/esp-idf/tree/master/examples/peripherals/gpio/generic_gpio), [ESP-IDF peripheral examples](https://github.com/espressif/esp-idf/tree/master/examples/peripherals), and Raspberry Pi Pico SDK example catalog provide reference scenarios for the runtime/HAL phase: GPIO edges, timers, PWM, ADC, I2C/SPI, storage and power management. These are not chosen hardware bindings.

The examples are independent adaptations of familiar exercises, not copies of tutorial source code. Each exposes functions with meaningful return values instead of assuming a console, main function, or device-specific runtime entry point.

## Design review observations

- The typed literal form and contextual typing make numeric widths visible without constructor-style syntax.
- Fibonacci exposes the checked overflow contract, the benefit of compile-time evaluation, and why explicit state is useful without closures.
- A fixed array needs complete initialization; recursively defaultable numeric elements satisfy that rule. A list uses explicit construction and length/capacity semantics.
- Explicit borrow of otherwise copyable arrays, optional injection/pattern names, the generic list API names (Add and indexing), exact string interpolation notation, string literal ownership/promotion, contextual enum construction, wildcard pattern spelling, and test harness naming are illustrative and still need specification.
- The embedded wrappers illustrate native calls, while the other examples remain runtime-independent. None require hidden global mutable state. They can become positive fixtures for a future compiler, paired with negative fixtures for invalid casts, unused returns, moved owners, and illegal borrows.

## Illustrative native binding contracts

These declarations are assumptions for the examples, not implemented APIs or a settled manifest format.

| Namespace | Illustrative signature | Behavior |
|---|---|---|
| `Hardware.Gpio` | `OutputPin.Write(bool) -> Result<void, GpioError>` | Mutable receiver; fallible write; success has no payload. |
| `Hardware.Gpio` | `InputPin.Read() -> Result<bool, GpioError>` | Borrowed receiver; reports a sampled level or an error. |
| `Hardware.Time` | `MonotonicMilliseconds() -> u64` | Reads the runtime clock; not pure. |
| `Hardware.Adc` | `AnalogInput.Read() -> Result<u16, AdcError>` | Borrowed receiver; returns a sample or an error. |

The manifest would declare the required GPIO, time and ADC native capabilities and compatible versions. The compiler checks their typed binding contracts, including effects and ownership; the runtime checks availability before activating the app. No source-level native keyword or package qualifier is needed.
