# ADR 0002 — Single event-driven application and component lifecycle

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26
- **Updated:** 2026-12-28

## Decision

One active application lives on the chip in V1. The resident runtime owns event dispatch, the application component tree, native resources and sleep. Application code does not own an infinite main loop.

### Component composition and state

- Exactly one static or global function marked `[EntryPoint, NonBlocking]` returns one root component description. The runtime initializes and owns the resulting tree.
- Use explicit stateful and stateless component attributes on existing classes, without requiring inheritance or new declaration syntax. Mutable application state is owned independently by each stateful instance; there is no mutable global application state. Stateless components cannot have persistent state; the compiler may inline their behavior when safe.
- Composition is declarative and dynamic during both ordinary execution and Debug hot reload. A component's child-description method is `[Pure, NonBlocking]`: it may read state and configuration and construct descriptions, but cannot mutate state, perform I/O or schedule jobs. It need not be allocation-free.
- The runtime reconciles descriptions at initialization, on reload, and after explicit rebuild requests. Requests coalesce until the current event handler finishes; ordinary state mutations do not implicitly schedule a rebuild.
- Match child instances by type and position within their parent unless an explicit stable key is provided. Keys allow identity to survive reordering. Preserve instances only when identity, configuration and relevant code remain unchanged.
- Replace a component whose behavior or configuration changed; discard its previous state, unregister connections, invalidate outstanding jobs, perform deterministic cleanup and initialize its replacement. Unchanged children may retain independent state even when their parent is replaced, provided identity/configuration/code still match. No state migration hooks in V1.
- Parents supply immutable configuration and wire children's typed events to handlers declaratively. Events use the ranked queue; no global event bus or direct access to another component's private mutable state. Connections are automatically removed when an instance disappears.
- Initialization may fail through a typed result and is nonblocking. A failed child is cleaned up and absent from the active tree, with an optional typed error handler in its parent; absent a handler, report the error in runtime diagnostics and let unaffected components continue. Root initialization failure stops the application while the resident runtime stays available. Slow initialization work belongs in native jobs.

### Dispatch and native jobs

- All application event handlers run sequentially and must satisfy `[NonBlocking]`. Dispatch never preempts a running handler. Native drivers may operate independently but must not execute Hot Potato handlers concurrently.
- Events and native jobs have a numeric `rank`: lower values run first, equal ranks retain FIFO order (registration order for handlers scheduled together). Native job rank provides the default rank for its completion handlers; each handler may override it. Rank orders work eligible to run, not work already running.
- V1 has exactly one worker for blocking native functions. Nonblocking handlers can schedule these jobs rather than call blocking functions directly. Only native functions run on the worker; copied or moved input values cross the boundary, with no retained borrow into application state.
- Persistent event subscriptions and one-shot job completion notifications use the same application dispatcher. A job can have multiple completion handlers. Read-only and mutable borrows of its result are sequential; later handlers observe earlier mutations. At most one handler can consume the payload with `move`; it becomes eligible only after all borrowed handlers finish, regardless of its rank. The runtime owns the result until transfer or final cleanup.
- Queues are bounded. Scheduling is nonblocking and can return a typed error. Admit a job only when capacity is available for its registered completion handlers; an accepted job must not lose completion notifications because the queue fills later. No silent loss of notifications.
- Apply a configurable execution budget to callbacks. Exceeding it or encountering an unrecoverable VM fault stops the application, reports diagnostics and releases its resources without taking down the resident runtime.

### Concrete scheduler and lifecycle contract (2026-12-28)

- Every device-deployable image must have exactly one valid entry point and automatically start its application on activation. Standalone source compilation and named function execution remain useful on the local VM and in the playground. Debug invocation of suitable public, nonblocking functions runs at an application event boundary; Release excludes host invocation. Service a pending host command between callbacks before dispatching the next ranked application event; do not introduce a device-side host-command queue.
- Descriptions are explicit typed values (for example `Component<T>`), separate from live instances. They hold immutable configuration, an optional stable identity key and declarative event connections. Typed descriptions convert to a common opaque ComponentDescription for heterogeneous child lists. Compare configuration structurally by value, including strings and recursively comparable values; live resource handles are not configuration. Use lifecycle attributes and preserve the existing entry-point and effect contracts.
- The versioned SDK supplies an implicit core library alongside lifecycle support: typed component descriptions, `Event<T>`, jobs, typed results and timers. Add strings, collections and native hardware APIs as real application requirements demand; do not defer the core library until all runtime features are implemented. Events are library objects, not a new declaration keyword.
- Event and one-shot job-completion payloads share the same ownership contract. Copyable values can be passed by value; owned values are borrowed in scheduled order, and at most one consuming handler becomes eligible last. Reject an emission atomically unless every required handler slot is available. A rejected emission or job admission returns the unconsumed owned payload in the typed error result.
- Capacity is measured in pending handler calls, including reserved completions. External producers report overflow rather than silently dropping work. Coalescing is opt-in: replace a matching pending emission's payload while keeping its original rank and queue positions, but only before any handler for that emission has started. Never replace a partly dispatched shared payload.
- Set bounded defaults for queue, timer, job and VM instruction budgets. Application manifests may request different limits within the runtime's advertised capacity; validate requirements before deployment. Count VM instructions across each callback's entire call tree using the existing execution limit. Later compiler resource analyses should report proven violations as errors and credible potential violations as warnings, not replace dynamic enforcement.
- Runtime-owned timers are the first live event source. Timers are component-owned resources; cancel them when the owner disappears. Connect owned-resource typed events explicitly through a checked subscription call; child-component event wiring remains declarative. One-shot timers express deliberate delays; periodic timers maintain a fixed cadence using monotonic deadlines, independent of handler completion. Reserve all delivery slots when arming a one-shot timer and reject the arm if capacity is unavailable; accepted one-shots are guaranteed delivery unless canceled or their component disappears. Periodic expirations use ordinary queue admission, overflow reporting and opt-in coalescing. At each scheduling boundary, admit overdue ticks in deadline order only while queue capacity remains; aggregate rejected ticks per timer into one missed-count diagnostic and advance to the next original cadence deadline. Opt-in coalescing retains the latest elapsed tick without treating intentional replacement as overflow. Job and timer handles must not match resources in a replacement application; retain worker capacity until outstanding native work actually finishes or acknowledges cancellation. A delay after a native job is a one-shot timer rearmed by the completion handler.
- Design Debug execution to support pausing at instruction boundaries, setting source breakpoints, inspecting stack frames/locals, stepping and resuming while the resident runtime and debugger connection stay responsive. Full source debugging is a follow-up to the lifecycle and scheduling milestone, not a prerequisite for the first dispatcher implementation.

### Debug reload

- Hot reload is Debug-only; Release images omit live code-version tracking and require stop/replace/start with fresh application state. Both modes can be deployed without replacing native firmware.
- Activate a validated Debug patch at an event boundary. Never dispatch an old job to a handler from a newer code version; use the finest reliable granularity of code/dependency identity. Unrelated compatible edits may preserve work only when its originating code, handlers, dependencies and component instance remain unchanged.
- Cancel obsolete queued jobs and pending callbacks; request cancellation of in-flight native jobs when possible, otherwise discard and clean up their eventual results without invoking obsolete or newer handlers. Replacing a component invalidates its old work even when its state layout is compatible.
- Keep the scheduling, lifecycle and code-version guarantees independent of bytecode patch transfer granularity. See [compiler and deployment ADR](0007-compiler-and-deployment.md).

## Consequences

The model is inspired by Flutter's declarative composition and instance identity, not a Flutter compatibility requirement. A single dispatcher avoids concurrent mutation of application state. Fine-grained reload and static component boundaries preserve unrelated state, while conservative replacement avoids reinterpreting arbitrary memory or invoking stale work. Compilation and native capabilities must be validated before activation.

## Open

Exact lifecycle attribute spellings (other than the entry-point/effect contracts), component descriptor and event subscription API signatures, code identity/dependency granularity, measured default resource limits, fault-time cleanup mechanics, deep sleep or persistent state, rendering and partial redraws. These are implementation design questions, not licenses to weaken the agreed guarantees.

## Implementation evidence

2026-12-28: The portable Rust scheduler implements bounded atomic admission, ranked FIFO dispatch, explicit coalescing, payload ownership ordering, completion reservations and component invalidation. The timer queue implements monotonic fixed-cadence and one-shot deadlines. An application scheduling boundary applies the existing per-callback instruction limit and clears work on a VM fault. Fourteen focused host regressions pass. Application bytecode entry points, component objects, live device dispatch and the native worker are not yet wired to these primitives.

2026-12-28: The portable component reconciler preserves live state by matching type and position or stable key, replacing instances only when configuration or code identity changes. Tests cover parent replacement with retained children, reordered keyed children, failed child cleanup and bounded tree limits. The portable dispatcher routes handlers to live component state and invalidates queued work, timers and reservations of replaced or failed instances before cleanup. Source-level descriptions and device dispatch remain to be integrated.

2026-12-28: Attributed component classes with scalar fields and instance methods now compile to typed bytecode layouts. Tests compile a real class, invoke methods on independent state buffers, and reject transitive writes from Pure and ReadOnly methods. The entry-point description and SDK event APIs are not yet integrated.
