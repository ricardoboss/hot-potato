#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum ObjectStoreError {
	ObjectLimit,
	ByteLimit,
	OutOfMemory,
	HandleExhausted,
	InvalidHandle,
	WrongOwner,
	WrongLayout,
	Bounds,
}
