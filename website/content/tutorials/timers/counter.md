---
title: 1. Make a component count
description: Keep a counter in component state.
---

## Description and state

A component description tells the runtime what to create. `Counter` describes the component, and `CounterState` holds the mutable count. The runtime creates and retains the state when `Start` returns the description. `void` in the state base class means initialization has no application-defined error.

The `Count` auto-property has a public getter and a private setter. Only the state class can change it. Debug builds expose its getter to `hotpotato invoke`. The `NonBlocking` annotation guarantees that `Increment` does not block the runtime.

Save as `Counter.hp`:

```hotpotato-device lilygo-t5-v2-4-q299-a
import Core.Components;

public class Counter : StatefulComponent<CounterState> {}

class CounterState : ComponentState<Counter, void> {
    public u32 Count { get; private set; } = 0;

    [NonBlocking]
    public void Increment() {
        Count++;
    }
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
hotpotato invoke Counter.Increment
hotpotato invoke Counter.Count
```

The first count is 0 and the second is 1. Nothing happens without your command yet.

Next: [count automatically](/tutorials/timers/periodic/).
