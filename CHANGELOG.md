# Changelog

## Unreleased

### Changed

- Local variables and component fields use compact type-width storage, reducing runtime RAM usage and initial field data in bytecode.

### Added

- Inline and type-generic structs with nested values, field initialization, copy semantics and function parameters/returns.
- Basic tagged enums and the core Result type, including try propagation, void success, and exhaustive flat case matching.
- Component initialization hooks with typed failure diagnostics and resource cleanup before replacing an instance.
- Component-owned one-shot and periodic timers with typed subscriptions, per-event coalescing, and rearming through `TimerTick.Timer`.
- Contextual native SDK bindings with multi-word results and typed capability negotiation.
