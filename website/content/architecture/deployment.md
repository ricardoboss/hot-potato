---
title: USB deployment protocol
description: Understand framing, activation, faults and performance.
---

The CLI and runtime exchange binary frames over USB UART at 115200 baud. Each frame has a 13-byte header: `HPD1`, command or response byte, little-endian payload length and IEEE CRC-32. Payloads are limited to 32 KiB.

| Command | Payload |
| --- | --- |
| Upload | Complete HPBC image |
| Invoke | UTF-8 function name and NUL-separated decimal scalar arguments |
| Ping | No payload |

The device sends a success or error response. It validates image structure before replacing the active buffer. Incomplete or bad-checksum frames do not activate. The image is volatile, and a reset clears it.

The transport is intended for a trusted development host. CRC detects accidental errors, not malicious traffic, and the loader does not prove arbitrary untrusted bytecode safe.

## Measure the development loop

A physical ESP32 run demonstrated 240 ms for compilation and upload of a 260-byte Fibonacci image and 53 ms for invocation, including native CLI startup. A second program replaced it without flashing. Invalid images, corrupted CRC and interrupted transfers were rejected. These are spot measurements, not guaranteed performance.

## Next steps

The design calls for offline target manifests, incremental host compilation, differential Debug uploads, watch-on-save, flash-backed application images and component reload boundaries. Wi-Fi can later reuse the framed protocol. The full wire contract is in `docs/deployment-protocol.md`.
