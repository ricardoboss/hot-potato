---
title: Function effects
description: Compiler-inferred guarantees and explicit effect contracts.
---

The compiler infers effects through function calls. Hover over a function in the editor to see its proven guarantees and whether it may block. Nonblocking is the default and is not shown. Select an effect in the hover to open its documentation. An inferred `[MayBlock]` hint identifies functions that may wait for an operation.

| Effect | Contract |
| --- | --- |
| [Pure](/language/effects/pure/) | No observable state mutation, I/O or changing external inputs. |
| [ReadOnly](/language/effects/read-only/) | Does not modify observable state or borrowed values. |
| [NoAlloc](/language/effects/no-alloc/) | Does not allocate heap storage. |
| [MayBlock](/language/effects/may-block/) | May wait for an operation; cannot execute in a nonblocking context. |

The editor marks redundant annotations on ordinary implemented functions and offers removal for a single occurrence, file, directory or project. API boundary contracts remain explicit. Inferred guarantees remain visible in the hover after removal.

Explicit guarantees such as `[Pure, NoAlloc]` are checked by the compiler. Native bindings use trusted contracts. Guarantees do not establish termination, constant execution time or freedom from arithmetic faults.
