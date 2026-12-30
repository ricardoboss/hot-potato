---
title: Build a synchronized e-paper clock
description: Combine RTC/NTP, UTC calendar conversion, timer events and display jobs.
---

Configure the device with Wi-Fi and an NTP server. The device uses its clock when valid and synchronizes using NTP when available.

```sh
hotpotato device wifi configure --wait
hotpotato device time configure pool.ntp.org
hotpotato device time offset +01:00
hotpotato device time status
```

The offset is explicit and persistent. UTC timestamps and absolute job deadlines never depend on that offset; the SDK does not embed a timezone database.

## Render only when something changes

This app polls once per second, converts the current UTC instant to local calendar fields, draws the hour and minute, shows the configured server name and local offset, and skips rendering while the display is unchanged or a refresh is pending.

{{device-example:ClockDisplay.hp}}

```sh
hotpotato upload examples/device/ClockDisplay.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke ClockDisplay.Completed
hotpotato invoke ClockDisplay.Errors
```

Expect the clock to appear after synchronization, then change on the next minute. E-paper completion may occur after the minute boundary because the hardware requires time to refresh. Configure another server or offset and verify the label updates automatically.

## Extend the app

Use the [HTTP tutorial](/tutorials/http/) for a second timer that retrieves data from your LAN server. Store the latest successfully parsed data, use the local UTC clock to update countdowns between fetches, and request a new presentation only when visible contents change. Handle network and display errors as recoverable failures, not tight retry loops.
