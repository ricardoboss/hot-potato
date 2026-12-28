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

## Run an autonomous timer

With the matching compiler and runtime installed, upload the repository's `examples/device/Timer.hp`:

```powershell
hotpotato upload examples/device/Timer.hp
hotpotato invoke Counter.Ticks
```

The counter advances independently of the host. A repeating timer uses fixed cadence. A one-shot can instead rearm itself after a handler finishes, as shown in `examples/device/DelayTimer.hp`:

```hotpotato
[NonBlocking]
void OnTick(TimerTick tick) {
    var rearmed = match tick.Timer.StartOnce(100) {
        Ok => true,
        Error(_) => false,
    };
    if (rearmed) {
        ticks++;
    }
}
```

Create and subscribe to the timer in a component's initializer. Its resource remains live until the component is removed, even after the initializer returns. One-shot arming reserves delivery slots; periodic events can opt into coalescing when the timer is created.

## Watch what happens on failure

Introduce a syntax error into `Answer.hp` and try to upload it. The compiler reports a diagnostic and sends no application. Invoke `Answer` again; the previous result is still available. A corrupted or incomplete USB transfer is also rejected before activation.

The device Fibonacci image is currently 340 bytes. See the repository benchmarks for measured compile and transfer latency.

:::note
Watch transfers a binary patch when it is smaller than the full image and validates a complete replacement before activation. Unchanged root component state is preserved in Debug.
:::

## Connect events between components

Upload `examples/device/Events.hp`. Its child sensor owns a timer and emits `Changed`; the parent receives each reading through chained declarative connections. The reading handler runs at rank 0 and the independent receipt counter at rank 10.

```powershell
hotpotato upload examples/device/Events.hp
hotpotato invoke Application.Latest
hotpotato invoke Application.Received
hotpotato invoke Sensor.Count
hotpotato invoke Application.EnableAlarm
hotpotato invoke Application.Latest
```

Enabling the alarm switches the connected handler. `Sensor.Count` continues increasing without resetting; `Application.Latest` now adds 1000 to each reading. `[Coalescing]` on the child event allows entirely pending readings to be replaced by the latest value.

For owned payloads, upload `examples/device/OwnedEvents.hp`. Its timer emits a moved list. A mutable borrower appends a marker, a read-only borrower observes both entries, and a consuming handler receives the list last even though it has rank 0.

```powershell
hotpotato upload examples/device/OwnedEvents.hp
hotpotato invoke Application.Latest
hotpotato invoke Application.Length
hotpotato invoke Application.Sum
```

The observed length is 2 and the sum is the sensor reading plus 1000.

The multi-file project at `examples/projects/event-monitor` also includes a separately timed heartbeat. Run `hotpotato watch .` in its project directory, then invoke:

```powershell
hotpotato invoke EventMonitor.Sensor.Count
hotpotato invoke EventMonitor.Heartbeat.Ticks
hotpotato invoke EventMonitor.Application.Latest
hotpotato invoke EventMonitor.Application.EnableAlarm
hotpotato invoke EventMonitor.Application.Latest
```

Change the sensor's period in both child descriptions and save. Its counter resets, while the independent heartbeat retains its state.
