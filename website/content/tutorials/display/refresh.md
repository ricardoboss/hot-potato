---
title: 4. Refresh again
description: Learn the difference between automatic, partial and full refreshes.
---

## Refresh modes

In the previous lesson `RefreshMode.Auto` lets the driver skip an identical frame, perform a partial refresh for small changes, or fall back to a full refresh. `RefreshMode.Full` explicitly requests a full refresh.

Try calling `DisplayDemo.Draw` twice after the first frame completes. The unchanged image should not need a visible refresh. Now change the rectangle's position: the automatic mode updates the changed region when possible.

Change the request to use full refresh:

```hotpotato
var request = new PresentRequest {
    Frame = move canvas,
    Mode = RefreshMode.Full,
};
```

Upload again and call `Draw`. A full refresh can visibly flash the panel. Use it when you specifically need a clean refresh, not on every minor update.

## Reuse the frame

The completion handler receives the same owned canvas in `result.Frame`, even if the operation returns a recoverable error. Instead of allocating a new canvas for a queued drawing, move that canvas into another `Submit` call. Make sure the next draw clears or updates the pixels it needs.

```hotpotato
if (queued) {
    pending = Submit(move result.Frame);
} else {
    _ = move result.Frame;
}
```

This fragment is the reuse branch from the complete app in the next lesson. Only one job may own a frame at a time. If admission fails, the rejected request contains the original ownership.

Next: [build the button-driven display](/tutorials/display/button/).
