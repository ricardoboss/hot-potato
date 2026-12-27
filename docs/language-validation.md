# Language design validation

This is a paper review of the provisional language semantics, not an implementation or executed compiler test suite. Syntax used in scenarios is illustrative. The ADRs remain authoritative for accepted decisions. Runtime architecture and toolchain implementation are separate tracks.

## Review cases

| Scenario | Expected from agreed semantics | Remaining question |
|---|---|---|
| Point struct copied, then mutated | Original unchanged; inline values copy only if recursively copyable. | Resolved: recursively copyable values copy; structs compare structurally without overrides, classes allow pure custom equality and separate identity comparisons. |
| Owned screen passed by value, mutable borrow, then explicit move | Plain argument borrows read-only; explicit mutable access is exclusive; use after move rejected. | Resolved: allow proven-disjoint field/element access; prohibit overlapping access or invalidation. Detailed inference remains implementation work. |
| Returned borrow of a field, then move of the owner | Reject move if returned borrow is still live; allow after last use. | Resolved: restrict every possible source owner until the returned borrow ends; narrow only when provable. |
| Borrow wrapped in an enum, generic list or struct | Cannot bypass the ban on storing borrowed references in fields. | Resolved: generic arguments are ordinary types; borrowed access is a separate mode, and recursively stored borrowed values are rejected. Scoped aggregate borrows deferred. |
| List insertion/removal while an element is borrowed | Reject structural mutation; remove otherwise returns ownership. | Resolved: proven-disjoint element borrows permitted; structural mutations require exclusive access to whole list. |
| Fixed array of nondefaultable elements | Require complete initialization; list spare capacity is inaccessible. | Resolved: generic compile-time integer value parameters express fixed lengths with specialization; the grammar uses trailing `where N: const u32` clauses and fixed-array types. |
| Required init property plus constructor | Every required value must be supplied, and incomplete receiver cannot escape. | Resolved receiver-access rule: no ordinary methods or escape before complete initialization; read only initialized fields. Receiver-dependent defaults rejected. Exact order of independent initializers remains open. |
| Pure function constructs and destroys temporary resource | Only observable effects matter; no-allocation and nonblocking are independent. | Resolved: implicit construction, accessors and destruction participate in transitive effect analysis. |
| Result propagated with try, including owned error | Success extracts payload; error follows normal return and scope cleanup; named owner requires explicit move. | Resolved: no result-specific must-handle obligation after assignment; unused locals and owning parameters are errors, copied/borrowed parameters exempt. Explicit discard or scope-owned keep accounts for intentionally unused values. |
| Match consumes an enum in one expression | Own selected payload; cleanup at branch exit; original consumed on every path. | Resolved: nested patterns in v1, guards deferred; single-expression arms with unique losslessly compatible result type, early return excluded. |
| Enum with numeric aliases reordered | Stable numeric values and canonical text names; exhaustive over values, not alias spellings. | Exact backing conversion and equality APIs. |
| Two imported packages export the same qualified name | Ambiguous short names cannot be chosen arbitrarily. | Resolved: reject duplicate exported fully qualified type names across packages in v1; package name stays out of source; aliases deferred. |
| Overloaded callback with NoAlloc requirement | Resolve before upload; reject incompatible effects or ambiguous signatures. | Resolved ranking: prefer exact matches, reject mixed-better ambiguity; overlapping default signatures rejected at declaration time, no return/effect/ownership-only overloads. Callable types use return-first `Function` syntax with effect and ownership annotations. |
| Immutable global constant with runtime-owned value | No mutable global state. | Resolved: fully compile-time-built immutable data in static storage; not movable; clone explicitly for owned copies. Representation and exact evaluator details are separate. |
| Narrowing integer or float conversion | Explicit operation required for potentially lossy conversion. | Resolved: checked casts by default, typed-result conversion, explicit masks/clamping; floating-to-integer truncation rejects invalid or out-of-range values. |

## Suggested review order

1. Validate everyday source examples first: immutable and mutable data, functions, construction, error propagation, collections, and rendering an application state without hardware dependencies.
2. Resolve safety gaps in ownership containment, init ordering, cleanup effects and unused results.
3. Settle the remaining source-level syntax and type rules as needed by these scenarios: casts, patterns, callable types, generic lengths, imports, and primitive text/boolean behavior.
4. Review the resulting language contract before selecting runtime execution mechanisms. Actual compiler acceptance/rejection tests and resource measurements become implementation work after the design is approved.
## Executable syntax validation

The .NET 11 ANTLR parser and syntax-only AST builder now accept all example programs. Additional positive syntax fixtures cover scoped ownership, enums and aliases, nested and consuming matches, constructors and accessors, named parameters, trailing commas, typed literals, character literals, identity comparisons and stateless lambdas. Negative fixtures cover malformed syntax and deferred features such as multi-statement match arms and parenthesis-free lambdas. These tests are deliberately not proofs of ownership, initialization, effect guarantees or correct execution; those need semantic analysis and runtime tests.

## Basic V1 grammar baseline (2026-12-27)

Accepted for the next project phase: the ANTLR grammar and syntax-only AST, 16 source examples, exact negative diagnostic fixtures, terminal inspection, Mermaid diagrams, and token-preserving formatting. All 215 Release tests pass; the Windows x64 Native AOT CLI lowers all 16 examples. This closes the initial grammar review, not the semantic compiler. Reopen syntax only for concrete missing requirements or defects. Deferred language features remain deferred. Runtime and lifecycle decisions (including event scheduling and callback concurrency) have not been made in this review and resume separately.
