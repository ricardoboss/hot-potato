---
title: Explore embedded patterns
description: Learn the planned GPIO, debounce and ADC interfaces from parseable design examples.
---

:::note
These examples are language and API design fixtures. The general GPIO and ADC bindings used by these fixtures are not implemented yet. Typed Result values, basic owned collections and component dispatch are implemented. You can parse, inspect and format the files, but you cannot deploy them as working GPIO programs.
:::

## A nonblocking blink

Open `examples/embedded/Blink.hp`. Pure logic determines whether an LED should be on from the elapsed time. The native wrapper gets time from the runtime and passes the result to the GPIO driver.

```hotpotato
[Pure, NoAlloc]
public bool IsLedOn(u64 elapsedMs, { u64 periodMs = 1000 }) {
    if (periodMs == 0) {
        return false;
    }

    return elapsedMs % periodMs < periodMs / 2;
}
```

For a 1-second period, the intended behavior is on at 0 ms, off at 500 ms and on again at 1000 ms. Avoid sleeping inside an event handler; the runtime should be responsible for scheduling.

## Debounce a button

`examples/embedded/Debounce.hp` keeps a candidate level and the time it changed. Only promote it to a stable level after the quiet interval. Tests can pass explicit timestamps without touching a real clock.

## Scale an analog input

`examples/embedded/AnalogScale.hp` demonstrates checked range validation and integer scaling to a byte. A native ADC read may fail; the example maps separate ADC and scaling errors into one typed result.

## Inspect the examples

```sh
hotpotato dev parse examples/embedded/Blink.hp
hotpotato dev ast examples/embedded/Debounce.hp --format mermaid
hotpotato format examples/embedded/AnalogScale.hp --check
```

Native import names and manifests are illustrative until the binding ABI is implemented.
