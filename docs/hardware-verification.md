# Physical hardware verification

Decision (2027-01-02): physical acceptance is separate from the implementation backlog. Record the board, firmware/toolchain version, test and observed result when hardware is available; automated regression and release checks continue independently.

| Hardware | Verification | Status |
| --- | --- | --- |
| Raspberry Pi 2 (armhf/ARMv7) | Clean Linux install, compile and run on Debian | Pending physical check; Debian 12 emulation passed |
| Raspberry Pi 4 (arm64/ARM64) | Clean Linux install, compile and run on Debian | Pending physical check; Debian 12 emulation passed |
| ESP32 | Warm-reset RTC retention; full power loss reports unavailable time until NTP synchronizes | Pending focused retention check |
| ESP32 | Interrupt persistent image installation during flash write; reboot selects the last valid image | Pending physical interruption check; portable journal regression passed |
| ESP32 with display | Autonomous timer-triggered server fetch, render, refresh and graceful failure/recovery | Pending integrated physical check; individual HTTP, clock and display tests passed |

For new capability providers or device APIs, add targeted physical checks here where emulation cannot establish actual behavior. Do not treat pending physical checks as unfinished code.
