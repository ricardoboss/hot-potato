#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub(super) enum HttpError {
	InvalidRequest = 0,
	Timeout = 1,
	Transport = 2,
	ResponseTooLarge = 3,
	OutOfMemory = 4,
}
