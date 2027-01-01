#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub(crate) enum IndexedAccess {
	Read,
	Store,
	Borrow,
}

impl TryFrom<u8> for IndexedAccess {
	type Error = &'static str;

	fn try_from(value: u8) -> Result<Self, Self::Error> {
		match value {
			0 => Ok(Self::Read),
			1 => Ok(Self::Store),
			2 => Ok(Self::Borrow),
			_ => Err("invalid indexed access"),
		}
	}
}
