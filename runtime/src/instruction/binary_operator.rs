#[derive(Clone, Copy, Debug, Eq, PartialEq)]
pub(crate) enum BinaryOperator {
	Add,
	Subtract,
	Multiply,
	Divide,
	Remainder,
	Equal,
	NotEqual,
	Less,
	LessOrEqual,
	Greater,
	GreaterOrEqual,
}

impl TryFrom<u8> for BinaryOperator {
	type Error = &'static str;

	fn try_from(value: u8) -> Result<Self, Self::Error> {
		match value {
			0 => Ok(Self::Add),
			1 => Ok(Self::Subtract),
			2 => Ok(Self::Multiply),
			3 => Ok(Self::Divide),
			4 => Ok(Self::Remainder),
			5 => Ok(Self::Equal),
			6 => Ok(Self::NotEqual),
			7 => Ok(Self::Less),
			8 => Ok(Self::LessOrEqual),
			9 => Ok(Self::Greater),
			10 => Ok(Self::GreaterOrEqual),
			_ => Err("invalid binary operator"),
		}
	}
}
