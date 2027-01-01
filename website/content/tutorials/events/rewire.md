---
title: 3. Change a connection
description: Rebuild the parent and preserve the child state.
---

## Update the description, not the live instance

Introduce an `alarmMode` field in the parent state. When it changes, call `RequestRebuild()` to reevaluate `DescribeChildren`. The new child description keeps the same configuration and identity but connects to a different handler. The runtime changes the connection, not the child's timer or counter.

This complete example combines that with the independently ranked receipt counter. Save as `Events.hp`:

{{device-example:Events.hp}}

## Try it

```sh
hotpotato upload Events.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke SensorState.Count
hotpotato invoke ApplicationState.Latest
hotpotato invoke ApplicationState.EnableAlarm
hotpotato invoke ApplicationState.Latest
hotpotato invoke SensorState.Count
```

The latest reading acquires an offset of 1000, and the sensor count keeps increasing. You can change which callback runs without resetting the child.
