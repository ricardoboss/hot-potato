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

The board SDK supports bounded buffered HTTP/1.1 requests using the existing native worker. Both timer-driven examples compile with:

```powershell
hotpotato compile examples/device/HttpGet.hp --target lilygo-t5-v2-4-q299-a
hotpotato compile examples/device/HttpPost.hp --target lilygo-t5-v2-4-q299-a
```

`Get` keeps its compact request and response types. For a general request, import `Device.Http`, `Device.Http.HttpClient` and `Device.Http.HttpHeaders`, then build an owned `HttpRequest` with `HttpMethod`, URL, `HttpHeaders`, optional binary `HttpBody`, timeout in seconds (1-60), and separate response-header and body budgets. Schedule `Send` as a native job. The completion returns `Result<HttpResponseMessage, HttpError>`, containing the HTTP status, typed headers and owned byte list.

`HttpMethod` supports GET, HEAD, POST, PUT, PATCH, DELETE, OPTIONS, TRACE and custom method tokens. `HttpHeaders.Create`, `Add`, `AddBytes`, `Count`, `At` and case-insensitive `Find` are synchronous nonblocking operations; repeated fields are preserved. Add moves the supplied strings or byte list, borrowing the header collection mutably. At and Find return owned name and value data; Find returns the first matching field. Header operations report a separate `HttpHeaderError`. These helpers operate against the same application object budget as timers and jobs.

The worker reserves the response budgets before sending. HTTP error statuses are responses; transport, timeout, invalid requests, exhausted budgets, and oversized responses return typed errors. No truncated success is returned. The transport generates Host, Connection and framing headers; supplying those fields or injecting line breaks is rejected. TRACE has no body and accepts only Max-Forwards as a custom header. Responses support Content-Length, chunked framing, and connection-close framing; HEAD and bodyless statuses return no body. Chunk trailers are validated and discarded. Header data is limited to 4 KiB and 32 fields; the status line is limited to 128 bytes.

Use plain HTTP on a trusted local network. HTTPS, streaming, CONNECT tunnels, protocol upgrades, redirects, automatic cookies, compression and connection pooling are not implemented yet. The client runs on the single native worker, without a separate timeout thread. Native socket operations use the remaining timeout and the worker checks elapsed time between calls; synchronous DNS and active calls are not preempted.

Provision Wi-Fi through the device CLI (WPA2-Personal):

~~~powershell
hotpotato device wifi configure --wait
hotpotato device wifi status
hotpotato device wifi forget
~~~

Configure prompts for the SSID and masks the password. Use --wait to wait up to 30 seconds for a connection; the credentials remain saved if the wait times out. Device-owned NVS retains the configuration across application updates and power loss; the resident runtime starts connecting on boot and retries independently of the app. Forget removes the saved record and stops Wi-Fi. The current development flash is unencrypted; forgetting a credential is not forensic flash erasure. Applications can query Device.Wifi.IsConnected without reading the credentials. ESP32 LAN GET and binary POST with typed headers, connection refusal, timeout, recovery and application replacement are hardware-verified. Clock synchronization remains to be implemented.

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
