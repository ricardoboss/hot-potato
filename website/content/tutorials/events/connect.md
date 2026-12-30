---
title: 1. Send a reading
description: Declare an event, connect a handler and emit a reading.
---

## A source, a connection and a handler

`public event u32 Changed` declares a passive event on the child description. The child increments its count on a timer and emits the count with `Description.Changed.Emit(count)`.

The parent creates the child inside `DescribeChildren`. It sets `Changed` to `Event<u32>.Connect(OnReading)`. This is a description of a connection, not a call to `OnReading`. When a reading is emitted, the runtime queues the parent handler.

Save as `Reading.hp`:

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

    protected override List<ComponentDescription> DescribeChildren() {
        return [new Sensor { Changed = Event<u32>.Connect(OnReading) }];
    }

    [NonBlocking]
    void OnReading(u32 reading) {
        latest = reading;
    }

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
hotpotato invoke Sensor.Count
hotpotato invoke Application.Latest
```

Both numbers advance. The parent does not poll the child. `Emit` returns a typed result because a pending event queue can be full; this minimal example uses `_ =` to deliberately discard that result. Check it when losing an event matters.

Next: [add subscribers](/tutorials/events/rank/).
