---
title: Prepare an embedded device
description: Install the resident runtime once, then upload Hot Potato applications over USB.
---

The device runtime is separate from application bytecode. Install the runtime once for your target board, then use the same CLI to compile and upload applications without reflashing the firmware on each change.

## Connect a supported device

Connect the board using a USB data cable. The SDK provides target definitions and the corresponding resident runtime images. The first supported target is the classic ESP32 (Xtensa).

:::caution
Installing the resident runtime replaces the existing device firmware. Back up anything you need first and verify the device and serial port before proceeding.
:::

## Network SDK status

The initial board SDK defines a bounded GET job using the existing native worker. The timer-driven `examples/device/HttpGet.hp` example compiles with:

```powershell
hotpotato compile examples/device/HttpGet.hp --target lilygo-t5-v2-4-q299-a
```

The request carries the URL, timeout in seconds (1–60), and maximum response bytes. The response carries the HTTP status and an owned byte list. HTTP error statuses are responses; transport, timeout, invalid requests, exhausted object budgets, and oversized responses return typed errors. The worker reserves the maximum body size before making a request, rejects oversized responses rather than truncating, and does not follow redirects automatically. The initial prerelease targets plain HTTP on a trusted local network; HTTPS is deferred. The runtime rejects HTTPS URLs. Responses support Content-Length, chunked framing, and connection-close framing; response headers are limited to 4 KiB and 32 fields, and the status line to 128 bytes. Network operations run on the existing native worker without a separate timeout thread. Native socket operations use the requested timeout and the worker checks elapsed time between calls; active calls are not preempted.

Provision Wi-Fi through the device CLI (WPA2-Personal):

~~~powershell
hotpotato device wifi configure --wait
hotpotato device wifi status
hotpotato device wifi forget
~~~

Configure prompts for the SSID and masks the password. Use --wait to wait up to 30 seconds for a connection; the credentials remain saved if the wait times out. Device-owned NVS retains the configuration across application updates and power loss; the resident runtime starts connecting on boot and retries independently of the app. Forget removes the saved record and stops Wi-Fi. The current development flash is unencrypted; forgetting a credential is not forensic flash erasure. Applications can query Device.Wifi.IsConnected without reading the credentials. ESP32 LAN GET, connection refusal, timeout, recovery and application replacement are hardware-verified. Clock synchronization and the general request API remain to be implemented.

To observe device diagnostics without compiling or uploading an application, run:

~~~powershell
hotpotato watch --device-only --trace-protocol
~~~

## Install the runtime

The Windows bundle includes the prebuilt classic ESP32 image and its flashing backend. Use hotpotato device list to discover connected USB serial candidates. Use device setup when installing or updating the resident runtime:

```powershell
hotpotato device list
hotpotato device setup
```

Setup prompts before replacing firmware.

:::note
One recognized USB serial candidate is selected automatically; multiple candidates prompt you to choose. Use --port COM3 to select a specific port, including an unrecognized adapter. [Firmware build and installation instructions](/reference/build-from-source/#esp32-firmware) (contributors).
:::

## Upload an application

Create a file named Answer.hp using this example:

```hotpotato-run Answer | 42
import Core.Components;

class Application : StatelessComponent {
    protected override List<ComponentDescription> DescribeChildren() { return []; }
}

[EntryPoint, NonBlocking]
public ComponentDescription Start() {
    return new Application();
}

[NonBlocking]
public u32 Answer() {
    return 42;
}
```

With the resident runtime running and any other serial monitor closed:

```sh
hotpotato upload Answer.hp
hotpotato invoke Answer
```

The result is 42. Edit the source and upload again; the firmware does not need to change.

The current USB implementation loads the application into RAM. Resetting the device clears that image. The planned toolchain also supports persistent flash deployment; automatic uploads on save are available with watch.

Continue with [replace a running application](/tutorials/device-loop/).
