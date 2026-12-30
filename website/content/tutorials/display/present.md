---
title: 3. Show your first frame
description: Move a canvas into a worker job and check whether it reached the panel.
---

## Why a job?

A physical e-paper refresh takes time. We must not block the component dispatcher while the panel updates. `Job.Schedule` gives the frame to the native worker; the completion callback runs when the worker is done. If you have not used jobs yet, read [submit a native job](/tutorials/jobs/submit/) first.

## Send the canvas

A `PresentRequest` holds the frame and refresh mode. `move canvas` transfers ownership into the request. Scheduling can fail immediately, so the rejected request is explicitly released. The `pending` flag prevents two overlapping presentations.

`Complete` handles the actual refresh outcome and releases the returned frame. `Displayed` reports whether a refresh succeeded, rather than merely whether it was queued.

Save as `FirstFrame.hp`:

```hotpotato-device lilygo-t5-v2-4-q299-a
import Core.Components;
import Core.Jobs;
import Device.Display;
import Device.Display.Canvas;
import Device.Display.Epaper;

public class DisplayDemo : StatefulComponent<DisplayState> {}

class DisplayState : ComponentState<DisplayDemo, void> {
    bool pending = false;
    bool displayed = false;

    [NonBlocking]
    public bool Draw() {
        if (pending) { return false; }
        return match move Create() {
            Ok(canvas) => Submit(move canvas),
            Error(_) => false,
        };
    }

    [NonBlocking]
    bool Submit(move Canvas canvas) {
        FillRectangle(borrow mutable canvas, 10, 10, 40, 25, PixelColor.Black);
        var request = new PresentRequest {
            Frame = move canvas,
            Mode = RefreshMode.Auto,
        };
        pending = match Job.Schedule(Present, move request, completion: Complete) {
            Ok => true,
            Error(rejected) => Reject(move rejected),
        };
        return pending;
    }

    [NonBlocking]
    bool Reject(move Rejected<PresentRequest, JobError> rejected) {
        _ = move rejected;
        return false;
    }

    [NonBlocking]
    void Complete(move PresentResult result) {
        displayed = match result.Outcome {
            Ok(_) => true,
            Error(_) => false,
        };
        _ = move result.Frame;
        pending = false;
    }

    [NonBlocking]
    public bool Displayed() { return displayed; }
}

[EntryPoint, NonBlocking]
public ComponentDescription Start() {
    return new DisplayDemo();
}
```

## Try it

```sh
hotpotato upload FirstFrame.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke DisplayDemo.Draw
hotpotato invoke DisplayDemo.Displayed
```

`Draw` returns `true` when the job is admitted. After the panel has refreshed, `Displayed` returns `true` and you can see a black rectangle in the upper-left. If the second command runs too soon, repeat it after a second.

Experiment: move the rectangle to `(100, 50)`, upload again and invoke `Draw`.

Next: [refresh again](/tutorials/display/refresh/).
