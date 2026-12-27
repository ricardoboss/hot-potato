---
title: Function effects
description: Understand Pure, ReadOnly, NoAlloc and NonBlocking contracts.
---

The language uses independent effect guarantees to express what functions may do. Combine them in one attribute list, rather than inventing a modifier for every behavior.

| Attribute | Intended contract |
| --- | --- |
| `ReadOnly` | Does not mutate the receiver or its owned contents. |
| `Pure` | Does not mutate observable state, perform I/O or read changing external state. |
| `NoAlloc` | Does not allocate on the heap, including indirectly. |
| `NonBlocking` | Does not wait or call a blocking operation, including indirectly. |

```hotpotato-run Twice 21 | 42
[Pure, NoAlloc]
public u32 Twice(u32 value) {
    return value * 2;
}
```

Purity does not guarantee termination or freedom from arithmetic faults. A pure function may allocate a newly owned value unless it is also NoAlloc. NonBlocking does not promise constant execution time.

Contracts are intended to be inferred where possible and checked transitively through calls, including native calls. These guarantees are compiler facts; the executable VM does not store a tag for each guarantee. Separately compiled libraries will need interface metadata. Full effect and ownership enforcement is not implemented yet; use the attributes to document intent, not as evidence the current compiler proves every guarantee.

For event handler constraints and jobs, see [runtime architecture](/architecture/runtime/).
