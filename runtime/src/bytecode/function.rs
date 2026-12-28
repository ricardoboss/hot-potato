use alloc::vec::Vec;

use crate::{NativeBinding, ScalarType, instruction::Instruction};

#[derive(Debug)]
pub struct Function<'a> {
	name: &'a str,
	return_type: ScalarType,
	parameter_count: usize,
	slots: &'a [u8],
	code: &'a [u8],
	native: Option<&'static NativeBinding>,
	component: Option<usize>,
	fields: &'a [u8],
}

impl<'a> Function<'a> {
	pub(super) fn new(
		name: &'a str,
		return_type: ScalarType,
		parameter_count: usize,
		slots: &'a [u8],
		code: &'a [u8],
	) -> Self {
		Self {
			name,
			return_type,
			parameter_count,
			slots,
			code,
			native: None,
			component: None,
			fields: &[],
		}
	}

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

	pub(crate) fn bind_native(
		&mut self,
		bindings: &'static [NativeBinding],
	) -> Result<(), &'static str> {
		if let [0, effects] = self.code {
			if self.component.is_some() || self.slot_count() != self.parameter_count {
				return Err("invalid external function");
			}
			let mut candidates = bindings.iter().filter(|binding| {
				binding.matches(self.name, self.slots, self.return_type, *effects)
			});
			let binding = candidates
				.next()
				.ok_or("missing or incompatible native binding")?;
			if candidates.next().is_some() {
				return Err("ambiguous native binding");
			}
			self.native = Some(binding);
		}
		Ok(())
	}

	pub(super) fn bind_resolved(
		&mut self,
		binding: Option<&'static NativeBinding>,
	) -> Result<(), &'static str> {
		match (self.code, binding) {
			([0, effects], Some(binding))
				if self.component.is_none()
					&& self.slot_count() == self.parameter_count
					&& binding.matches(self.name, self.slots, self.return_type, *effects) =>
			{
				self.native = Some(binding);
			},
			([0, _], _) | (_, Some(_)) => return Err("invalid resolved native binding"),
			_ => {},
		}
		Ok(())
	}

	pub(crate) fn native(&self) -> Option<&'static NativeBinding> {
		self.native
	}

	pub fn is_release_entry_point(&self) -> bool {
		self.code.first() == Some(&16)
	}

	pub fn is_nonblocking(&self) -> bool {
		matches!(self.code.first(), Some(14..=17))
	}

	pub fn is_debug_callable(&self) -> bool {
		self.code.first() == Some(&15)
	}

	pub fn is_entry_point(&self) -> bool {
		matches!(self.code.first(), Some(14 | 16))
	}

	pub fn component(&self) -> Option<usize> {
		self.component
	}

	pub fn field_type(&self, index: usize) -> Option<ScalarType> {
		self.fields
			.get(index)
			.and_then(|&value| ScalarType::try_from(value).ok())
	}

	pub(super) fn bind_component(
		&mut self,
		component: usize,
		fields: &'a [u8],
	) -> Result<(), &'static str> {
		if self.component.is_some() {
			return Err("duplicate component method");
		}
		self.component = Some(component);
		self.fields = fields;
		Ok(())
	}

	pub(super) fn validate(
		&self,
		functions: &[Function<'_>],
		component_count: usize,
	) -> Result<(), &'static str> {
		if self.native.is_some() {
			return Ok(());
		}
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
				Instruction::PushConstant(ty, bits)
					if matches!(ty, ScalarType::ComponentDescription | ScalarType::TimerTick)
						|| !ty.valid_bits(bits) =>
				{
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

				Instruction::Binary(
					_,
					ScalarType::Void | ScalarType::ComponentDescription | ScalarType::TimerTick,
				) => {
					return Err("invalid binary type");
				},

				Instruction::LoadField(index) | Instruction::StoreField(index)
					if self.field_type(index).is_none() =>
				{
					return Err("invalid component field index");
				},

				Instruction::DescribeComponent(index) if index >= component_count => {
					return Err("invalid component description");
				},
				Instruction::EntryPoint
				| Instruction::DebugCallable
				| Instruction::ReleaseEntryPoint
				| Instruction::NonBlocking
					if offset != 1 =>
				{
					return Err("invalid entry point marker");
				},
				Instruction::Call(index) if index >= functions.len() => {
					return Err("invalid function index");
				},

				Instruction::Call(index)
					if functions[index].component().is_some()
						&& functions[index].component() != self.component =>
				{
					return Err("invalid component method call");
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

		for &target in &jumps {
			if boundaries.get(target) != Some(&true) {
				return Err("invalid branch target");
			}
		}

		super::stack::validate(self, functions, jumps)
	}
}
