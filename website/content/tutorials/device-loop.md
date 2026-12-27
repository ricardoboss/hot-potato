---
title: Replace a program over USB
description: Measure the edit-upload-invoke loop without reflashing the ESP32.
---

Before starting, [install the device runtime](/getting-started/device/). Close serial monitors and use your actual serial port in the commands.

## Upload and invoke

```sh
hotpotato upload examples/basics/Fibonacci.hp --port COM3
hotpotato invoke Fibonacci 10 --port COM3
```

The result is 55. Now create a file `Answer.hp`:

```hotpotato-run Answer | 42
public u32 Answer() {
    return 42;
}
```

```sh
hotpotato upload Answer.hp --port COM3
hotpotato invoke Answer --port COM3
```

The result is 42. The previous application no longer exists on the device. No firmware files were transferred, and the resident VM has not been reflashed.

## Make a small change

Change 42 to 43 and repeat the two commands. To separate compile from transfer, use `hotpotato compile Answer.hp` and then `hotpotato upload Answer.hpbc --port COM3`.

## Automatically upload on save

```sh
hotpotato watch Answer.hp --port COM3 --invoke Answer
```

Leave this command running while editing Answer.hp. Save a change from 42 to 43 and the board returns 43 automatically. No firmware is flashed. A syntax error reports the compiler diagnostic without uploading anything. Correct the source and save again to resume. Press Ctrl+C when finished.

## Watch what happens on failure

Introduce a syntax error into `Answer.hp` and try to upload it. The compiler reports a diagnostic and sends no application. Invoke `Answer` again; the previous result is still available. A corrupted or incomplete USB transfer is also rejected before activation.

A measured Windows x64 Native AOT run compiled and uploaded the 260-byte Fibonacci image in 240 ms and invoked it in 53 ms. Device, host and program size will affect your measurements.

:::note
Differential uploads and component-level state preservation are planned. Watch mode currently replaces the complete application image after a successful compilation.
:::
