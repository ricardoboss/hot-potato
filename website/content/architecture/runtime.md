---
title: Runtime architecture
description: The portable VM, native driver boundary, application lifecycle and hot reload.
---

## What runs where

```text
Development host                  ESP32
┌──────────────────────┐           ┌──────────────────────────┐
│ C# compiler + CLI    │  USB      │ Resident Rust VM         │
│ source → HPBC        │ ─────────▶│ active application (RAM) │
│ PC Rust VM (testing) │ ◀─────────│ results / diagnostics    │
└──────────────────────┘           │ ESP-IDF + native drivers │
                                   └──────────────────────────┘
```

The same memory-safe Rust VM core runs on the PC and the ESP32. The device adapter uses safe Rust ESP-IDF HAL APIs for UART and a monotonic Rust clock. The portable VM forbids unsafe Rust; the ESP32 adapter isolates the exclusive flash-partition open in a narrow unsafe boundary. Before activation, the VM validates bytecode structure, operand stack types and branch joins. During execution, it checks integer operations and enforces instruction, stack and call-depth budgets.

## Stack machine

The operand stack stores full-width temporary scalar values; locals and component fields use compact storage at their declared type widths. Verified byte offsets address the packed slots. A frame tracks a call's instruction pointer and local/stack bases. Instructions push, load, store, compute, branch, invoke and return. A function call creates a VM frame rather than recursing through native Rust calls.

Bytecode uses typed word slots and verified return layouts; a call can return multiple contiguous words without heap boxing. Source-level inline structs lower to these typed word sequences. The active program owns one immutable bytecode buffer with verified offset metadata. It validates and resolves native imports once before activation; invocations and timer callbacks reuse the verified program without copying or reparsing the image. Local execution can borrow the input buffer.

## Upload and invocation today

The device receives a full bounded, checksummed image, validates it and atomically replaces the previous RAM image. Invalid or interrupted uploads preserve the previous image. Invocations run one at a time; a checked fault ends the invocation without restarting the VM.

## Component lifecycle

An application returns a declarative tree of explicitly connected stateful or stateless components, inspired by Flutter. Leaf components inherit an empty protected `DescribeChildren()` default, without allocating a child list. Overrides retain the protected visibility. Each component owns its own state; no arbitrary shared global state. Stateless components and component state classes call the protected `RequestRebuild()` explicitly; requests coalesce per component and reconcile its subtree at the next event boundary. A Debug reload preserves state and compatible resources when component identity and layout match. An incompatible live layout requires an explicit restart. Replaced instances release resources before initialization of their replacements. A root initialization failure stops the application and reports a diagnostic; the resident runtime remains available.

Events carry typed data. Hot Potato handlers execute serially and must be nonblocking. Numeric rank expresses queue priority: smaller numbers run first, with stable ordering as the default. Blocking native functions can run in jobs; completion handlers can receive sequential borrows, with a single ownership-consuming handler at the end. Old jobs must not invoke handlers from newer code versions.

Every device-deployable image requires an entry point returning a root component description. Standalone source files without entry points can compile and run locally. Component descriptions carry structurally comparable immutable configuration through init-only properties and constructors, including packed structs and enums. A component state reads configuration through its read-only `Description` property; retained packed configuration is counted against the application object budget. First-class typed event declarations (for example `public event u32 Changed;`) are disconnected by default. Parents connect their handlers in a child initializer using `Changed = Event<u32>.Connect(OnReading)`, or chain connections with `.Connect(OnAudit, rank: 10)`. Each distinct subscriber is independently ranked; tie order follows the chain. Connection changes retain unchanged child state; obsolete queued callbacks are canceled. The producer opts in to coalescing with `[Coalescing]`; rejected emissions return `Rejected<T, EventError>` through a typed result; a common opaque description supports heterogeneous child lists and the runtime owns live instances. Local standalone functions remain useful for testing.

Queue limits are per application within the runtime's capacity. Emission reserves capacity for all subscribers or returns the payload with a typed error. Opt-in coalescing replaces only an entirely pending emission; current handlers never observe a changed payload mid-dispatch. Callback budgets count VM instructions. Runtime-owned one-shot and fixed-cadence periodic timers provide the first live event source. One-shot timers reserve delivery capacity when armed. Periodic catch-up uses available queue slots, reports missed ticks together and resumes the original cadence; opt-in coalescing retains the latest tick. Components own their timers and register typed handlers explicitly; the runtime cancels timers when their owner disappears.

The portable component reconciler matches children by type and position or stable typed value key (for example `Key = new ValueKey<u32>(1)`), preserves compatible live state across code and configuration changes, and replaces instances when their identity changes. Independent layout fingerprints track typed state, configuration and events. Code fingerprints include relevant callees and constants, not source offsets or function table positions. Persistent compatible subscriptions rebind to current code; native jobs and queued deliveries from changed code do not invoke newer handlers. The portable scheduler can rebind retained callbacks to a replacement image and release obsolete handler reservations. The portable dispatcher routes callbacks to live component state and cancels resources when their component is removed. SDK-derived descriptions and separate state classes compile into component layouts. The portable deployment runtime creates an unconfigured root and reconciles its typed child lists with a bounded iterative heap-backed work stack; application allocation and suspended reconciliation frames do not remain on the native stack during initialization. The ESP32 verifies the full eight-level component tree with an 8 KiB main-task stack; unchanged components retain their state and timers, replacing a child cancels its resources, and failed child initialization leaves unaffected siblings running. The portable dispatcher executes typed timer callbacks against live component state and preserves their subscriptions across compatible replacement images. The ESP32 event loop uses incremental UART frames and timer deadlines instead of blocking for a whole request. The SDK base's virtual `Initialize()` returns `Result<void, E>` and defaults to success. An application can override it with an application-specific error enum, or specify `void` for an infallible initializer. Its error enum case is reported on failure. A parent can set `InitializationFailed = OnFailed` in a child description initializer. The nonblocking parent method receives the payload-free error enum inferred from the associated state class, after the failed child's resources are released. No event queue slot is required. Runtime failures remain diagnostics and do not invoke the application callback. Source-level timers are component-owned resources; the runtime validates owner-scoped handles and typed callbacks. Subscriptions change only while disarmed. Coalescing is selected at creation and applies to the whole event. `TimerTick.Timer` allows a handler to rearm the originating one-shot. Copyable configuration, typed structural keys, and explicit rebuild requests execute on the host. Duplicate sibling keys are rejected; key identity includes the value type and contents. Owned list and list-backed aggregate event payloads support explicit moves, sequential readonly/mutable borrowers and a final consuming handler. Native job scheduling accepts one typed request (or no request), with separately ranked completion handlers and atomic reservations. For example, `Job.Schedule(Read, request, completion: OnRead)` schedules a blocking binding without blocking the application dispatcher. Owned blocking bindings are job-only. Nonblocking bindings may accept owned and borrowed values through a restricted value context; per-slot access is verified in the native signature, checked against live ownership, and advertised to the host before transfer. Allocations share the application budget, and moves invalidate previous handles. A moved list or list-backed aggregate transfers its allocations to the worker without copying; rejection returns the original request, and the typed completion can have read-only borrowers, mutable borrowers and a final consuming handler. A dedicated ESP32 regression verifies that timer dispatch continues during blocking worker calls and owned completions retain their ranked delivery contract. Wi-Fi, HTTP client, and UTC clock bindings are implemented; other drivers, owned configuration and general class/native resource payloads remain implementation tasks. The portable object store supports zero-copy transfer into queued or worker-owned allocations, with memory charged until the allocation is reclaimed. The worker can reserve new owned allocations against the same object and byte limits as the live VM. Devices advertise maximum queue, timer, job, component, object and execution budgets; application manifests can override these limits. A change to effective limits requires a hot restart.

Debugging will pause application execution at instruction boundaries while preserving the resident runtime connection. The implicit, versioned SDK core library grows alongside lifecycle support, including component descriptions, events, jobs, typed results and timers.


### Root entry point

```hotpotato
import Core.Components;

enum InitializationError { Unavailable }

class Counter : StatefulComponent<CounterState> {}

class CounterState : ComponentState<Counter, InitializationError> {
    protected override List<ComponentDescription> DescribeChildren() { return []; }

    i32 count;

    public override Result<void, InitializationError> Initialize() {
        count = 10;
        return Ok();
    }

    public i32 Tick() {
        count++;
        return count;
    }
}

[EntryPoint]
public ComponentDescription Start() {
    return new Counter();
}
```

The runtime evaluates `Start()` to obtain the root description on activation and again on Debug reload. It calls `Initialize()` only for a newly created instance. A Debug invocation of `CounterState.Tick` uses its persistent state. A Release build omits debug invocation markers and activates a fresh root.

## Portable SDK bindings

```hotpotato-run Count 1 | 31
import Core.Bits;

public u32 Count(u32 value) {
    return LeadingZeroCount(value);
}
```

The versioned SDK implements `Core.Bits.LeadingZeroCount` as an ordinary generic function. Its integer contracts specialize to primitive operations before bytecode is emitted. Device-specific services still use bodyless `external` declarations generated with the native binding registry. Activation resolves qualified names and ABI signatures; the uploader validates them before transfer.

## Configuration changes

A retained component receives its updated description before its children are reconciled. Override the SDK's nonblocking `OnConfigurationChanged` method to react to the old and new values. The inherited default is empty; changing a description never reruns `Initialize` on a retained state.

```hotpotato
protected override void OnConfigurationChanged(borrow Clock previous) {
    if previous.Interval != Description.Interval {
        RequestRebuild();
    }
}
```

The previous description is borrowed only for the duration of the callback. `Description` reads the new configuration. A callback fault follows normal application fault handling. A change to an initializer's body does not reinitialize state; use an explicit hot restart to run it again.

## Planned deployment and hot reload

- Debug defaults to volatile RAM. Binary delta uploads are supported; compatible component-aware hot reload is supported.
- Release defaults to flash, without hot-reload version machinery.
- Developers may opt into flash for Debug.
- Native libraries and firmware remain installed between application updates.
- Core-only projects need no target. Planned target-specific APIs require a manifest target or an explicit `--target` override. Compile offline against the selected target capability manifest. Generate SDK declarations and runtime registration from the same versioned binding manifest.

See `docs/adr/0002-application-lifecycle.md`, `docs/adr/0003-native-libraries.md` and `docs/adr/0007-compiler-and-deployment.md` for the detailed decisions.

## Device clock

`Device.Time.UtcNowMilliseconds()` returns `Result<u64, ClockError>` in Unix milliseconds. The device starts NTP synchronization when Wi-Fi has an IP connection. A previously valid hardware-backed RTC continues while offline and through warm resets; full power loss requires synchronization again. The clock reports `Unavailable` until valid. Timers use a separate monotonic clock, unaffected by NTP corrections.

`Core.Time.FromUnixMilliseconds(value)` converts UTC into a Gregorian UTC `DateTime`; `Core.Time.FromUnixMillisecondsWithOffset(value, 60)` produces a `DateTimeOffset` with local calendar fields and an explicit offset. Both are app-linked SDK code. Offset minutes are explicit; automatic timezone and daylight-saving rules remain deferred.

The device clock-display example updates the e-paper time once per minute. Run `tools/Show-DeviceClock.ps1 -Port COM3` from the repository to display the current device-configured NTP hostname. The SDK exposes a read-only hostname and configuration revision, so the clock screen refreshes after a change. The clock example reads the device local offset with `Device.Time.LocalOffsetMinutes()` and refreshes when it changes. Set the offset using `hotpotato device time offset +01:00`; the default is UTC and automatic daylight-saving rules remain app code; the resolved NTP peer is not exposed by the safe native clock API.

### Absolute native jobs

Use `Job.Schedule(Read, request, at: deadline, completion: OnRead)` to run a native job no earlier than an absolute UTC deadline. The deadline can be Unix milliseconds, a UTC DateTime, or DateTimeOffset. The job and completion slots are reserved at submission, including before the clock is valid. Overdue jobs run once when time becomes available. Immediate jobs remain eligible independently of delayed jobs. Clock corrections never replay completed jobs. Invalid calendar values reject the job and return its original request. The scheduler uses wall time only for absolute job eligibility; existing timers and relative delays remain monotonic.
