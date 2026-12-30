---
title: 2. Add subscribers
description: Connect two independently ranked callbacks to a single event.
---

## Chain connections

A single event can deliver its payload to several handlers. `Connect` returns the same event description so that a second call adds another connection. We will store the reading in one handler and count receipts in another.

Rank 0 runs before rank 10 when both callbacks are pending. It does not interrupt an active callback. Payloads like `u32` can be copied to both handlers.

Replace `Reading.hp` with:

```hotpotato-device lilygo-t5-v2-4-q299-a
import Core.Components;
import Core.Events;
import Core.Timers;

public class Sensor : StatefulComponent<SensorState> {
    public event u32 Changed;
}

class SensorState : ComponentState<Sensor, TimerError> {
    u32 count = 0;

    public override Result<void, TimerError> Initialize() {
        var timer = try Timer.Create();
        try timer.Tick.Subscribe(Tick);
        try timer.StartPeriodic(100);
        return Ok();
    }

    [NonBlocking]
    void Tick(TimerTick tick) {
        count++;
        _ = Description.Changed.Emit(count);
    }

    [NonBlocking]
    public u32 Count() { return count; }
}

public class Application : StatefulComponent<ApplicationState> {}

class ApplicationState : ComponentState<Application, void> {
    u32 latest = 0;
    u32 received = 0;

    protected override List<ComponentDescription> DescribeChildren() {
        return [new Sensor { Changed = Event<u32>.Connect(OnReading).Connect(OnReceived, rank: 10) }];
    }

    [NonBlocking]
    void OnReading(u32 reading) {
        latest = reading;
    }

    [NonBlocking]
    void OnReceived(u32 reading) {
        received++;
    }

    [NonBlocking]
    public u32 Received() { return received; }

    [NonBlocking]
    public u32 Latest() { return latest; }

}

[EntryPoint, NonBlocking]
public ComponentDescription Start() {
    return new Application();
}
```

## Try it

```sh
hotpotato upload Reading.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke Application.Latest
hotpotato invoke Application.Received
```

The second handler has its own counter. If an event should keep only the latest entirely pending emission, annotate the event declaration with `[Coalescing]`. Coalescing is source-owned, not chosen by the subscriber.

Next: [change a connection](/tutorials/events/rewire/).
