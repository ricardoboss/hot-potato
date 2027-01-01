use alloc::vec::Vec;

use crate::{
	NativeBinding, ScalarType,
	instruction::{IndexedAccess, Instruction},
	native_registry::NativeRegistry,
};

#[derive(Debug)]
pub struct Function<'a> {
	pub(super) name: &'a [u8],
	pub(super) returns: &'a [u8],
	pub(super) parameter_count: usize,
	pub(super) slots: super::packed_layout::PackedLayout<'a>,
	pub(super) code: &'a [u8],
	pub(super) native: Option<&'static NativeBinding>,
	pub(super) component: Option<usize>,
	pub(super) fields: &'a [u8],
}

impl<'a> Function<'a> {
	pub fn name(&self) -> &'a str {
		core::str::from_utf8(self.name).expect("verified function name")
	}

	pub fn return_layout(&self) -> super::ValueLayout<'a> {
		super::ValueLayout::verified(self.returns)
	}

	pub fn parameter_count(&self) -> usize {
		self.parameter_count
	}

	pub fn slot_count(&self) -> usize {
		self.slots.len()
	}

	pub fn slot_type(&self, index: usize) -> Option<ScalarType> {
		self.slots.type_at(index)
	}

	pub fn local_storage_size(&self) -> usize {
		self.slots.byte_count
	}

	pub(crate) fn read_slot(&self, storage: &[u8], index: usize) -> Result<u64, &'static str> {
		self.slots.read(storage, index)
	}

	pub(crate) fn write_slot(
		&self,
		storage: &mut [u8],
		index: usize,
		bits: u64,
	) -> Result<(), &'static str> {
		self.slots.write(storage, index, bits)
	}

	pub(crate) fn copy_packed(
		&self,
		storage: &mut [u8],
		target: (usize, usize),
		source: (usize, usize),
		count: usize,
	) -> Result<(), &'static str> {
		let target = self.slots.byte_range(target.0, target.1, count)?;
		let source = self.slots.byte_range(source.0, source.1, count)?;
		if target.end > storage.len() || source.end > storage.len() {
			return Err("invalid packed copy storage");
		}

		storage.copy_within(source, target.start);

		Ok(())
	}

	fn verify_indexed_copy(
		&self,
		array: usize,
		element: usize,
		index: usize,
		length: usize,
		width: usize,
		access: IndexedAccess,
	) -> Result<(), &'static str> {
		if self.slot_type(index) != Some(ScalarType::U32) || length == 0 || width == 0 {
			return Err("invalid indexed copy shape");
		}

		let count = length
			.checked_mul(width)
			.ok_or("invalid indexed copy shape")?;
		let array_end = array
			.checked_add(count)
			.ok_or("invalid indexed copy shape")?;
		let element_end = element
			.checked_add(width)
			.ok_or("invalid indexed copy shape")?;
		let array_types = self
			.slots
			.types
			.get(array..array_end)
			.ok_or("invalid indexed array range")?;
		let element_types = self
			.slots
			.types
			.get(element..element_end)
			.ok_or("invalid indexed element range")?;

		if !array_types
			.chunks_exact(width)
			.all(|types| types == element_types)
		{
			return Err("incompatible indexed copy layout");
		}

		if access == IndexedAccess::Borrow {
			if array < element_end && element < array_end {
				return Err("indexed borrow requires a separate destination");
			}
			if element_types.iter().any(|&ty| {
				matches!(
					ScalarType::try_from(ty),
					Ok(ScalarType::ComponentDescription
						| ScalarType::TimerTick
						| ScalarType::TimerCallback)
				)
			}) {
				return Err("invalid indexed borrow layout");
			}

			return Ok(());
		}

		self.slots
			.verify_copy_range(self.slots.slot_span(array, count)?)?;
		self.slots
			.verify_copy_range(self.slots.slot_span(element, width)?)
	}

	pub(crate) fn indexed_copy(
		&self,
		storage: &mut [u8],
		array_range: (usize, usize),
		element_range: (usize, usize),
		index: usize,
		access: IndexedAccess,
	) -> Result<(), &'static str> {
		let (array, length) = array_range;
		let (element, width) = element_range;
		let position = self.read_slot(storage, index)? as usize;

		if position >= length {
			return Err("fixed array index out of bounds");
		}

		let selected = array + position * width;
		if access == IndexedAccess::Borrow {
			for offset in 0..width {
				let bits = self.read_slot(storage, selected + offset)?;
				self.write_slot(storage, element + offset, bits)?;
			}

			return Ok(());
		}

		let (source, target) = if access == IndexedAccess::Store {
			(element, selected)
		} else {
			(selected, element)
		};
		let from = self.slots.slot_span(source, width)?;
		let to = self.slots.slot_span(target, width)?;
		if from.len() != to.len() || from.end > storage.len() || to.end > storage.len() {
			return Err("invalid indexed copy storage");
		}

		storage.copy_within(from, to.start);

		Ok(())
	}

	pub fn code(&self) -> &'a [u8] {
		self.code
	}

	pub(crate) fn bind_native(&mut self, bindings: NativeRegistry) -> Result<(), &'static str> {
		if self.code.first() == Some(&0) {
			let (effects, contextual, access) = match self.code {
				[0, effects] => (*effects, false, None),
				[0, effects, 1] => (*effects, true, None),
				[0, effects, 2, access @ ..] => (*effects, false, Some(access)),
				_ => return Err("invalid external function context"),
			};
			if self.component.is_some() || self.slot_count() != self.parameter_count {
				return Err("invalid external function");
			}
			let mut candidates = bindings.iter().filter(|binding| {
				binding.matches(
					self.name(),
					self.slots.types,
					self.return_layout(),
					effects,
					contextual,
					access,
				)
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

	pub(crate) fn native(&self) -> Option<&'static NativeBinding> {
		self.native
	}

	pub fn is_release_entry_point(&self) -> bool {
		self.code.first() == Some(&16)
	}

	pub fn may_block(&self) -> bool {
		match self.code {
			[0, effects, ..] => effects & NativeBinding::MAY_BLOCK != 0,
			[17, ..] => true,
			_ => false,
		}
	}

	pub fn is_child_description(&self) -> bool {
		self.code.first() == Some(&27)
	}

	pub fn is_configuration_changed(&self) -> bool {
		self.code.first() == Some(&45)
	}

	pub fn is_initializer(&self) -> bool {
		self.code.first() == Some(&20)
	}

	pub(super) fn initialization_error_tag(&self) -> Option<ScalarType> {
		if !self.is_initializer() {
			return None;
		}
		let mut reader = super::Reader::at(self.code, 1);
		let width = reader.u8().ok()?;
		reader.name().ok()?;
		if reader.u16().ok()? == 0 {
			return None;
		}

		match width {
			1 => Some(ScalarType::U8),
			2 => Some(ScalarType::U16),
			_ => None,
		}
	}

	pub(crate) fn initialization_failure(
		&self,
		words: &[u64],
	) -> Result<Option<(u16, alloc::string::String)>, &'static str> {
		let mut reader = super::Reader::at(self.code, 1);
		let width = reader.u8()?;
		let error_type = reader.name()?;
		let count = usize::from(reader.u16()?);
		match words {
			[0, ..] => Ok(None),
			[1, payload, ..] => {
				let mask = if width == 1 { 0xff } else { 0xffff };
				let tag = (payload & mask) as usize;
				if tag >= count {
					return Err("invalid initializer error case");
				}

				for _ in 0..tag {
					reader.name()?;
				}
				Ok(Some((
					tag as u16,
					alloc::format!("{error_type}.{}", reader.name()?),
				)))
			},
			_ => Err("invalid initializer result"),
		}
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

	pub(super) fn validate(
		&self,
		program: &super::Program<'_>,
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
			let start = offset;
			let (instruction, next) = Instruction::decode(self.code, offset)?;
			offset = next;

			match instruction {
				Instruction::IndexedCopy {
					array,
					element,
					index,
					length,
					width,
					access,
				} => {
					self.verify_indexed_copy(array, element, index, length, width, access)?;
				},
				Instruction::CopyPacked {
					target,
					target_offset,
					source,
					source_offset,
					count,
				} => {
					self.slots.verify_copy_range(self.slots.byte_range(
						target,
						target_offset,
						count,
					)?)?;
					self.slots.verify_copy_range(self.slots.byte_range(
						source,
						source_offset,
						count,
					)?)?;
				},
				Instruction::PushConstant(ty, bits)
					if matches!(
						ty,
						ScalarType::ComponentDescription
							| ScalarType::TimerTick
							| ScalarType::TimerHandle
							| ScalarType::EventHandle
							| ScalarType::TimerCallback
							| ScalarType::ListHandle
							| ScalarType::StringHandle
					) || (ty.is_optional_handle() && bits != 0)
						|| !ty.valid_bits(bits) =>
				{
					return Err("invalid constant");
				},

				Instruction::LoadLocal(slot) | Instruction::StoreLocal(slot)
					if slot >= self.slots.len() =>
				{
					return Err("invalid local index");
				},

				Instruction::Convert(from, to) if !from.can_convert_to(to) => {
					return Err("invalid conversion type");
				},

				Instruction::Binary(
					_,
					ScalarType::Void
					| ScalarType::ComponentDescription
					| ScalarType::TimerTick
					| ScalarType::TimerHandle
					| ScalarType::EventHandle
					| ScalarType::TimerCallback
					| ScalarType::ListHandle
					| ScalarType::OptionalListHandle
					| ScalarType::StringHandle
					| ScalarType::OptionalStringHandle,
				) => {
					return Err("invalid binary type");
				},

				Instruction::LoadField(index) | Instruction::StoreField(index)
					if self.field_type(index).is_none() =>
				{
					return Err("invalid component field index");
				},

				Instruction::ScheduleJob {
					target,
					completions,
					count,
					owned,
					scheduled,
				} => {
					let binding = program
						.function(target)
						.and_then(|native| native.native())
						.ok_or("invalid native job")?;
					if !program.native_jobs
						|| (owned && !program.owned_native_jobs)
						|| (scheduled && !program.scheduled_native_jobs)
						|| binding.job_only() != owned
						|| self.component.is_none()
						|| self.is_child_description()
						|| binding.contextual
						|| !binding.may_block()
						|| count == 0 || !binding.parameters.iter().chain(binding.return_layout).all(
						|ty| {
							ty.is_integer()
								|| *ty == ScalarType::Bool
								|| (owned && ty.is_owned_handle_slot())
						},
					) {
						return Err("invalid native job");
					}

					let width = if owned { 3 } else { 2 };
					let handlers = &self.code[completions..completions + count * width];
					let owned_result = binding
						.return_layout
						.iter()
						.any(|ty| ty.is_owned_handle_slot());
					let mut consuming = false;
					for (index, encoded) in handlers.chunks_exact(width).enumerate() {
						let completion = usize::from(u16::from_le_bytes([encoded[0], encoded[1]]));
						let access = if owned {
							crate::scheduler::PayloadAccess::try_from(encoded[2])?
						} else {
							crate::scheduler::PayloadAccess::Read
						};
						if (!owned_result && access != crate::scheduler::PayloadAccess::Read)
							|| (access == crate::scheduler::PayloadAccess::Move && consuming)
							|| handlers[..index * width]
								.chunks_exact(width)
								.any(|previous| previous[..2] == encoded[..2])
							|| !program.function(completion).is_some_and(|handler| {
								handler.component() == self.component
									&& !handler.may_block() && !handler.is_initializer()
									&& !handler.is_child_description()
									&& handler.return_layout().is_empty()
									&& handler.parameter_count() == binding.return_layout.len()
									&& binding
										.return_layout
										.iter()
										.enumerate()
										.all(|(index, ty)| handler.slot_type(index) == Some(*ty))
							}) {
							return Err("invalid native job completion");
						}

						consuming |= access == crate::scheduler::PayloadAccess::Move;
					}
				},

				Instruction::BindCallback(index)
					if !program.function(index).is_some_and(|target| {
						self.component.is_some()
							&& self.component == target.component()
							&& !target.may_block()
							&& target.return_layout().is_empty()
							&& target.parameter_count() == 1
							&& target.slot_type(0) == Some(ScalarType::TimerTick)
					}) =>
				{
					return Err("invalid timer callback");
				},
				Instruction::ListNew(index)
				| Instruction::ListAppend(index)
				| Instruction::ListLength(index)
				| Instruction::ListGet(index)
				| Instruction::ListRelease(index)
					if program.list_layout(index).is_none() =>
				{
					return Err("invalid list layout index");
				},
				Instruction::DescribeComponent(index)
					if index >= component_count
						|| program
							.component(index)
							.is_none_or(|component| component.configuration_count() != 0) =>
				{
					return Err("invalid component description");
				},
				Instruction::EmitEvent(event) | Instruction::EmitOwnedEvent(event)
					if !self
						.component
						.and_then(|component| program.event_layout(component, event))
						.is_some_and(|(_, layout)| {
							let owned = layout.iter().any(|&ty| {
								ScalarType::try_from(ty).is_ok_and(ScalarType::is_owned_handle_slot)
							});
							owned == matches!(instruction, Instruction::EmitOwnedEvent(_))
						}) =>
				{
					return Err("invalid event emission");
				},
				Instruction::ConnectEvent {
					component,
					event,
					handler,
					access,
				} if event
					== usize::from(
						crate::application::ComponentConnection::INITIALIZATION_FAILURE,
					) =>
				{
					if access != crate::scheduler::PayloadAccess::Read
						|| self.component.is_none()
						|| program
							.function(handler)
							.and_then(|target| target.component())
							!= self.component || !program
						.valid_initialization_callback(component, handler)
					{
						return Err("invalid initialization failure callback");
					}
				},
				Instruction::ConnectEvent {
					component,
					event,
					handler,
					access,
				} if !program
					.event_layout(component, event)
					.is_some_and(|(_, layout)| {
						(access == crate::scheduler::PayloadAccess::Read
							|| layout.iter().any(|&ty| {
								ScalarType::try_from(ty).is_ok_and(ScalarType::is_owned_handle_slot)
							})) && program.function(handler).is_some_and(|target| {
							self.component.is_some()
								&& self.component == target.component()
								&& !target.may_block() && target.return_layout().is_empty()
								&& target.parameter_count() == layout.len()
								&& layout.iter().enumerate().all(|(index, &ty)| {
									ScalarType::try_from(ty).ok() == target.slot_type(index)
								})
						})
					}) =>
				{
					return Err("invalid event connection");
				},
				Instruction::DescribeKeyed { component, key }
					if program.component(component).is_none()
						|| program.key_layout(key).is_none() =>
				{
					return Err("invalid keyed component description");
				},
				Instruction::DescribeConfigured(index)
					if program
						.component(index)
						.is_none_or(|component| component.configuration_count() == 0) =>
				{
					return Err("invalid configured component");
				},
				Instruction::LoadConfiguration(index)
					if self
						.component
						.and_then(|id| program.component(id))
						.and_then(|component| component.configuration_type(index))
						.is_none() =>
				{
					return Err("invalid configuration field");
				},
				Instruction::ListGet(index)
					if program.list_layout(index).is_some_and(|layout| {
						layout.contains(&ScalarType::ComponentDescription)
					}) =>
				{
					return Err("owned descriptions cannot be copied from a list");
				},
				Instruction::EntryPoint
				| Instruction::DebugCallable
				| Instruction::ReleaseEntryPoint
				| Instruction::MayBlock
					if offset != 1 =>
				{
					return Err("invalid entry point marker");
				},
				Instruction::ConfigurationChanged => {
					if !program.configuration_updates
						|| start != 0 || self.component.is_none()
						|| self.parameter_count != 1
						|| self.slot_type(0) != Some(ScalarType::ComponentDescription)
						|| !self.return_layout().is_empty()
					{
						return Err("invalid configuration-change method");
					}
				},
				Instruction::ReadDescriptionConfiguration { component, field } => {
					if !program.configuration_updates
						|| program
							.component(component)
							.and_then(|component| component.configuration_type(field))
							.is_none()
					{
						return Err("invalid description configuration field");
					}
				},
				Instruction::ChildDescriptions => {
					if start != 0
						|| self.component.is_none()
						|| self.parameter_count != 0
						|| self.return_layout().scalar_type() != Some(ScalarType::ListHandle)
					{
						return Err("invalid child-description method");
					}
				},
				Instruction::Initialize => {
					let mut metadata = super::Reader::at(self.code, 1);
					let width = metadata.u8()?;
					metadata.name()?;
					let error_count = metadata.u16()?;
					let mut words = self.return_layout().words();
					if start != 0
						|| self.component.is_none()
						|| self.parameter_count != 0
						|| words.next() != Some(ScalarType::U8)
					{
						return Err("invalid component initializer");
					}
					let payload = words.next();
					if (error_count == 0 && payload.is_some())
						|| (error_count != 0
							&& !payload.is_some_and(|ty| {
								matches!(
									ty,
									ScalarType::U8
										| ScalarType::U16 | ScalarType::U32
										| ScalarType::U64
								) && ty.storage_width() >= usize::from(width)
							})) {
						return Err("invalid component initializer");
					}
				},
				Instruction::Call(index) if index >= program.functions().len() => {
					return Err("invalid function index");
				},

				Instruction::Call(index)
					if program
						.function(index)
						.and_then(|function| function.native())
						.is_some_and(|binding| binding.job_only()) =>
				{
					return Err("owned native bindings must be scheduled as jobs");
				},

				Instruction::Call(index)
					if program.function(index).is_some_and(|function| {
						function.is_initializer() || function.is_child_description()
					}) =>
				{
					return Err("invalid lifecycle method call");
				},
				Instruction::Call(index)
					if program
						.function(index)
						.expect("verified function index")
						.component()
						.is_some() && program
						.function(index)
						.expect("verified function index")
						.component() != self.component =>
				{
					return Err("invalid component method call");
				},

				Instruction::Jump(target) | Instruction::BranchFalse(target) => {
					jumps.try_reserve(1).map_err(|_| "out of memory")?;
					jumps.push(target);
				},

				Instruction::Return if self.return_layout().is_empty() => {
					return Err("invalid return");
				},

				Instruction::ReturnVoid if !self.return_layout().is_empty() => {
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

		super::stack::validate(self, program, jumps)
	}
}
