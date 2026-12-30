---
title: Draw on the e-paper display
description: Allocate a canvas, draw through mutable borrows, refresh asynchronously and use the returned frame.
---

The LILYGO T5 target exposes a 250 × 122 monochrome landscape display. A canvas is an application-owned 4,000-byte framebuffer. Drawing functions are linked into the app; only the panel transport and native byte operations live in the resident runtime.

## Draw and present

Create a canvas, draw or clear it synchronously, then move it into a `PresentRequest`. Schedule `Present` on the native worker and handle `PresentResult.Outcome`. The completion also returns the exact owned canvas, so you can draw into it again without allocating another frame.

{{device-example:Display.hp}}

```sh
hotpotato upload examples/device/Display.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke DisplayDemo.Completed
hotpotato invoke DisplayDemo.LastRefreshMs
```

Press the board's user button to switch between outline, checkerboard and moving-square patterns. The app polls the button on a 50 ms timer and tracks confirmed input without blocking.

## Choose a refresh mode

- `RefreshMode.Auto` skips identical frames, uses partial refresh for small changes and falls back to full when needed.
- `RefreshMode.Full` explicitly requests a full refresh. Try `hotpotato invoke DisplayDemo.ForceFull`.
- `PresentResult.Frame` is returned on success and recoverable errors. Check the outcome, then reuse or explicitly discard the frame.

A physical refresh takes time. Maintain one pending presentation and only schedule the next frame when the worker returns the previous one. See the [clock example](/tutorials/clock/) for updating only when the displayed minute changes.
