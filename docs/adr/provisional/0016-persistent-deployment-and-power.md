# ADR 0016 — Persistent deployment and power behavior

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Application lifecycle](../0002-application-lifecycle.md), [Compiler and deployment](../0007-compiler-and-deployment.md).

## Settled constraints

Debug RAM deployment and Release cold replacement are supported. Both configurations may be explicitly installed persistently; upload and watch remain RAM-only. The resident runtime owns sleep and native resources. No device heartbeat unless a concrete need arises. Hardware reset reasons and opt-in host-side crash diagnostics are the development baseline; persistent crash logs remain deferred.

Decision (2026-12-30): "Yeah, sounds good". The initial 4 MiB ESP32 target uses a fixed 1.5 MiB resident firmware partition from 0x10000 to 0x190000. Keep NVS and PHY at their existing offsets and reserve 0x190000–0x400000 (2,496 KiB) for application storage. The packaged partition table is defined by runtime/esp32/partitions.csv; USB runtime upgrades preserve the application partition and do not resize partitions automatically. Persistent image writing, recovery and autostart use the two-slot journal described below.

Decision (2026-12-30): "Let's use RTC if available, then synced with an NTP server as soon as available". Use the hardware-backed clock for continuity, synchronize over the network when available, and keep scheduler deadlines monotonic. The initial ESP32 RTC does not preserve absolute time through a full power loss; unavailable wall time must be distinguishable from a valid clock. Decision (2026-12-30): "Configurable server, public pool by default (recommended)". Persist device-owned NTP server configuration in NVS; use the ESP-IDF SNTP service after Wi-Fi connects. Decision (2026-12-30): "UTC + calendar conversion and explicit offsets first (recommended)". Keep calendar conversion in app-linked SDK code, with explicit offsets instead of a time-zone database.

Hardware verification (2026-12-30): alpha.43 has a 979,472-byte firmware image. Default public NTP synchronization succeeded; the SDK reported UTC within 254 ms of host UTC. A deliberately unavailable NTP hostname preserved and advanced RTC time by 3,483 ms; restoring the configured server resynchronized. A separate cold-power/warm-reset retention regression remains open.

Decision (2026-12-30): "Schedulers should also be expanded to support running a job at a specific date/time (as soon as time is available)". Absolute wall-clock scheduling is separate from monotonic timers. Decision (2026-12-30): "Run overdue jobs once when UTC becomes valid (recommended)". Admit and reserve normal job and completion capacity before UTC is available, make eligible work participate in normal ranked dispatch, and never replay a completed job after a backward clock correction. Decision (2026-12-30): "Job.Schedule(Read, request, at: utcMilliseconds, completion: OnRead) (recommended)". Preserve the immediate scheduling API and add optional absolute UTC scheduling. Decision (2026-12-30): "DateTime overload always interprets the value as UTC". Further decision (2026-12-30): "I'm in favour of the .NET way, but without local DateTime (always UTC). A separate type can represent a date/time with timezone offset". DateTime is UTC-only; DateTimeOffset carries its local calendar fields and explicit offset. Conversion is app-linked, invalid calendar deadlines reject the job with its original request.

Decision (2026-12-30): "Avoid new unsafe code; show configured hostname only for now". The pinned safe Rust SNTP wrapper does not expose the resolved NTP peer; do not introduce new FFI for that diagnostic. The clock display example uses a safe read-only SDK hostname binding and configuration revision to refresh after device configuration changes, with an explicit UTC+1 offset. It renders autonomously when the minute changes; Ricardo visually confirmed the clock and minute rollover on the physical panel. The font colon was replaced by geometric square dots.

Hardware verification (2026-12-30): alpha.44 (981,280-byte resident image) completed scheduled UTC-millisecond and DateTime jobs 14 ms and 10 ms after their deadlines; neither ran early. Portable regressions also verify unavailable time, overdue dispatch, ranking, backward corrections, DateTimeOffset and rejected owned request recovery. Feature negotiation rejected the scheduled image on alpha.43 before transfer and retained the live clock. The safe hostname and revision bindings triggered a physical presentation on each server change; the original de.pool.ntp.org configuration was restored and synchronized, with three completed presentations and no errors. Glyph regressions verify square-period and colon pixels at scale four.

Decision (2026-12-30): "Use a separate device time offset +01:00 command". Store a signed, explicit local UTC offset in device NVS, defaulting to UTC. The device clock, DateTime, UTC job scheduler and NTP synchronization remain UTC and independent of the offset; applications read the configured offset and convert using DateTimeOffset. No time-zone database in firmware.

Hardware verification (2026-12-30): alpha.45 (982736-byte firmware) started with UTC as the default local offset. The e-paper clock presented +01:00, -05:30, and +01:00 again without reconfiguring NTP or altering UTC. A hardware reset retained +01:00 and the configured NTP hostname; the clock was restored with no presentation errors.

Decision (2026-12-31): "Yeah, it should start all installed apps at the same time and run them in parallel. But for now, we will only allow installing a single app persistently". The first resident runtime installs one logical app; later, the runtime will start every installed app at boot. Keep a two-slot raw flash journal for the initial single app. Validate and verify an inactive slot before publishing its checksummed, generation-numbered commit record; interrupted writes preserve the previous bootable image. Only the newest valid slot starts. The installed image is independent of temporary RAM deployments. Decision (2026-12-31): "Let's as close as we can get to zero downtime deployments." Keep the old live application active until the replacement is ready; perform the shortest possible activation boundary. Decision (2026-12-31): "Okay, agreed". Use the existing raw `hp_apps` partition, not a large NVS partition, to avoid NVS RAM overhead. Isolate the single unsafe exclusive partition-open call in the ESP32 adapter; validate partition bounds, and keep the portable journal and VM entirely safe Rust.

Decision (2026-12-31): "let's go with install". Use `hotpotato install` for persistent deployment, with Release as its default configuration. `upload` and `watch` continue to deploy to RAM only.

Hardware verification (2026-12-31): alpha.47 installed a 13,387-byte Release clock image, reported identical installed and running fingerprints, and automatically drew a fresh waiting-for-NTP frame after a full power cycle before acquiring time. Portable tests cover interrupted writes and recovery; physical mid-update interruption remains untested.

## Current baseline (2027-01-02)

Persistent installation, boot recovery, RAM-only upload/watch, fixed partition layout, device-owned offset/NTP and absolute job scheduling are implemented. A two-slot flash journal commits a verified inactive image last; runtime and host tests cover interrupted writes and recovery. Cold power-loss currently invalidates the ESP32 wall clock until synchronization; warm reset preserves valid RTC time. Multiple persistent apps, sleep/wakeup policy and Wi-Fi deployment remain open. The physical regression checklist is separate from the implementation backlog.

## Decisions needed

- Specify power/sleep/retained-state behavior, including timer wakeup, resource cleanup and runtime recovery.
- Define multiple installed application ownership and resource admission before extending the single-app journal.
- Define Wi-Fi transport discovery, authentication and security independently of the already implemented logical deployment protocol.

## Acceptance criteria

- Verify new storage/power/transport contracts in portable automated tests, preserving interruption recovery and safe replacement.
- Track actual flash interruption, cold/warm reset and autonomous device behavior in [hardware verification](../../hardware-verification.md).
