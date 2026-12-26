# Hot Potato

A live-programmable embedded runtime, compiler, and development workflow for a microcontroller. The BSAG e-paper departure clock is the first intended application, not the limit of the project.

## Goals

- Fast edit → compile → transfer → run feedback. A sub-ten-second development loop is an initial aspiration, not a measured result.
- Custom language and tooling; compact bytecode rather than rebuilding the complete firmware for ordinary application edits.
- Keep hardware operations native and minimize RAM use, execution overhead, and battery drain.
- Update the active application without rebooting the resident runtime. Retain compatible state.

## Hardware

Initial target: LILYGO T5 V2.4 Q299-A with DEPG0213BN black/white e-paper panel (250 × 122 landscape). The normal USB upload reported ESP32-D0WD-V3, revision 3.1; the PlatformIO board definition reports dual-core ESP32, up to 240 MHz, 320 KB RAM and 4 MB flash. These are starting constraints, not a measured free-memory budget. The board has a microSD slot; no card is installed yet.

## Architecture decisions

- [ADR 0001 — Resident bytecode runtime and custom toolchain](docs/adr/0001-runtime-and-toolchain.md)
- [ADR 0002 — Single event-driven application and hot reload](docs/adr/0002-application-lifecycle.md)
- [ADR 0003 — Native library capabilities](docs/adr/0003-native-libraries.md)
- [ADR 0004 — Static types and deterministic ownership](docs/adr/0004-language-memory.md)

These are living design records. Update the relevant ADR as decisions evolve; do not create competing records for the same topic simply because a detail changes. Status **Accepted (provisional)** records an agreement in the design discussion, not a completed implementation.

## Open design questions

- Language syntax, type system details, bytecode format, VM instruction model and compiler implementation language.
- Runtime implementation language and underlying platform/boot infrastructure.
- Host tooling and USB transport/protocol, debugger and diagnostics, including how updates are staged and rejected safely.
- Memory budgets, stack/heap layout, verification, actual power measurements, and state compatibility representation.
- UI representation and e-paper redraw rules; the app produces a view from state, but no widget or diffing scheme is settled.
- Persistent storage: possible flash or optional microSD for application images, assets, saved state or logs. SD is not required by the initial experiment; exact use and interface remain open.
- Native library ABI and versioning, and the precise development/production deployment target.
- How state survives deep sleep or power loss (distinct from hot reload with the runtime awake).

## Reference implementations

- [ESP32forth](https://esp32forth.appspot.com/) — on-device interactive language.
- [Espruino](https://www.espruino.com/ESP32) — live code changes through a serial REPL.
- [Espressif ELF Loader](https://components.espressif.com/components/espressif/elf_loader/versions/2.1.0/readme) — independently loaded native modules.

These are inspiration, not chosen dependencies. The existing LilyGO PlatformIO test project is separate. A 26 December benchmark there measured 19.03 s for an incremental build and upload and 7.64 s for a no-change build; the application image alone uploaded in 2.7 s. Manual library dependency scanning was tested and reverted because headers could not be resolved. The original build was restored and passed. Hot Potato is an exploration of a different workflow, not a migration of that demo.
