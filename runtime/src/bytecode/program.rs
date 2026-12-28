use alloc::vec::Vec;

use crate::ScalarType;

use super::{ComponentType, Function, Reader};

#[derive(Debug)]
pub struct Program<'a> {
	functions: Vec<Function<'a>>,
	components: Vec<ComponentType<'a>>,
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
				|| functions
					.iter()
					.any(|function: &Function<'_>| function.name() == name)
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

		let component_count = usize::from(reader.u16()?);
		if component_count > (image.len() - reader.offset()) / 39 {
			return Err("invalid component table");
		}
		let mut components = Vec::new();
		components
			.try_reserve_exact(component_count)
			.map_err(|_| "out of memory")?;
		for index in 0..component_count {
			let name_length = usize::from(reader.u16()?);
			let name = core::str::from_utf8(reader.take(name_length)?)
				.map_err(|_| "invalid component name")?;
			let code_identity = reader
				.take(32)?
				.try_into()
				.expect("component identity length");
			let field_count = usize::from(reader.u16()?);
			let fields = reader.take(field_count)?;
			let initializers = reader.take(field_count * 8)?;
			if name.is_empty()
				|| components
					.iter()
					.any(|component: &ComponentType<'_>| component.name == name)
				|| fields.iter().any(
					|&value| !matches!(ScalarType::try_from(value), Ok(ty) if ty != ScalarType::Void),
				) {
				return Err("invalid component table");
			}
			for (&ty, bytes) in fields.iter().zip(initializers.as_chunks::<8>().0) {
				let bits = u64::from_le_bytes(*bytes);
				if !ScalarType::try_from(ty)?.valid_bits(bits) {
					return Err("invalid component field initializer");
				}
			}
			let method_count = usize::from(reader.u16()?);
			for _ in 0..method_count {
				let method = usize::from(reader.u16()?);
				let function = functions
					.get_mut(method)
					.ok_or("invalid component method")?;
				function.bind_component(index, fields)?;
			}
			components.push(ComponentType {
				name,
				code_identity,
				fields,
				initializers,
			});
		}

		if reader.offset() != image.len() {
			return Err("trailing bytecode data");
		}

		for function in &functions {
			function.validate(&functions)?;
		}

		Ok(Self {
			functions,
			components,
		})
	}

	/// Resolve an unchanged component method into the new image's function table.
	/// A different code identity must never retain old queued callbacks.
	pub fn remap_component_method(
		&self,
		previous: &Program<'_>,
		old_index: usize,
	) -> Option<usize> {
		let old_function = previous.functions.get(old_index)?;
		let old_type = previous.components.get(old_function.component()?)?;
		let (index, function) = self
			.functions
			.iter()
			.enumerate()
			.find(|(_, function)| function.name() == old_function.name())?;
		let component = self.components.get(function.component()?)?;
		(component.name() == old_type.name()
			&& component.code_identity() == old_type.code_identity())
		.then_some(index)
	}

	pub fn components(&self) -> &[ComponentType<'a>] {
		&self.components
	}

	pub fn functions(&self) -> &[Function<'a>] {
		&self.functions
	}
}
