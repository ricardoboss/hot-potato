---
title: 3. Fetch periodically
description: Run a single bounded fetch at a time from a timer.
---

## Add a timer

The preceding example fetches only when you call `Submit`. Add a periodic five-second timer in `Initialize`, with a callback that calls `Job.Schedule`. Before scheduling, check that Wi-Fi is connected and that no previous request is pending.

The completion handler clears `pending` so the next tick can fetch. If the job is rejected, record a failure and leave `pending` false. This prevents a slow network from continually allocating and queueing requests.

Save as `HttpGet.hp` and set your LAN URL:

{{device-example:HttpGet.hp}}

## Try it

```sh
hotpotato upload HttpGet.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke HttpMonitor.Status
hotpotato invoke HttpMonitor.Bytes
hotpotato invoke HttpMonitor.Failures
```

Wait a few seconds between checks. Stop the server and verify that failures increase; restart it and observe recovery without restarting the app.

Next: [send headers and a body](/tutorials/http/post/).
