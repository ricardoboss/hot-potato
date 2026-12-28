use alloc::vec::Vec;

use crate::ScalarType;

use super::{Function, Reader};

#[derive(Debug)]
pub struct Program<'a> {
	functions: Vec<Function<'a>>,
}

impl<'a> Program<'a> {
	pub fn load(image: &'a [u8]) -> Result<Self, &'static str> {
		let mut reader = Reader::at(image, 0);

		if reader.take(4)? != b"HPBC" || reader.u16()? != crate::BYTECODE_VERSION {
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

			functions.push(Function::new(
				name,
				return_type,
				parameter_count,
				slots,
				code,
			));
		}

		if reader.offset() != image.len() {
			return Err("trailing bytecode data");
		}

		for function in &functions {
			function.validate(&functions)?;
		}

		Ok(Self { functions })
	}

	pub fn functions(&self) -> &[Function<'a>] {
		&self.functions
	}
}
