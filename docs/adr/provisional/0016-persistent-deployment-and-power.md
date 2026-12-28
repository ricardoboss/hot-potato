# ADR 0016 — Persistent deployment and power behavior

- **Status:** Proposed
- **Date:** 2026-12-28
- **Extends:** [Application lifecycle](../0002-application-lifecycle.md), [Compiler and deployment](../0007-compiler-and-deployment.md).

## Settled constraints

Debug RAM deployment and Release cold replacement are supported. Both configurations may eventually choose flash storage. The resident runtime owns sleep and native resources. No device heartbeat unless a concrete need arises. Hardware reset reasons and opt-in host-side crash diagnostics are the development baseline; persistent crash logs remain deferred.

## Decisions needed

- Specify flash allocation and image commit/recovery rules; persist only valid images and define boot/autostart behavior.
- Define retained state and power/sleep interactions, including timer wakeup, resource cleanup, and runtime recovery.
- Define future Wi-Fi transport and its discovery/security workflow separately from the logical protocol.

## Acceptance criteria

- Approve storage, interrupted-write, recovery and boot semantics.
- Verify actual flash updates, recovery after interruption and reboot, power behavior and safe application replacement on hardware.
