---
title: 3. Wait once and rearm
description: Use a one-shot timer to schedule the next delay after a callback.
---

## A one-shot timer

`StartOnce(100)` arms a single tick 100 milliseconds in the future. Unlike `StartPeriodic`, it will not automatically repeat. The callback has access to the same timer through `tick.Timer`, so it can schedule the next delay after its own work is complete.

Save as `DelayTimer.hp`:

{{device-example:DelayTimer.hp}}

## Try it

```sh
hotpotato upload DelayTimer.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke DelayCounter.Ticks
```

The callback rearms the timer and increments the counter only if that succeeds. Remove the rearm call (and increment the counter directly) to observe a single tick. Both repeating and one-shot timers are canceled when the component is disposed.

Use a periodic timer for fixed cadence, a one-shot timer for a delay after a callback or job. Next: [events](/tutorials/events/) or [jobs](/tutorials/jobs/).
