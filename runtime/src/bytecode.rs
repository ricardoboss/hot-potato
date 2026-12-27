use alloc::vec::Vec;

use crate::{ScalarType, instruction::Instruction};

#[derive(Debug)]
pub struct Function<'a> {
	name: &'a str,
	return_type: ScalarType,
	parameter_count: usize,
	slots: &'a [u8],
	code: &'a [u8],
}

impl<'a> Function<'a> {
	pub fn name(&self) -> &'a str {
		self.name
	}

	pub fn return_type(&self) -> ScalarType {
		self.return_type
	}

	pub fn parameter_count(&self) -> usize {
		self.parameter_count
	}

	pub fn slot_count(&self) -> usize {
		self.slots.len()
	}

	pub fn slot_type(&self, index: usize) -> Option<ScalarType> {
		self.slots
			.get(index)
			.and_then(|&value| ScalarType::try_from(value).ok())
	}

	pub fn code(&self) -> &'a [u8] {
		self.code
	}

	fn validate(&self, function_count: usize) -> Result<(), &'static str> {
		if self.code.is_empty() {
			return Err("empty function");
		}

		let mut boundaries = Vec::new();
		boundaries
			.try_reserve_exact(self.code.len())
			.map_err(|_| "out of memory")?;
		boundaries.resize(self.code.len(), false);
		let mut jumps = Vec::new();
		let mut offset = 0;

		while offset < self.code.len() {
			boundaries[offset] = true;
			let (instruction, next) = Instruction::decode(self.code, offset)?;
			offset = next;

			match instruction {
				Instruction::PushConstant(ty, bits) if !ty.valid_bits(bits) => {
					return Err("invalid constant");
				},

				Instruction::LoadLocal(slot) | Instruction::StoreLocal(slot)
					if slot >= self.slots.len() =>
				{
					return Err("invalid local index");
				},

				Instruction::Convert(from, to)
					if from == ScalarType::Void || to == ScalarType::Void =>
				{
					return Err("invalid conversion type");
				},

				Instruction::Binary(_, ScalarType::Void) => return Err("invalid binary type"),

				Instruction::Call(index) if index >= function_count => {
					return Err("invalid function index");
				},

				Instruction::Jump(target) | Instruction::BranchFalse(target) => {
					jumps.try_reserve(1).map_err(|_| "out of memory")?;
					jumps.push(target);
				},

				Instruction::Return if self.return_type == ScalarType::Void => {
					return Err("invalid return");
				},

				Instruction::ReturnVoid if self.return_type != ScalarType::Void => {
					return Err("invalid return");
				},

				_ => {},
			}
		}

		for target in jumps {
			if boundaries.get(target) != Some(&true) {
				return Err("invalid branch target");
			}
		}

		Ok(())
	}
}

#[derive(Debug)]
pub struct Program<'a> {
	functions: Vec<Function<'a>>,
}

impl<'a> Program<'a> {
	pub fn load(image: &'a [u8]) -> Result<Self, &'static str> {
		let mut reader = Reader::at(image, 0);

		if reader.take(4)? != b"HPBC" || reader.u16()? != 1 {
			return Err("invalid bytecode signature or version");
		}

		let count = usize::from(reader.u16()?);

		if count > (image.len() - reader.offset()) / 12 {
			return Err("invalid function table");
		}

		let mut functions = Vec::new();
		functions
			.try_reserve_exact(count)
			.map_err(|_| "out of memory")?;

		for _ in 0..count {
			let name_length = usize::from(reader.u16()?);
			let name = core::str::from_utf8(reader.take(name_length)?)
				.map_err(|_| "invalid function name")?;
			let return_type = reader.scalar()?;
			let parameter_count = usize::from(reader.u16()?);
			let slot_count = usize::from(reader.u16()?);
			let slots = reader.take(slot_count)?;
			let code_length = reader.u32()? as usize;
			let code = reader.take(code_length)?;

			if name.is_empty()
				|| parameter_count > slot_count
				|| slots.iter().any(
					|&value| !matches!(ScalarType::try_from(value), Ok(ty) if ty != ScalarType::Void),
				) {
				return Err("invalid function table");
			}

			functions.push(Function {
				name,
				return_type,
				parameter_count,
				slots,
				code,
			});
		}

		if reader.offset() != image.len() {
			return Err("trailing bytecode data");
		}

		for function in &functions {
			function.validate(count)?;
		}

		Ok(Self { functions })
	}

	pub fn functions(&self) -> &[Function<'a>] {
		&self.functions
	}
}

pub(crate) struct Reader<'a> {
	data: &'a [u8],
	offset: usize,
}

impl<'a> Reader<'a> {
	pub(crate) fn at(data: &'a [u8], offset: usize) -> Self {
		Self { data, offset }
	}

	pub(crate) fn offset(&self) -> usize {
		self.offset
	}

	pub(crate) fn take(&mut self, length: usize) -> Result<&'a [u8], &'static str> {
		let end = self
			.offset
			.checked_add(length)
			.ok_or("truncated bytecode")?;
		let bytes = self
			.data
			.get(self.offset..end)
			.ok_or("truncated bytecode")?;
		self.offset = end;

		Ok(bytes)
	}

	fn array<const N: usize>(&mut self) -> Result<[u8; N], &'static str> {
		self.take(N)?.try_into().map_err(|_| "truncated bytecode")
	}

	pub(crate) fn u8(&mut self) -> Result<u8, &'static str> {
		Ok(self.array::<1>()?[0])
	}

	pub(crate) fn u16(&mut self) -> Result<u16, &'static str> {
		Ok(u16::from_le_bytes(self.array()?))
	}

	pub(crate) fn u32(&mut self) -> Result<u32, &'static str> {
		Ok(u32::from_le_bytes(self.array()?))
	}

	pub(crate) fn u64(&mut self) -> Result<u64, &'static str> {
		Ok(u64::from_le_bytes(self.array()?))
	}

	pub(crate) fn scalar(&mut self) -> Result<ScalarType, &'static str> {
		ScalarType::try_from(self.u8()?)
	}
}
