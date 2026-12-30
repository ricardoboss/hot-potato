---
title: Fetch data over HTTP
description: Build a bounded HTTP client for a LAN endpoint.
---

You need a prepared device and [jobs](/tutorials/jobs/submit/) as background. This target currently supports plain buffered HTTP/1.1; do not send secrets over untrusted networks.

## Lessons

1. [Connect to Wi-Fi](/tutorials/http/wifi/): Configure the device and prepare a local endpoint.
2. [Send a single GET](/tutorials/http/get/): Observe HTTP status and the body length.
3. [Fetch periodically](/tutorials/http/periodic/): Add a timer, connection check and a pending flag.
4. [Send headers and a body](/tutorials/http/post/): Build general requests with typed headers.
