#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub(crate) enum DisplayError {
	Unavailable,
	InvalidCanvas,
	OutOfMemory,
	Io,
	BusyTimeout,
}
