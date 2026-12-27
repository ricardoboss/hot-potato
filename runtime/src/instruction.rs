use crate::{ScalarType, bytecode::Reader};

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

#[derive(Clone, Copy, Debug)]
pub(crate) enum Instruction {
	PushConstant(ScalarType, u64),
	LoadLocal(usize),
	StoreLocal(usize),
	Convert(ScalarType, ScalarType),
	Binary(BinaryOperator, ScalarType),
	Call(usize),
	Jump(usize),
	BranchFalse(usize),
	Return,
	ReturnVoid,
}

impl Instruction {
	pub(crate) fn decode(code: &[u8], offset: usize) -> Result<(Self, usize), &'static str> {
		let mut reader = Reader::at(code, offset);

		let instruction = match reader.u8()? {
			1 => Self::PushConstant(reader.scalar()?, reader.u64()?),
			2 => Self::LoadLocal(usize::from(reader.u16()?)),
			3 => Self::StoreLocal(usize::from(reader.u16()?)),
			4 => Self::Convert(reader.scalar()?, reader.scalar()?),
			5 => Self::Binary(BinaryOperator::try_from(reader.u8()?)?, reader.scalar()?),
			6 => Self::Call(usize::from(reader.u16()?)),
			7 => Self::Jump(reader.u32()? as usize),
			8 => Self::BranchFalse(reader.u32()? as usize),
			9 => Self::Return,
			10 => Self::ReturnVoid,
			_ => return Err("unknown opcode"),
		};

		Ok((instruction, reader.offset()))
	}
}
