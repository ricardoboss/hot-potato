---
title: USB deployment protocol
description: Understand framing, activation, faults and performance.
---

The CLI and runtime exchange binary frames over USB UART at 115200 baud. Each frame has a 17-byte header: `HPD1`, message kind, little-endian payload length, IEEE CRC-32 and correlation ID. Payloads are limited to 32 KiB.

| Command | Payload |
| --- | --- |
| Upload | Complete HPBC image |
| Invoke | UTF-8 function name and NUL-separated decimal scalar arguments |
| Ping | No payload |
| Patch | Binary delta |

The shared host session queues requests and assigns correlation IDs. Responses go only to the requesting command. A successful upload or patch emits one ApplicationChanged message carrying the active image fingerprint; other active watchers receive the notification. Runtime faults unrelated to a request are broadcast live. RuntimeStarted announces a reboot and invalidates an established host session; the next upload negotiates again and sends the full image. If USB is removed, the host reports DeviceDisconnected and active watch commands exit. Incomplete or bad-checksum frames do not activate. The image is volatile, and a reset clears it.

The transport is intended for a trusted development host. CRC detects accidental errors, not malicious traffic, and the loader does not prove arbitrary untrusted bytecode safe.

## Measure the development loop

A physical ESP32 run demonstrated 240 ms for compilation and upload of a 260-byte Fibonacci image and 53 ms for invocation, including native CLI startup. A second program replaced it without flashing. Invalid images, corrupted CRC and interrupted transfers were rejected.

## Next steps

Debug transfers use a binary patch when it is smaller than the full image. The device reconstructs and validates the complete replacement before activation. Planned: offline target manifests, incremental compilation, flash persistence and component reload. Autonomous application crash and output notifications follow with the component lifecycle and event scheduler. Wi-Fi can reuse the logical protocol. The full wire contract is in `docs/deployment-protocol.md`.
