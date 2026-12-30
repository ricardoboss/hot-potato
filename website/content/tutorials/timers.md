---
title: Run work on a timer
description: Create periodic and one-shot timers with ranked nonblocking callbacks.
---

Prerequisite: [a prepared device](/getting-started/device/). Timer delays and periods are milliseconds measured on the runtime's monotonic clock.

## Periodic ticks

Create the timer in a component's `Initialize` override. The component owns the resource. Subscribe while it is disarmed, then start it. The typed initializer propagates admission errors using `try`.

{{device-example:Timer.hp}}

Run the example and query its state twice, with a pause between calls:

```sh
hotpotato upload examples/device/Timer.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke Counter.Ticks
hotpotato invoke Counter.Ticks
```

The counter keeps advancing without a host command. `coalesce: true` retains the most recent pending tick when the scheduler falls behind. Equal-ranked subscribers run in registration order; lower numeric ranks run first.

## One-shot delays

A one-shot timer fires once. Its callback can rearm the same timer through `tick.Timer`; no additional timer or stored native handle is needed.

{{device-example:DelayTimer.hp}}

```sh
hotpotato upload examples/device/DelayTimer.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke DelayCounter.Ticks
```

A self-rearmed one-shot waits until the previous tick's callback before starting its next delay. Choose a periodic timer for fixed cadence, a one-shot for a delay after a job or callback. Both are canceled when their owning component is disposed.

Next: [connect events](/tutorials/events/) or [schedule native jobs](/tutorials/jobs/). See [Core.Timers](/reference/sdk/#coretimers) for the API.
