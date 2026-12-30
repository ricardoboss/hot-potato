#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub(super) enum Error {
	Unavailable,
	InvalidPattern,
	OutOfMemory,
	Io,
	BusyTimeout,
}
