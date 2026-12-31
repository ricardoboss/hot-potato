---
title: 2. Draw shapes and text
description: Draw a rectangle and label into an owned canvas.
---

## Coordinates

The origin `(0, 0)` is the top-left in landscape orientation. X increases to the right, Y increases down. `FillRectangle` takes x, y, width and height in that order. `PixelColor.Black` and `PixelColor.White` select the two colors.

## Borrow the canvas

Drawing modifies the original buffer. The drawing functions declare a mutable borrow of the canvas, temporarily granting write access without transferring ownership. After the call, the function still owns the canvas. A text string is borrowed read-only; the integer scale enlarges its bitmap font.

Save the following as `DrawingDemo.hp`:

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
public bool Draw() {
    return match move Create() {
        Ok(canvas) => Paint(move canvas),
        Error(_) => false,
    };
}

[NonBlocking]
bool Paint(move Canvas canvas) {
    Clear(canvas, PixelColor.White);
    FillRectangle(canvas, 10, 10, 40, 25, PixelColor.Black);
    var label = "Hello";
    _ = DrawText(canvas, 60, 10, label, 2, PixelColor.Black);
    _ = move canvas;
    return true;
}
```

## Try it

```sh
hotpotato upload DrawingDemo.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke Draw
```

Expected: `true`. A black rectangle and the word Hello are now drawn in memory, then the frame is released. The display has not changed because drawing and refreshing are deliberately separate operations.

Try changing the rectangle coordinates and text scale. The next lesson keeps the frame long enough to show it on the panel.

Next: [show your first frame](/tutorials/display/present/).
