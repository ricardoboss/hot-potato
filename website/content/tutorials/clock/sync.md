---
title: 1. Synchronize the clock
description: Configure a time server and inspect UTC availability.
---

## Configure time

The device retains time using its hardware clock when available and synchronizes using NTP when Wi-Fi is available. If neither source has a valid clock yet, an attempt to read time returns an error.

```sh
hotpotato device wifi configure --wait
hotpotato device time configure pool.ntp.org
hotpotato device time status
```

The status reports time synchronization. UTC is an absolute instant and does not depend on a local offset.

## Read time from an application

Save as `Time.hp`:

{{device-example:Time.hp}}

```sh
hotpotato upload Time.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke HasTime
hotpotato invoke UtcMilliseconds
```

When time is available, `HasTime` returns `true` and UTC milliseconds returns a timestamp. If it is unavailable, the timestamp wrapper returns zero. The SDK itself reports availability as a typed result.

Next: [convert to local time](/tutorials/clock/offset/).
