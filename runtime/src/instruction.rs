use crate::{ScalarType, bytecode::Reader, scheduler::PayloadAccess};

mod binary_operator;
mod indexed_access;

pub(crate) use binary_operator::BinaryOperator;
pub(crate) use indexed_access::IndexedAccess;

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
	LoadField(usize),
	StoreField(usize),
	DescribeComponent(usize),
	EntryPoint,
	DebugCallable,
	ReleaseEntryPoint,
	MayBlock,
	Initialize,
	TimerDeadline,
	BindCallback(usize),
	ListNew(usize),
	ListAppend(usize),
	ListLength(usize),
	ListGet(usize),
	ListRelease(usize),
	StringNew {
		start: usize,
		length: usize,
	},
	StringRelease,
	StringClone,
	StringByteLength,
	StringEqual(bool),
	ChildDescriptions,
	DescribeConfigured(usize),
	LoadConfiguration(usize),
	ConfigurationChanged,
	ReadDescriptionConfiguration {
		component: usize,
		field: usize,
	},
	ReleaseDescription,
	EmitEvent(usize),
	EmitOwnedEvent(usize),
	ScheduleJob {
		target: usize,
		completions: usize,
		count: usize,
		owned: bool,
		scheduled: bool,
	},
	DescribeKeyed {
		component: usize,
		key: usize,
	},
	ConnectEvent {
		component: usize,
		event: usize,
		handler: usize,
		access: PayloadAccess,
	},
	IndexedCopy {
		array: usize,
		element: usize,
		index: usize,
		length: usize,
		width: usize,
		access: IndexedAccess,
	},
	CopyPacked {
		target: usize,
		target_offset: usize,
		source: usize,
		source_offset: usize,
		count: usize,
	},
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
			11 => Self::LoadField(usize::from(reader.u16()?)),
			12 => Self::StoreField(usize::from(reader.u16()?)),
			13 => Self::DescribeComponent(usize::from(reader.u16()?)),
			14 => Self::EntryPoint,
			15 => Self::DebugCallable,
			16 => Self::ReleaseEntryPoint,
			17 => Self::MayBlock,
			18 => Self::TimerDeadline,
			19 => Self::CopyPacked {
				target: usize::from(reader.u16()?),
				target_offset: usize::from(reader.u16()?),
				source: usize::from(reader.u16()?),
				source_offset: usize::from(reader.u16()?),
				count: usize::from(reader.u16()?),
			},
			20 => {
				let width = reader.u8()?;
				let error_type = reader.name()?;
				let count = reader.u16()?;
				if (count == 0) != (error_type == "void")
					|| !matches!(width, 1 | 2)
					|| (width == 1 && count > 256)
					|| (count == 0 && width != 1)
				{
					return Err("invalid initializer error layout");
				}

				for _ in 0..count {
					reader.name()?;
				}
				Self::Initialize
			},
			21 => Self::BindCallback(usize::from(reader.u16()?)),
			22 => Self::ListNew(usize::from(reader.u16()?)),
			23 => Self::ListAppend(usize::from(reader.u16()?)),
			24 => Self::ListLength(usize::from(reader.u16()?)),
			25 => Self::ListGet(usize::from(reader.u16()?)),
			26 => Self::ListRelease(usize::from(reader.u16()?)),
			27 => Self::ChildDescriptions,
			28 => Self::DescribeConfigured(usize::from(reader.u16()?)),
			29 => Self::LoadConfiguration(usize::from(reader.u16()?)),
			30 => Self::ReleaseDescription,
			31 => Self::DescribeKeyed {
				component: usize::from(reader.u16()?),
				key: usize::from(reader.u16()?),
			},
			32 => Self::ConnectEvent {
				component: usize::from(reader.u16()?),
				event: usize::from(reader.u16()?),
				handler: usize::from(reader.u16()?),
				access: PayloadAccess::Read,
			},
			33 => Self::EmitEvent(usize::from(reader.u16()?)),
			34 => Self::EmitOwnedEvent(usize::from(reader.u16()?)),
			35 => Self::ConnectEvent {
				component: usize::from(reader.u16()?),
				event: usize::from(reader.u16()?),
				handler: usize::from(reader.u16()?),
				access: PayloadAccess::try_from(reader.u8()?)?,
			},
			opcode @ (36 | 37 | 43 | 44) => {
				let target = usize::from(reader.u16()?);
				let count = usize::from(reader.u16()?);
				let completions = reader.offset();
				let owned = matches!(opcode, 37 | 44);
				reader.take(count * if owned { 3 } else { 2 })?;
				Self::ScheduleJob {
					target,
					completions,
					count,
					owned,
					scheduled: matches!(opcode, 43 | 44),
				}
			},
			38 => {
				let length = usize::from(reader.u16()?);
				let start = reader.offset();
				core::str::from_utf8(reader.take(length)?)
					.map_err(|_| "invalid UTF-8 string literal")?;
				Self::StringNew { start, length }
			},
			39 => Self::StringRelease,
			40 => Self::StringClone,
			41 => Self::StringByteLength,
			42 => Self::StringEqual(match reader.u8()? {
				0 => false,
				1 => true,
				_ => return Err("invalid string comparison"),
			}),
			45 => Self::ConfigurationChanged,
			46 => Self::ReadDescriptionConfiguration {
				component: usize::from(reader.u16()?),
				field: usize::from(reader.u16()?),
			},
			47 => Self::IndexedCopy {
				array: usize::from(reader.u16()?),
				element: usize::from(reader.u16()?),
				index: usize::from(reader.u16()?),
				length: usize::from(reader.u16()?),
				width: usize::from(reader.u16()?),
				access: IndexedAccess::try_from(reader.u8()?)?,
			},
			_ => return Err("unknown opcode"),
		};

		Ok((instruction, reader.offset()))
	}
}
