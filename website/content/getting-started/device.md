---
title: Prepare an embedded device
description: Install the resident runtime once, then upload Hot Potato applications over USB.
---

An embedded device is optional. You can learn and test Hot Potato on your computer or in the browser first.

The device runtime is separate from application bytecode. Install the runtime once for your target board, then use the same CLI to compile and upload applications without reflashing the firmware on each change.

## Connect a supported device

Connect the board using a USB data cable. The SDK provides target definitions and the corresponding resident runtime images. The first supported target is the classic ESP32 (Xtensa).

:::caution
Installing the resident runtime replaces the existing device firmware. Back up anything you need first and verify the device and serial port before proceeding.
:::

## Install the runtime

The planned device setup workflow selects the correct runtime image and installs it using the toolchain supplied with Hot Potato. You do not need to build the firmware or install the ESP Rust development toolchain.

:::note
Automated device setup is planned. The manual [firmware build and installation instructions](/reference/build-from-source/#esp32-firmware) are available for early hardware testing.
:::

## Upload an application

Create a file named Answer.hp using this example:

```hotpotato-run Answer | 42
public u32 Answer() {
    return 42;
}
```

With the resident runtime running and any other serial monitor closed:

```sh
hotpotato upload Answer.hp --port COM3
hotpotato invoke Answer --port COM3
```

The result is 42. Replace COM3 with your device's serial port. Edit the source and upload again; the firmware does not need to change.

The current USB implementation loads the application into RAM. Resetting the device clears that image. The planned toolchain also supports persistent flash deployment and automatic uploads on save.

Continue with [replace a running application](/tutorials/device-loop/).
