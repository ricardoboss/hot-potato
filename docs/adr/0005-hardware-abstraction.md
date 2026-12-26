# ADR 0005 — Hardware abstraction and initial target

- **Status:** Accepted (provisional)
- **Date:** 2026-12-26

## Decision

Focus initially on the ESP32 family, with the LILYGO T5 V2.4 Q299-A as the first hardware test target. Design a hardware abstraction layer (HAL) that separates the portable application runtime from board- and chip-specific functionality. Other boards should be able to integrate without changing the application language or VM design.

## Consequences

The initial implementation supports and tests one concrete board, not the entire ESP32 family. Board-specific pin mappings and drivers belong behind the HAL. Native capabilities discovered through the manifest may vary by target. Do not design untested adapters for unrelated MCU families in advance.

## Open

HAL interfaces, board configurations, supported peripherals, OS/SDK foundation, and additional board support criteria. Portable bytecode and native capability availability are distinct concerns.
