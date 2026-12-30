#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub(super) enum HttpHeaderError {
	InvalidHeader = 0,
	LimitExceeded = 1,
	OutOfMemory = 2,
	NotFound = 3,
}
