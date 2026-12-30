---
title: 4. Send owned data
description: Understand ranked borrowing and final consumption of owned event payloads.
---

## Why ownership matters

For a list or another owned value, copying the entire payload to every handler would be expensive. Instead, the runtime delivers the same allocation to the ranked borrowing handlers. A mutable borrower can change it; later read-only borrowers see that change. At most one consuming handler may receive ownership, and it runs after all borrowers regardless of rank.

Save this example as `OwnedEvents.hp`. The child emits a moved list. A mutable borrower appends a marker, a read-only borrower observes both entries, and the consuming handler releases the list.

{{device-example:OwnedEvents.hp}}

## Try it

```sh
hotpotato upload OwnedEvents.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke Application.Latest
hotpotato invoke Application.Length
hotpotato invoke Application.Sum
```

The length is 2 and the sum is the sensor reading plus 1000. If queue admission fails, the rejected emission returns the original owned list. See the [ownership guide](/language/ownership/) for borrowing and move semantics.

Next: [schedule native work](/tutorials/jobs/).
