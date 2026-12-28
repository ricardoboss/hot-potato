#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum ResetCause {
	Unknown = 0,
	PowerOn = 1,
	External = 2,
	Software = 3,
	Panic = 4,
	InterruptWatchdog = 5,
	TaskWatchdog = 6,
	Watchdog = 7,
	DeepSleep = 8,
	Brownout = 9,
	Sdio = 10,
	Usb = 11,
	Jtag = 12,
	Efuse = 13,
	PowerGlitch = 14,
	CpuLockup = 15,
}
