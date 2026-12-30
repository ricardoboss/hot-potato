---
title: 5. Build a button-driven display
description: Combine button input, a timer, drawing and asynchronous presentation.
---

## Add input one step at a time

The display is already drawing when requested. To make it interactive, add a 50 ms periodic [timer](/tutorials/timers/) that calls `IsPressed()` from `Device.Display.Button`. Track the last raw value and only accept a changed value after two stable samples. This is called debouncing; it avoids advancing twice during a single physical press.

When a press is confirmed, increment the pattern index and set `queued`. The timer only submits work if `queued` is true and `pending` is false. If a button press happens during a refresh, leave `queued` set. `Complete` can then reuse the returned canvas for the next drawing.

## Complete application

This version adds a border and text, a checkerboard, and two positions of a moving square. Save the code as `Display.hp` (also available in `examples/device/Display.hp`).

{{device-example:Display.hp}}

## Try it

```sh
hotpotato upload Display.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke DisplayDemo.Completed
hotpotato invoke DisplayDemo.LastRefreshMs
```

Press the button after the first image appears. Each confirmed press advances the pattern. Small changes should use automatic partial refresh when the panel supports it. You can also invoke `DisplayDemo.ForceFull` to request a full refresh.

You now have a complete interactive display app. Next, [build a clock](/tutorials/clock/) that uses real time instead of button presses.
