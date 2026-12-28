# ADR 0011 — Lifecycle SDK and resource contracts

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Application lifecycle](../0002-application-lifecycle.md).

## Settled constraints

Explicit typed component descriptions and event subscriptions, component-owned timers, ranked nonblocking dispatch, bounded admission, typed failures, and deterministic cleanup. Replaced instances release resources before initialization of their replacements.

`[Initialize, NonBlocking]` marks one parameterless component instance method in the current implementation. The agreed SDK base class exposes this as an optional virtual override with a default success implementation, parameterized by its description and application-specified error type. Use `void` for the error parameter when failures are unrepresentable. Initializers return `Result<void, E>` with an application-specific typed error enum E or `void`, not a required common runtime initialization error. Report the actual error type and case on failure. Decision (2026-12-28): "Application-specific typed error enum".

Coalescing is selected once per event, including timer ticks; every subscriber receives the same payload and chooses its own rank. Decision (2026-12-28): "Set coalescing per event". Timer subscriptions may change only while disarmed; a previously admitted emission retains its original recipients. Decision (2026-12-28): "Change subscriptions only while disarmed". A typed `TimerTick.Timer` exposes the originating component-owned timer so the handler can rearm a one-shot without allocating a new timer. The runtime validates component ownership when using the handle. Decision (2026-12-28): "Expose the timer on TimerTick".

Child composition uses a heterogeneous owned `List<ComponentDescription>` returned by an inherited SDK lifecycle method. The SDK base class declares the required abstract `DescribeChildren` method with lifecycle and effect attributes; concrete overrides inherit the contract without repeating the lifecycle attribute. Single inheritance and abstract methods are brought forward for this milestone. Concrete overrides require the explicit `override` keyword; matching a signature without it is not sufficient. Decision (2026-12-28): "Require explicit override". Decision (2026-12-28): "I'd like to make this inheritable".

The component description itself is an immutable SDK-derived class; callers construct it directly (`new ClockFace()`), without a `Component<T>` wrapper. A stateful description is associated with a separate typed state class instantiated and owned by the runtime. Stateless descriptions have no persistent mutable state. This supersedes the earlier wrapper design. Decision (2026-12-28): "Separate description and state classes". SDK base classes distinguish stateful and stateless descriptions; the previous application-level `[Stateful]` and `[Stateless]` attributes are superseded. Decision (2026-12-28): "Replace attributes with SDK base classes". The state class exposes its immutable configuration through an inherited, typed read-only borrowed `Description` property, not a copied constructor or initializer argument. Decision (2026-12-28): "Inherited typed read-only Description property". Configuration uses ordinary init-only properties with defaults and object initializers; constructors may initialize those properties as well. Configuration is immutable after construction. Copyable scalar, struct and enum configurations support defaults, object initializers and one constructor with definite assignment; live state reads the packed description through `Description.Property` without copying configuration into mutable state. Decision (2026-12-28): "Ordinary init-only properties; constructors also supported (recommended)". Stable sibling keys use typed SDK value keys (for example `new ValueKey<u32>(1)`), with equality including both the value type and its structural contents; no reference identity participates. Decision (2026-12-28): "Typed SDK value keys (recommended)". Declarative child-to-parent events use typed event connection properties on immutable descriptions: for example, `public Event<Sample> Changed { get; init; }` accepts `Changed = Event<Sample>.Connect(OnSample, rank: 0)` in the parent description. The child state emits through `Description.Changed`; the runtime owns subscription binding and dispatch. Decision (2026-12-28): "Typed event connection properties (recommended)".

## Decisions needed

- Finalize the exact SDK base class surface and inherited override rules and parent failure handlers.
- Finalize immutable configuration/key/connection types, general event sources and job APIs beyond the implemented timer contracts.
- Define manifest resource-limit fields, advertised limits, measured defaults, and accounting rules for queue, timer, job, and execution budgets.
- Resolve any remaining code-identity and dependency-granularity cases revealed by real component trees.

## Acceptance criteria

- Approve the source and SDK contracts and resource-limit model.
- Verify initialization failures and timer/queue admission, component reconciliation, retained callbacks, and autonomous timer dispatch on real hardware.

## Implementation evidence

2026-12-28: Direct SDK-derived descriptions, separate state classes, virtual typed initialization and inherited `DescribeChildren()` execute in the portable VM. A child timer survives an unrelated parent replacement, resets when the child's code changes, and a failed child's initialization leaves the sibling active. Unconfigured descriptions are represented compactly; owned configuration, keys, declarative wiring and source-level native jobs remain open. The inherited `RequestRebuild()` requests a coalesced subtree reconciliation at an event boundary; mutation alone leaves the tree unchanged. Alpha 21 verified selective child removal and sibling timer retention on ESP32. All source fixtures now use the SDK bases; the superseded wrapper and application-level lifecycle markers are rejected.

2026-12-28: The ranked scheduler atomically reserves completion slots with an owned job input, returns the input on rejection, destroys canceled queued input, and transfers exactly one admitted job to the worker. A completion before dispatch is rejected; canceled running work retains its reservation until acknowledged, including while the application is stopped. A bounded single-thread native worker transfers owned tasks and completions without blocking the dispatcher; host tests exercise actual blocked native work, cancellation, and worker disconnection, and the worker feature cross-builds for ESP32. Typed scalar native job results now dispatch through the VM event queue into a compiled component handler. The worker is linked into the ESP32 resident loop; only an active job requires completion polling, and canceled work never invokes changed components. Source-level job submission, general owned/mutable payloads, and real-device job verification remain open.

2026-12-28: Constructor and object initializer regressions verify named/default arguments, definite assignment, immutable reads, structural equality, and selective reinitialization. A mixed-width struct and tagged enum configuration retain child state when values are equivalent, regardless of initializer order, and changed values replace that child. Owned descriptions and lists release configured storage during scope cleanup.

2026-12-28: Retained configuration capacity is charged to the application object budget until its component is invalidated. Rebuilding an existing subtree uses the original description and state instead of cloning packed configuration; reconciliation with equivalent values keeps the original allocation.

2026-12-28: The host compiler-to-VM regression reorders siblings with distinct typed value keys, preserving both component identities and timers. Duplicate sibling keys are rejected. Key values support copyable scalar and composite layouts.

2026-12-28: The portable application runtime owns a bounded persistent event registry. Checked source handles distinguish timer and general events; rank, atomic admission, coalescing, mutable and moving deliveries, retained handler remapping and component invalidation share the scheduler. Source-level connection binding remains open.
