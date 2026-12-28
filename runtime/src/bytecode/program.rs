use alloc::vec::Vec;

use crate::{NativeBinding, ScalarType};

use super::{ComponentType, Function, Reader};

#[derive(Debug)]
pub struct Program<'a> {
	functions: Vec<Function<'a>>,
	components: Vec<ComponentType<'a>>,
}

impl<'a> Program<'a> {
	pub fn load(image: &'a [u8]) -> Result<Self, &'static str> {
		Self::load_with_bindings(image, crate::generated_bindings::BINDINGS)
	}

	pub fn load_with_bindings(
		image: &'a [u8],
		bindings: &'static [NativeBinding],
	) -> Result<Self, &'static str> {
		Self::load_resolving(image, |_, function| function.bind_native(bindings))
	}

	pub(crate) fn load_with_resolved(
		image: &'a [u8],
		resolved: &[(usize, &'static NativeBinding)],
	) -> Result<Self, &'static str> {
		let mut remaining = resolved.iter().peekable();
		let program = Self::load_resolving(image, |index, function| {
			let binding = if remaining
				.peek()
				.is_some_and(|(resolved_index, _)| *resolved_index == index)
			{
				remaining.next().map(|(_, binding)| *binding)
			} else {
				None
			};
			function.bind_resolved(binding)
		})?;
		if remaining.next().is_some() {
			return Err("invalid resolved native binding");
		}
		Ok(program)
	}

	pub(crate) fn resolved_bindings(
		&self,
	) -> Result<Vec<(usize, &'static NativeBinding)>, &'static str> {
		let mut resolved = Vec::new();
		for (index, function) in self.functions.iter().enumerate() {
			if let Some(binding) = function.native() {
				resolved.try_reserve(1).map_err(|_| "out of memory")?;
				resolved.push((index, binding));
			}
		}
		Ok(resolved)
	}

	fn load_resolving(
		image: &'a [u8],
		mut resolve: impl FnMut(usize, &mut Function<'a>) -> Result<(), &'static str>,
	) -> Result<Self, &'static str> {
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
					|&value| !matches!(ScalarType::try_from(value), Ok(ty) if !matches!(ty, ScalarType::Void | ScalarType::ComponentDescription | ScalarType::TimerTick)),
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

		for (index, function) in functions.iter_mut().enumerate() {
			resolve(index, function)?;
		}
		for function in &functions {
			function.validate(&functions, components.len())?;
		}

		let mut entry_points = functions
			.iter()
			.filter(|function| function.is_entry_point());
		if let Some(entry) = entry_points.next()
			&& (entry_points.next().is_some()
				|| entry.component().is_some()
				|| entry.parameter_count() != 0
				|| entry.return_type() != ScalarType::ComponentDescription
				|| (entry.is_release_entry_point()
					&& functions.iter().any(Function::is_debug_callable)))
		{
			return Err("invalid application entry point");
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

	pub fn is_release_application(&self) -> bool {
		self.functions.iter().any(Function::is_release_entry_point)
	}

	pub fn entry_point(&self) -> Option<usize> {
		self.functions.iter().position(Function::is_entry_point)
	}

	pub fn component_description_index(&self, value: u64) -> Option<usize> {
		let index = usize::try_from(value.checked_sub(1)?).ok()?;
		(index < self.components.len()).then_some(index)
	}

	pub fn components(&self) -> &[ComponentType<'a>] {
		&self.components
	}

	pub fn functions(&self) -> &[Function<'a>] {
		&self.functions
	}
}
