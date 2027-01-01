use alloc::vec::Vec;

use super::Function;
use crate::{
	ScalarType,
	instruction::{BinaryOperator, Instruction},
};

pub(super) fn validate(
	function: &Function<'_>,
	program: &super::Program<'_>,
	mut entries: Vec<usize>,
) -> Result<(), &'static str> {
	entries.try_reserve(1).map_err(|_| "out of memory")?;
	entries.push(0);
	entries.sort_unstable();
	entries.dedup();

	let mut states = Vec::new();
	states
		.try_reserve_exact(entries.len())
		.map_err(|_| "out of memory")?;
	states.resize_with(entries.len(), || None);
	let mut pending = Vec::new();
	pending
		.try_reserve_exact(entries.len())
		.map_err(|_| "out of memory")?;
	accept(&entries, &mut states, &mut pending, 0, &[])?;

	while let Some(index) = pending.pop() {
		let mut stack = Vec::new();
		let initial = states[index].as_ref().expect("scheduled state");
		stack
			.try_reserve_exact(initial.len())
			.map_err(|_| "out of memory")?;
		stack.extend_from_slice(initial);
		let mut offset = entries[index];

		loop {
			if offset == function.code().len() {
				return Err("execution fell through the function");
			}
			let (instruction, next) = Instruction::decode(function.code(), offset)?;
			match instruction {
				Instruction::PushConstant(ty, _) => push(&mut stack, ty)?,
				Instruction::BindCallback(_) => push(&mut stack, ScalarType::TimerCallback)?,
				Instruction::TimerDeadline => {
					pop(&mut stack, ScalarType::TimerTick)?;
					push(&mut stack, ScalarType::U64)?;
				},
				Instruction::ListNew(_) => push(&mut stack, ScalarType::ListHandle)?,
				Instruction::StringNew { .. } => push(&mut stack, ScalarType::StringHandle)?,
				Instruction::StringRelease => pop(&mut stack, ScalarType::StringHandle)?,
				Instruction::StringClone => {
					pop(&mut stack, ScalarType::StringHandle)?;
					push(&mut stack, ScalarType::StringHandle)?;
				},
				Instruction::StringByteLength => {
					pop(&mut stack, ScalarType::StringHandle)?;
					push(&mut stack, ScalarType::U32)?;
				},
				Instruction::StringEqual(_) => {
					pop(&mut stack, ScalarType::StringHandle)?;
					pop(&mut stack, ScalarType::StringHandle)?;
					push(&mut stack, ScalarType::Bool)?;
				},
				Instruction::ListAppend(index) => {
					for &kind in program
						.list_layout(index)
						.ok_or("invalid list layout index")?
						.iter()
						.rev()
					{
						pop(&mut stack, kind)?;
					}
					pop(&mut stack, ScalarType::ListHandle)?;
				},
				Instruction::ListLength(_) => {
					pop(&mut stack, ScalarType::ListHandle)?;
					push(&mut stack, ScalarType::U32)?;
				},
				Instruction::ListGet(index) => {
					pop(&mut stack, ScalarType::U32)?;
					pop(&mut stack, ScalarType::ListHandle)?;
					for &kind in program
						.list_layout(index)
						.ok_or("invalid list layout index")?
					{
						push(&mut stack, kind)?;
					}
				},
				Instruction::ListRelease(_) => pop(&mut stack, ScalarType::ListHandle)?,
				Instruction::ReleaseDescription => {
					pop(&mut stack, ScalarType::ComponentDescription)?
				},
				Instruction::DescribeComponent(_) => {
					push(&mut stack, ScalarType::ComponentDescription)?
				},
				Instruction::EmitEvent(event) | Instruction::EmitOwnedEvent(event) => {
					let (_, layout) = program
						.event_layout(
							function
								.component()
								.ok_or("event emission requires component")?,
							event,
						)
						.ok_or("invalid event payload")?;
					for &ty in layout.iter().rev() {
						pop(&mut stack, ScalarType::try_from(ty)?)?;
					}
					if matches!(instruction, Instruction::EmitOwnedEvent(_)) {
						for &ty in layout {
							if ScalarType::try_from(ty)?.is_owned_handle_slot() {
								push(&mut stack, ScalarType::try_from(ty)?.optional_handle())?;
							}
						}
					}

					push(&mut stack, ScalarType::U8)?;
				},
				Instruction::ConnectEvent { .. } => {
					pop(&mut stack, ScalarType::I32)?;
					pop(&mut stack, ScalarType::ComponentDescription)?;
					push(&mut stack, ScalarType::ComponentDescription)?;
				},
				Instruction::DescribeKeyed { component, key } => {
					let component = program
						.component(component)
						.ok_or("invalid keyed component")?;
					let (_, layout) = program.key_layout(key).ok_or("invalid key layout")?;
					for &word in layout.iter().rev() {
						pop(&mut stack, word)?;
					}
					for field in (0..component.configuration_count()).rev() {
						pop(
							&mut stack,
							component
								.configuration_type(field)
								.ok_or("invalid configuration type")?,
						)?;
					}
					push(&mut stack, ScalarType::ComponentDescription)?;
				},
				Instruction::DescribeConfigured(index) => {
					let component = program
						.component(index)
						.ok_or("invalid configured component")?;
					for field in (0..component.configuration_count()).rev() {
						pop(
							&mut stack,
							component
								.configuration_type(field)
								.ok_or("invalid configuration type")?,
						)?;
					}
					push(&mut stack, ScalarType::ComponentDescription)?;
				},
				Instruction::ReadDescriptionConfiguration { component, field } => {
					pop(&mut stack, ScalarType::ComponentDescription)?;
					push(
						&mut stack,
						program
							.component(component)
							.and_then(|component| component.configuration_type(field))
							.ok_or("invalid description configuration field")?,
					)?;
				},
				Instruction::LoadConfiguration(index) => {
					let component = function
						.component()
						.and_then(|index| program.component(index))
						.ok_or("configuration requires a component")?;
					push(
						&mut stack,
						component
							.configuration_type(index)
							.ok_or("invalid configuration field")?,
					)?;
				},
				Instruction::EntryPoint
				| Instruction::DebugCallable
				| Instruction::ReleaseEntryPoint
				| Instruction::MayBlock
				| Instruction::Initialize
				| Instruction::ConfigurationChanged
				| Instruction::ChildDescriptions
				| Instruction::CopyPacked { .. }
				| Instruction::IndexedCopy { .. } => {},
				Instruction::LoadLocal(slot) => push(
					&mut stack,
					function.slot_type(slot).ok_or("invalid local index")?,
				)?,
				Instruction::StoreLocal(slot) => pop(
					&mut stack,
					function.slot_type(slot).ok_or("invalid local index")?,
				)?,
				Instruction::LoadField(field) => push(
					&mut stack,
					function
						.field_type(field)
						.ok_or("invalid component field index")?,
				)?,
				Instruction::StoreField(field) => pop(
					&mut stack,
					function
						.field_type(field)
						.ok_or("invalid component field index")?,
				)?,
				Instruction::Convert(from, to) => {
					if !from.can_convert_to(to) {
						return Err("invalid conversion type");
					}
					pop(&mut stack, from)?;
					push(&mut stack, to)?;
				},
				Instruction::Binary(operator, ty) => {
					use BinaryOperator::*;
					if ty == ScalarType::Bool && !matches!(operator, Equal | NotEqual) {
						return Err("invalid binary type");
					}
					pop(
						&mut stack,
						if operator.is_shift() {
							ScalarType::U32
						} else {
							ty
						},
					)?;
					pop(&mut stack, ty)?;
					let result = if matches!(
						operator,
						Equal | NotEqual | Less | LessOrEqual | Greater | GreaterOrEqual
					) {
						ScalarType::Bool
					} else {
						ty
					};
					push(&mut stack, result)?;
				},
				Instruction::ScheduleJob {
					target,
					count,
					owned,
					scheduled,
					..
				} => {
					let native = program
						.function(target)
						.and_then(|function| function.native())
						.ok_or("invalid native job")?;
					for _ in 0..count {
						pop(&mut stack, ScalarType::I32)?;
					}
					if scheduled {
						pop(&mut stack, ScalarType::U64)?;
					}
					pop(&mut stack, ScalarType::I32)?;
					for &ty in native.parameters.iter().rev() {
						pop(&mut stack, ty)?;
					}
					if owned {
						for ty in native
							.parameters
							.iter()
							.filter(|ty| ty.is_owned_handle_slot())
						{
							push(&mut stack, ty.optional_handle())?;
						}
					}
					push(&mut stack, ScalarType::U8)?;
				},
				Instruction::Call(index) => {
					let callee = program.function(index).ok_or("invalid function index")?;
					for slot in (0..callee.parameter_count()).rev() {
						pop(
							&mut stack,
							callee.slot_type(slot).ok_or("invalid parameter type")?,
						)?;
					}
					for word in callee.return_layout().words() {
						push(&mut stack, word)?;
					}
				},
				Instruction::Jump(target) => {
					accept(&entries, &mut states, &mut pending, target, &stack)?;
					break;
				},
				Instruction::BranchFalse(target) => {
					pop(&mut stack, ScalarType::Bool)?;
					accept(&entries, &mut states, &mut pending, target, &stack)?;
				},
				Instruction::Return | Instruction::ReturnVoid => {
					for word in function.return_layout().words().rev() {
						pop(&mut stack, word)?;
					}
					if !stack.is_empty() {
						return Err("unbalanced operand stack");
					}
					break;
				},
			}

			offset = next;
			if entries.binary_search(&offset).is_ok() {
				accept(&entries, &mut states, &mut pending, offset, &stack)?;
				break;
			}
		}
	}
	Ok(())
}

fn accept(
	entries: &[usize],
	states: &mut [Option<Vec<ScalarType>>],
	pending: &mut Vec<usize>,
	offset: usize,
	stack: &[ScalarType],
) -> Result<(), &'static str> {
	let index = entries
		.binary_search(&offset)
		.map_err(|_| "invalid branch target")?;
	if let Some(state) = &states[index] {
		if state != stack {
			return Err("incompatible operand stacks at branch target");
		}
	} else {
		let mut state = Vec::new();
		state
			.try_reserve_exact(stack.len())
			.map_err(|_| "out of memory")?;
		state.extend_from_slice(stack);
		states[index] = Some(state);
		pending.push(index);
	}
	Ok(())
}

fn push(stack: &mut Vec<ScalarType>, ty: ScalarType) -> Result<(), &'static str> {
	stack.try_reserve(1).map_err(|_| "out of memory")?;
	stack.push(ty);
	Ok(())
}

fn pop(stack: &mut Vec<ScalarType>, ty: ScalarType) -> Result<(), &'static str> {
	match stack.pop() {
		Some(actual) if actual == ty => Ok(()),
		Some(_) => Err("invalid operand stack type"),
		None => Err("operand stack underflow"),
	}
}
