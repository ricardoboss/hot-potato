# ADR 0005 — Hardware abstraction and initial target

- **Status:** Accepted
- **Date:** 2026-12-26

## Decision

Focus initially on the ESP32 family, with the LILYGO T5 V2.4 Q299-A as the first hardware test target. Design a hardware abstraction layer (HAL) that separates the portable application runtime from board- and chip-specific functionality. Other boards should be able to integrate without changing the application language or VM design. Compile the same portable Rust VM core for host-side execution tests with test native bindings and for ESP32 with an ESP-IDF adapter.

Use ESP-IDF beneath the HAL for the initial ESP32 port, including chip initialization, FreeRTOS, Wi-Fi, timers, Bluetooth where needed, and power management. Hot Potato retains control of the application VM, event dispatch, state, and native capability interfaces.

Core-only projects are target-independent. Projects using target-specific native APIs must select a target in hotpotato.toml or explicitly with --target. Offline compilation validates the selected target capability manifest; deployment validates the actual connected runtime. Decision (2026-12-28): "Target optional; required for target-specific APIs".

Prefer safe Rust hardware APIs, including the ESP-IDF HAL at the pinned ESP-IDF revision, wherever they satisfy the runtime contract. Keep unavoidable unsafe FFI isolated in platform adapters; the portable VM forbids unsafe code. Decision (2026-12-28): "I just don't want to use unsafe if we don't have to. Like our runtime should be as safe as possible".

Decision (2026-12-30): "apart from the main target of fast developer feedback, I'd like to raise the priority on minimal runtime size". Measure resident firmware bytes alongside feedback latency; prefer smaller implementations without sacrificing safety or actionable diagnostics.

## Consequences

The initial implementation supports and tests one concrete board, not the entire ESP32 family. Board-specific pin mappings and drivers belong behind the HAL. Native capabilities discovered through the manifest may vary by target. Do not design untested adapters for unrelated MCU families in advance. ESP-IDF background tasks and native services consume RAM and flash; measure their resource cost. The ESP32 runtime explicitly reserves an 8192-byte main-task stack and enables the FreeRTOS stack-end watchpoint. Alpha 18's initialization backtrace exceeded the default 3584-byte stack and corrupted the allocator; the guard detects writes into its stack-end watchpoint. Alpha 19 with this configuration successfully initialized and ran both the periodic and rearming one-shot applications on hardware.

The first real HTTP request on alpha 37 triggered the pthread stack-end watchpoint. The symbolized backtrace reached the minreq connection path from the resident native worker, so the ESP32 worker alone uses an explicit 8192-byte stack. Retain the stack guard and leave other task stacks unchanged.

Decision (2026-12-30): "Use epd-ssd1680 crate (recommended)". The DEPG0213BN target uses pinned epd-ssd1680 0.1.0 with default features disabled over safe ESP-IDF SPI and GPIO. Hardware comparison demonstrated full and differential refresh, GPIO39 user-button input, and continued timer dispatch during the blocking display operation. Full refresh takes around 5.4 seconds; maintain bounded BUSY waits with sufficient margin. The generic OTP fast mode did not visibly update this panel. Decision (2026-12-30): "Keep crate + verified panel-specific partial waveform (recommended)". Use the crate for the common transport, and the board-specific verified register waveform for differential refresh. Refresh behavior, drawing buffer and public rendering contracts remain in [ADR 0012](provisional/0012-native-abi-and-targets.md).

## Further decisions

Further target-specific manifest and supported board/peripheral contracts are tracked in [ADR 0012](provisional/0012-native-abi-and-targets.md).
