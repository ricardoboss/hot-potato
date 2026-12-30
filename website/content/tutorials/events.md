---
title: Connect components with events
description: Declare a typed event, connect ranked handlers and update wiring without resetting child state.
---

The child describes a passive event field using `event`. The parent's `DescribeChildren` method supplies connections without managing live child objects.

## Connect and emit

The example produces readings on a timer. The parent attaches two handlers with separate ranks, and the source chooses coalescing. A nonblocking parent callback can request a rebuild to change the connection description.

{{device-example:Events.hp}}

```sh
hotpotato upload examples/device/Events.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke Sensor.Count
hotpotato invoke Application.Latest
hotpotato invoke Application.Received
hotpotato invoke Application.EnableAlarm
hotpotato invoke Application.Latest
```

The latest reading acquires an alarm offset of 1,000. The sensor counter continues; the child has the same configuration and identity and only its connections changed.

## Delivery and ownership

- Check the result of `Emit` when loss matters: a full queue rejects admission rather than silently dropping data. The example deliberately discards the result from a coalescing source.
- Copyable payloads pass by value. For an owned payload, borrow or mutably borrow it in ranked order, with at most one consuming handler after all borrowers.
- Coalescing is declared by the event source; subscribers choose their own ranks. For payload-free notifications use `event void`.

See the [SDK reference](/reference/sdk/) for `Event<T>`, `Rejected<T,E>` and the component base classes.
