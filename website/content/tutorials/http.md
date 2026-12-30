---
title: Fetch data over HTTP
description: Configure device Wi-Fi and send bounded GET or general HTTP requests from an autonomous app.
---

Use the LILYGO T5 ESP32 target and an HTTP server reachable from its Wi-Fi network. Credentials belong to the device, not the application image:

```sh
hotpotato device wifi configure --wait
hotpotato device wifi status
```

## Periodic GET

Change the URL in this example to your own LAN server address. The component starts a timer, checks connectivity, submits an owned request and waits for completion before admitting another.

{{device-example:HttpGet.hp}}

```sh
hotpotato upload examples/device/HttpGet.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke HttpMonitor.Status
hotpotato invoke HttpMonitor.Bytes
hotpotato invoke HttpMonitor.Failures
```

For a healthy endpoint that returns HTTP 200, the status becomes 200 and the byte count becomes the response-body size. Stop the server to exercise the typed failure path; restart it to observe recovery.

## Headers, methods and request bodies

For POST, PUT, PATCH, DELETE, HEAD, OPTIONS or other supported methods, build a `HttpRequest` with typed headers and an optional owned byte body, then schedule `Send`.

{{device-example:HttpPost.hp}}

Change the example's endpoint to a test server that accepts POST, then upload and inspect:

```sh
hotpotato upload examples/device/HttpPost.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke HttpPostMonitor.Status
hotpotato invoke HttpPostMonitor.Bytes
hotpotato invoke HttpPostMonitor.Headers
```

Keep response byte budgets as small as your protocol allows; timeouts are 1–60 seconds. Response status codes are not transport failures. The device supports plain buffered HTTP/1.1, with no automatic redirects, protocol upgrades, CONNECT tunnels or TLS. Do not send secrets over untrusted networks.

See the [SDK reference](/reference/sdk/) for `Device.Http`, `Device.Http.HttpClient` and `Device.Http.HttpHeaders`.
