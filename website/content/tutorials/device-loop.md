---
title: Replace a program over USB
description: Measure the edit-upload-invoke loop without reflashing the ESP32.
---

Before starting, [install the device runtime](/getting-started/device/). Close serial monitors. The CLI selects the only recognized device automatically; use --port COM3 to override discovery.

## Upload and invoke

```sh
hotpotato upload examples/device/Fibonacci.hp
hotpotato invoke Fibonacci 10
```

The result is 55. Now create a file `Answer.hp`:

```hotpotato-run Answer | 42
import Core.Components;

[Stateless]
class Application {}

[EntryPoint, NonBlocking]
public ComponentDescription Start() {
    return new Component<Application>();
}

[NonBlocking]
public u32 Answer() {
    return 42;
}
```

```sh
hotpotato upload Answer.hp
hotpotato invoke Answer
```

Expected result: 42.

## Make a small change

Change 42 to 43 and repeat the two commands. To separate compile from transfer, use `hotpotato compile Answer.hp` and then `hotpotato upload Answer.hpbc`.

## Automatically upload on save

```sh
hotpotato watch Answer.hp --invoke Answer
```

Save a change from 42 to 43; the board returns 43. A syntax error leaves the previous application active. In another terminal, run `hotpotato invoke Answer` to call the active application without stopping watch. Press Ctrl+C to stop.

## Watch what happens on failure

Introduce a syntax error into `Answer.hp` and try to upload it. The compiler reports a diagnostic and sends no application. Invoke `Answer` again; the previous result is still available. A corrupted or incomplete USB transfer is also rejected before activation.

The device Fibonacci image is currently 340 bytes. See the repository benchmarks for measured compile and transfer latency.

:::note
Watch transfers a binary patch when it is smaller than the full image and validates a complete replacement before activation. Unchanged root component state is preserved in Debug.
:::
