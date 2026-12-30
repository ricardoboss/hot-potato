---
title: 4. Send headers and a body
description: Use a general HTTP request with an owned body and typed headers.
---

## Choose a method

GET uses a convenient specialized request. For POST, PUT, PATCH, DELETE, HEAD, OPTIONS and other supported methods, build `HttpRequest` and schedule `Send` instead.

The headers collection holds validated header names and values. The request can own a byte body, such as a short JSON document, and moves that allocation to the worker. Use an endpoint that accepts POST (the static Python server from lesson 1 does not).

Save as `HttpPost.hp`, change the URL and upload:

{{device-example:HttpPost.hp}}

## Try it

```sh
hotpotato upload HttpPost.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke HttpPostMonitor.Status
hotpotato invoke HttpPostMonitor.Bytes
hotpotato invoke HttpPostMonitor.Headers
```

Inspect the response on your server and device. Keep response byte budgets as small as the protocol allows; timeouts are 1–60 seconds. The client does not automatically follow redirects, establish tunnels or upgrade protocols. TLS is not implemented on this target yet.

See the [SDK reference](/reference/sdk/) for the full methods and types.
