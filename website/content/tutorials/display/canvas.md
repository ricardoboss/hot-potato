---
title: 1. Create a canvas
description: Allocate the monochrome framebuffer before drawing.
---

## Understand the canvas

The display has 250 by 122 pixels. Each pixel is black or white, so it needs one **bit**, not one byte. The panel stores 250 columns padded to 16 bytes each: 4,000 bytes in total.

A `Canvas` owns that memory. Creating one allocates a white image in application RAM; it does not refresh the display.

## Allocate and release

Save this as `CanvasDemo.hp`. `Create()` can fail if memory is exhausted. The `match` separates success from failure. On success, the owned canvas moves into `Inspect`, which releases it when we are finished.

```hotpotato-device lilygo-t5-v2-4-q299-a
import Core.Components;
import Device.Display;
import Device.Display.Canvas;

class Application : StatelessComponent {}

[EntryPoint, NonBlocking]
public ComponentDescription Start() {
    return new Application();
}

[NonBlocking]
public bool Allocate() {
    return match move Create() {
        Ok(canvas) => Inspect(move canvas),
        Error(_) => false,
    };
}

[NonBlocking]
bool Inspect(move Canvas canvas) {
    _ = move canvas;
    return true;
}
```

## Try it

```sh
hotpotato upload CanvasDemo.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke Allocate
```

Expected: `true`. Nothing changes on the panel yet. The entry point is a minimal stateless component; the invoked function returns a simple success flag so you can inspect it from the CLI.

Next: [draw shapes and text](/tutorials/display/draw/).
