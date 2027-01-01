---
title: USB deployment protocol
description: Understand framing, activation, faults and performance.
---

The CLI and runtime exchange binary frames over USB UART at 115200 baud. Each frame has a 17-byte header: `HPD2`, message kind, little-endian payload length, IEEE CRC-32 and correlation ID. Payloads are limited to 32 KiB. The host sends up to 2 KiB at a time and waits for receive credit between windows, allowing long callbacks to run without overflowing the 4 KiB UART buffer. Update CLI and firmware together.

| Command | Payload |
| --- | --- |
| Upload | Complete HPBC image |
| Invoke | UTF-8 function name and NUL-separated decimal scalar arguments |
| Ping | No payload |
| Patch | Binary delta |
| Install | Complete image, staged and committed in flash |
| Persistent status | No payload |

The shared host session queues requests and assigns correlation IDs. Responses go only to the requesting command. A successful upload, patch or explicit restart emits one ApplicationChanged message carrying the active image fingerprint; other active watchers receive the notification. Runtime faults unrelated to a request are broadcast live. RuntimeStarted announces a reboot and invalidates an established host session; the next upload negotiates again and sends the full image. Optional boot fields identify the last hardware reset cause and configured main-task stack budget in both RuntimeStarted and Ping. A traced host session captures bounded raw UART panic output if the chip reports it. If USB is removed, the host reports DeviceDisconnected and active watch commands exit. Incomplete or bad-checksum frames do not activate. RAM uploads are volatile. If a running native job holds owned allocations, replacement waits for completion and the host retries the activation with a bounded timeout. A committed installed image starts automatically on boot; temporary RAM uploads never replace the installed image. On physical ESP32 hardware, a 13,387-byte installed Release clock automatically resumed after a complete power cycle and synchronized with NTP.

The transport is intended for a trusted development host. CRC detects accidental errors, not malicious traffic, and the loader does not prove arbitrary untrusted bytecode safe.

## Measure the development loop

A physical ESP32 run demonstrated 240 ms for compilation and upload of a 260-byte Fibonacci image and 53 ms for invocation, including native CLI startup. A second program replaced it without flashing. Invalid images, corrupted CRC and interrupted transfers were rejected.

## Next steps

Debug transfers use a binary patch when it is smaller than the full image. The device reconstructs and validates the complete replacement before activation. Project builds and watch reuse the host-side incremental compiler cache. Component reload and autonomous crash notifications are implemented; offline target manifests are bundled. Persistent installation uses the reserved app partition and two independently erasable slots for one logical app; interrupted writes preserve the previous committed image. Wi-Fi can reuse the logical protocol. The full wire contract is in `docs/deployment-protocol.md`.

## Measured development latency

On a classic ESP32 using alpha.14 over USB serial (115200 baud), a 32,705-byte application uploaded in 2.92 seconds. Changing one literal sent an 81-byte patch and took 81 ms. Changing a literal across 187 functions sent a 1,942-byte patch in 257 ms.

The alpha.15 stack-verification regression check also accepted the 32,705-byte image in under three seconds. Alpha.16 with a real application entry point transferred 32,646 bytes in 2.97 seconds, or an 81-byte patch in 135 ms. Alpha.17, with a retained verified program and safe UART driver, transferred the same image in 3.03 seconds or an 81-byte patch in 196 ms. The current maximum image size is 32 KiB. At the measured transfer rate, a full compile-and-upload would reach ten seconds near 109 KiB if the runtime supported images that large. That threshold is an extrapolation, not a measured device result. Measurements exclude the watch debounce and optional invocation.

The source-file IR cache improved median compile-and-upload latency for an 81-byte patch on a 32,737-byte application from 242 ms to 178 ms; the serial transfer itself stayed at about 158 ms. The full-image transfer remained about three seconds.
