---
title: 3. Schedule for a UTC date
description: Schedule a job using absolute UTC milliseconds or DateTime.
---

## Add a deadline

The optional `at:` argument takes an absolute UTC deadline. It can be UTC milliseconds, UTC `DateTime`, or `DateTimeOffset`. Accepted scheduled work waits until time becomes valid. If the deadline has already passed when UTC becomes valid, it runs once.

Save as `ScheduledJob.hp`:

{{device-example:ScheduledJob.hp}}

## Try it

```sh
hotpotato upload ScheduledJob.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke ScheduledState.SubmitUtc 0
hotpotato invoke ScheduledState.Completed
```

A deadline of zero is overdue when UTC is valid, so the completion count should advance once. If UTC is not valid, configure time using the [clock tutorial](/tutorials/clock/).

The `SubmitDate` method constructs a `DateTime` from calendar fields. Hot Potato `DateTime` always represents UTC. For local calendar fields, use `DateTimeOffset` with an explicit offset.

For a display-focused example, see the [e-paper tutorial](/tutorials/display/).
