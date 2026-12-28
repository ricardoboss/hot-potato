#[repr(u8)]
#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub enum PayloadAccess {
	Read,
	Mutable,
	Move,
}

impl TryFrom<u8> for PayloadAccess {
	type Error = &'static str;

	fn try_from(value: u8) -> Result<Self, Self::Error> {
		match value {
			0 => Ok(Self::Read),
			1 => Ok(Self::Mutable),
			2 => Ok(Self::Move),
			_ => Err("invalid event payload access"),
		}
	}
}
