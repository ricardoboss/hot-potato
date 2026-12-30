---
title: 3. Build the clock display
description: Combine time, asynchronous drawing and minute-based refresh.
---

## Only draw visible changes

A one-second timer checks the UTC clock. Convert the timestamp with the configured offset and draw hours and minutes, plus the NTP hostname. If time is unavailable, draw a waiting message.

Compare the displayed minute, configured offset and NTP configuration revision against the previous frame. Skip the drawing if none changed, or if a presentation is still pending. This saves panel updates and avoids overlapping jobs. A failed presentation clears the displayed flag so the next tick can try again.

## Complete application

Save as `ClockDisplay.hp`:

{{device-example:ClockDisplay.hp}}

## Try it

```sh
hotpotato upload ClockDisplay.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke ClockDisplay.Completed
hotpotato invoke ClockDisplay.Errors
```

The time appears after synchronization and changes at the next minute. E-paper completion may occur after the exact minute boundary because the physical refresh takes time. Change the configured server or offset and verify the label updates automatically.

You can extend this app with a [periodic HTTP fetch](/tutorials/http/periodic/). Keep the latest successfully parsed data, update countdowns locally, and request a new presentation only when visible content changes.
