# ADR 0016 — Persistent deployment and power behavior

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Application lifecycle](../0002-application-lifecycle.md), [Compiler and deployment](../0007-compiler-and-deployment.md).

## Settled constraints

Debug RAM deployment and Release cold replacement are supported. Both configurations may eventually choose flash storage. The resident runtime owns sleep and native resources. No device heartbeat unless a concrete need arises. Hardware reset reasons and opt-in host-side crash diagnostics are the development baseline; persistent crash logs remain deferred.

Decision (2026-12-30): "Yeah, sounds good". The initial 4 MiB ESP32 target uses a fixed 1.5 MiB resident firmware partition from 0x10000 to 0x190000. Keep NVS and PHY at their existing offsets and reserve 0x190000–0x400000 (2,496 KiB) for application storage. The packaged partition table is defined by runtime/esp32/partitions.csv; USB runtime upgrades preserve the application partition and do not resize partitions automatically. Persistent image writing, recovery, and autostart remain open.

## Decisions needed

- Specify persistent image commit/recovery rules; persist only valid images and define boot/autostart behavior.
- Define retained state and power/sleep interactions, including timer wakeup, resource cleanup, and runtime recovery.
- Define future Wi-Fi transport and its discovery/security workflow separately from the logical protocol.

## Acceptance criteria

- Approve storage, interrupted-write, recovery and boot semantics.
- Verify actual flash updates, recovery after interruption and reboot, power behavior and safe application replacement on hardware.
