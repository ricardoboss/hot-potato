---
title: 2. Convert to local time
description: Apply a persistent device offset and inspect the local hour.
---

## UTC and an explicit offset

Hot Potato `DateTime` represents UTC. `DateTimeOffset` represents calendar fields plus an offset, in minutes. The device does not keep a timezone database or automatically switch between summer and winter offsets.

Set your local offset explicitly, for example:

```sh
hotpotato device time offset +01:00
hotpotato device time status
```

The setting persists across a device restart. It never changes UTC timestamps or scheduled UTC job deadlines.

The `LocalHour` function from the previous lesson uses `FromUnixMillisecondsWithOffset` to convert a UTC instant into calendar fields. Try querying different explicit offset values:

```sh
hotpotato invoke LocalHour 0
hotpotato invoke LocalHour 60
hotpotato invoke LocalHour -60
```

The three values differ by an hour, except when the hour wraps across midnight. A value of 100 indicates the example could not obtain a valid date (it is not a valid hour). Use `LocalOffsetMinutes()` when the display should follow the configured device offset.

Next: [build the clock display](/tutorials/clock/display/).
