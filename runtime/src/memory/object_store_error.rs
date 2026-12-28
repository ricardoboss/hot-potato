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

impl ObjectStoreError {
	pub(crate) fn message(self) -> &'static str {
		match self {
			Self::ObjectLimit => "object count limit exceeded",
			Self::ByteLimit => "object byte limit exceeded",
			Self::OutOfMemory => "out of memory",
			Self::HandleExhausted => "object handles exhausted",
			Self::InvalidHandle => "invalid object handle",
			Self::WrongOwner => "invalid object owner",
			Self::WrongLayout => "invalid object layout",
			Self::Bounds => "list index out of bounds",
		}
	}
}
