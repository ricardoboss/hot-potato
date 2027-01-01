# ADR 0006 — Function effects and guarantees

- **Status:** Accepted
- **Date:** 2026-12-26

## Context

An embedded language needs useful guarantees for correctness, resource usage and rapid reload. Begin with actual scenarios rather than introducing a separate keyword for every conceivable property.

| Scenario | What the compiler or runtime needs to know |
|---|---|
| Compute a view from application state | Reads only explicit inputs; no observable mutation or I/O. |
| Call on a const object | No mutation of the receiver or its owned contents through direct or indirect calls. |
| Use borrowed data safely | Reads, mutable borrows, ownership transfer, reference escape and lifetimes. |
| Precompute constants | Inputs known at compile time; operations evaluable on the host without device-specific effects. |
| Avoid redundant runtime calls | Observable effects, changing-state dependencies, possible traps or nontermination. |
| Bound RAM and timing costs | Heap allocation, stack requirements and owned-resource cleanup. |
| Keep event dispatch and reload responsive | Blocking, yielding, nontermination, and native call completion/cancellation boundaries. |
| Access hardware only when needed | Native capabilities, I/O, and reads of changing external state. |
| Recover from failure | Typed success/error outcome and resources/state affected before failure. |
| Sleep and wake | CPU/peripheral activity requirements and work/state that must survive suspension. |
| Asynchronous callbacks | Retained references, ownership transfers and work that can touch state after return. |
| Deterministic testing and replay | Dependence on recorded inputs versus nondeterminism, global state or hardware. |

## Decision

Use an inference-first effect model with independent, composable guarantees. The compiler gathers information about state effects, ownership/lifetimes, resource cost, execution behavior, native capabilities and failure outcomes. These groups are not exclusive function categories. Multiple guarantees can coexist; implications are permitted; contradictory requirements must be rejected.

Support C#-inspired function attributes instead of adding reserved words for every guarantee. Combine attributes in a single bracketed comma-separated list (e.g. `[Pure, NoAlloc]`). The following explicit assertions are selected:

| Attribute | Required guarantee |
|---|---|
| `[ReadOnly]` | No mutation of the receiver or its owned contents, including indirect calls. Other effects are allowed. |
| `[Pure]` | No observable application-state mutations, I/O or reads of changing external state; behavior depends on explicit inputs, including the receiver, and immutable constants. Implies read-only receiver. |
| `[NoAlloc]` | No heap allocation, directly or indirectly, including through native calls. |
| `[MayBlock]` | Explicitly declares that execution may block. Nonblocking execution is inferred, not asserted with an attribute. |

A pure function can allocate temporary values or return newly owned objects. Internal VM state (evaluation stack, local temporaries) is not observable application state. Purity alone does not establish termination or freedom from traps.

Infer the same guarantees for unannotated functions when they can be proved. Explicit attributes are proof obligations: a violated or unprovable guarantee is a compiler error. In a pure context, a function whose purity cannot be established cannot be called. Absence of established guarantees is unknown, not proof of impurity.

Callable types can require the same effect guarantees as function declarations, using the existing attributes where applicable. A function value is assignable only if its signature and ownership modes are compatible and its verified guarantees satisfy every requirement of the expected callable type. Stronger guarantees satisfy weaker requirements. Indirect invocations are checked against the callable type; receiver-free functions do not require a separate receiver-access assertion. V1 uses Dart-style return-first callable types, e.g. `[Pure, NoAlloc] T Function(T)`, `void Function(move Screen)`, and `void Function(i32 Function(Screen))`. Parameter types include access modes and may themselves be callable types. A borrowed return is written `borrow Screen Function(Screen)`; prefix effect attributes constrain the callable signature. Callable values remain stateless in V1.

### Inferred effect presentation (2027-01-01)

For the next implementation, infer and expose proven effects rather than requiring users to write redundant guarantees. Show an inferred `[MayBlock]` inlay on functions that can block; expose proven explicit guarantees and inferred `[MayBlock]` in hover. Nonblocking is the default and is not shown. Effect labels link to their release-version documentation. Unproven effects remain unknown, and native functions require trusted contracts. Native declarations are nonblocking unless they explicitly carry `[MayBlock]`. The SDK manifest supplies the trusted contract; bytecode v2 represents `MayBlock` as native effect bit 8 and function marker 17. Older images require recompilation and matching firmware. The former `[NonBlocking]` source attribute is removed without a compatibility alias in 0.1.1. Each effect has a dedicated documentation page with examples demonstrating its contract and violations.

### Redundant annotation inspections (2027-01-01)

Offer editor-only removal of effect annotations on ordinary implemented functions when independently proved by the compiler. Preserve explicit public, protected, virtual, override, interface and native contracts; avoid suggesting removal based on individual generic specializations. Reuse scoped quick fixes and preserve comments and adjacent attributes. Show inferred guarantees in the existing hover; do not introduce additional effect inlay hints.

## Enforcement

- **Compiler:** check typing, ownership, borrow lifetimes and transitive effects through calls, including implicit construction, property accessors, initialization, and deterministic destruction of owned values on every exit path. These operations cannot bypass a function effect contract. Fold constructor computations when compile-time inputs and evaluation safety are established; `const` alone does not establish compile-time knowledge. Combine guarantees by conjunction. Infer and fold compile-time expressions whenever safe; an immutable runtime value is not necessarily compile-time known. Preserve failure, termination and observable behavior when optimizing.
- **Native bindings:** provide trusted version, capability, effect and lifetime contracts. Unknown native effects are conservative. Binding implementations must uphold the contracts; the compiler cannot prove arbitrary C/C++ code correct.
- **Runtime:** validate incoming bytecode and enforce concrete memory and execution limits. Runtime checks complement source-level proofs. The V1 trust and validation boundary is defined in the [compiler and deployment ADR](0007-compiler-and-deployment.md); the [application lifecycle ADR](0002-application-lifecycle.md) defines nonblocking handlers, component descriptions, initialization, worker scheduling and native cancellation. Resource defaults and accounting are deferred to ADR 0011.
- **Language semantics:** ownership, borrowing and typed error outcomes are required, not optional effect attributes. See [language and memory ADR](0004-language-memory.md).

Do not add an explicit compile-time evaluation attribute until a demonstrated need for mandatory evaluation. Track allocation, blocking, hardware access, async lifetimes and other relevant facts internally; expose only useful, independently checkable contracts.

## Further decisions

Further ownership/effect proof and fault-time cleanup decisions are tracked in [ADR 0015](provisional/0015-ownership-effects-and-fault-analysis.md). Resource defaults and accounting are tracked in [ADR 0011](provisional/0011-lifecycle-sdk-and-limits.md).

## Reference languages

- [C++ const and functions](https://learn.microsoft.com/en-us/cpp/cpp/functions-cpp) — read-only receivers and compile-time evaluation.
- [Rust references](https://doc.rust-lang.org/reference/types/pointer.html) and [constant evaluation](https://doc.rust-lang.org/reference/const_eval.html) — ownership and compile-time evaluation.
- [Zig language reference](https://ziglang.org/documentation/) — compile-time operations and explicit memory concerns.
- [D function attributes](https://dlang.org/spec/function.html) — independent purity, safety and allocation-related contracts. D's weak purity and `@nogc` semantics are not identical to Hot Potato's stronger intended guarantees.
- [Nim effect tracking](https://nim-lang.org/docs/manual.html) — inferred function effects.
- [C# attributes](https://learn.microsoft.com/en-us/dotnet/csharp/advanced-topics/reflection-and-attributes/) — familiar annotation style.
