---
title: 2. Count automatically
description: Create a periodic timer in Initialize.
---

## Add a timer

Import `Core.Timers`. A timer belongs to the current component and is automatically disposed with it. In `Initialize`, create a timer, subscribe to its `Tick` event, then start it with a period of 1,000 milliseconds.

`try` returns a typed error from `Initialize` if creation, subscription or arming fails. The timer's callback receives a `TimerTick` and increments the count. It must remain nonblocking.

Replace `Counter.hp` with this version:

```hotpotato-device lilygo-t5-v2-4-q299-a
import Core.Components;
import Core.Timers;

public class Counter : StatefulComponent<CounterState> {}

class CounterState : ComponentState<Counter, TimerError> {
    u32 count = 0;

    public override Result<void, TimerError> Initialize() {
        var timer = try Timer.Create();
        try timer.Tick.Subscribe(OnTick);
        try timer.StartPeriodic(1000);
        return Ok();
    }

    [NonBlocking]
    void OnTick(TimerTick tick) {
        count++;
    }

    [NonBlocking]
    public u32 Count() { return count; }
}

[EntryPoint, NonBlocking]
public ComponentDescription Start() {
    return new Counter();
}
```

## Try it

```sh
hotpotato upload Counter.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke Counter.Count
hotpotato invoke Counter.Count
```

Wait a few seconds between calls. The counter grows on its own. Change `1000` to `500` and observe the faster rate.

For fixed cadence the timer schedules ticks at regular intervals. `Timer.Create(coalesce: true)` retains only the newest pending tick if the dispatcher falls behind. Lower subscriber ranks run before larger ranks; equal ranks use registration order. The full counter with deadlines is in `examples/device/Timer.hp`.

Next: [wait once and rearm](/tutorials/timers/once/).
