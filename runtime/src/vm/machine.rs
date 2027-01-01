use alloc::{string::String, vec::Vec};

use crate::{
	NativeContext, Program, ScalarType,
	instruction::Instruction,
	memory::{ObjectHandle, ObjectStore, ObjectStoreError, PackedList, PackedString, TEMP_OWNER},
	scheduler::PayloadAccess,
};

use super::{
	ExecutionError, ExecutionLimits, VmDescription, execution_output::ExecutionOutput, frame::Frame,
};

struct Machine<'a, 'image, 'state, 'services> {
	program: &'a Program<'image>,
	limits: ExecutionLimits,
	stack: Vec<u64>,
	locals: Vec<u8>,
	frames: Vec<Frame>,
	instance: Option<(usize, &'state mut [u8])>,
	context: Option<NativeContext<'services>>,
	temporary: ObjectStore,
	describing: bool,
}

const DESCRIPTION_LAYOUT: u32 = u32::MAX - 1;
const CONNECTION_BYTES: usize = 17;

pub(crate) fn snapshot_description(
	store: &mut ObjectStore,
	component: usize,
	configuration: &[u8],
) -> Result<u64, &'static str> {
	if configuration.is_empty() {
		return Ok(component as u64 + 1);
	}
	let size = configuration.len();
	let handle = store
		.allocate(TEMP_OWNER, DESCRIPTION_LAYOUT, size + 6)
		.map_err(ObjectStoreError::message)?;
	let bytes = store
		.write(handle, TEMP_OWNER, DESCRIPTION_LAYOUT)
		.map_err(ObjectStoreError::message)?;
	bytes[..size].copy_from_slice(configuration);
	bytes[size + 2..size + 4].copy_from_slice(&u16::MAX.to_le_bytes());
	bytes[size + 4..].copy_from_slice(&(component as u16).to_le_bytes());
	Ok(handle.bits())
}

pub fn execute(
	program: &Program<'_>,
	function_index: usize,
	arguments: &[u64],
	limits: ExecutionLimits,
) -> Result<Option<u64>, ExecutionError> {
	require_scalar_return(program, function_index)?;
	Ok(execute_words(program, function_index, arguments, limits)?.pop())
}

pub fn execute_words(
	program: &Program<'_>,
	function_index: usize,
	arguments: &[u64],
	limits: ExecutionLimits,
) -> Result<Vec<u64>, ExecutionError> {
	execute_with_state(
		program,
		function_index,
		arguments,
		(limits, None),
		None,
		ExecutionOutput::Words,
		|machine| machine.finish_words(function_index),
	)
}

pub(crate) fn execute_debug(
	program: &Program<'_>,
	function_index: usize,
	arguments: &[u64],
	limits: ExecutionLimits,
	store: Option<ObjectStore>,
) -> Result<Result<String, &'static str>, ExecutionError> {
	execute_with_state(
		program,
		function_index,
		arguments,
		(limits, store),
		None,
		ExecutionOutput::Debug,
		|machine| Ok(machine.finish_debug(function_index)),
	)
}

pub(crate) fn execute_component_debug(
	program: &Program<'_>,
	component: usize,
	function_index: usize,
	state: &mut [u8],
	arguments: &[u64],
	limits: ExecutionLimits,
	context: Option<NativeContext<'_>>,
) -> Result<Result<String, &'static str>, ExecutionError> {
	validate_component_instance(program, component, function_index, state)?;
	execute_with_state(
		program,
		function_index,
		arguments,
		(limits, None),
		Some((component, state, context)),
		ExecutionOutput::Debug,
		|machine| Ok(machine.finish_debug(function_index)),
	)
}

pub fn execute_list(
	program: &Program<'_>,
	function_index: usize,
	arguments: &[u64],
	limits: ExecutionLimits,
	layout: &[ScalarType],
) -> Result<Vec<u64>, ExecutionError> {
	execute_with_state(
		program,
		function_index,
		arguments,
		(limits, None),
		None,
		ExecutionOutput::List(layout),
		|machine| machine.finish_list(layout),
	)
}

pub fn execute_component(
	program: &Program<'_>,
	component: usize,
	function_index: usize,
	state: &mut [u8],
	arguments: &[u64],
	limits: ExecutionLimits,
) -> Result<Option<u64>, ExecutionError> {
	require_scalar_return(program, function_index)?;
	Ok(
		execute_component_words(program, component, function_index, state, arguments, limits)?
			.pop(),
	)
}

pub fn execute_component_words(
	program: &Program<'_>,
	component: usize,
	function_index: usize,
	state: &mut [u8],
	arguments: &[u64],
	limits: ExecutionLimits,
) -> Result<Vec<u64>, ExecutionError> {
	execute_component_words_with_context(
		program,
		component,
		function_index,
		state,
		arguments,
		limits,
		None,
	)
}

pub(crate) fn execute_component_words_with_context(
	program: &Program<'_>,
	component: usize,
	function_index: usize,
	state: &mut [u8],
	arguments: &[u64],
	limits: ExecutionLimits,
	context: Option<NativeContext<'_>>,
) -> Result<Vec<u64>, ExecutionError> {
	validate_component_instance(program, component, function_index, state)?;
	execute_with_state(
		program,
		function_index,
		arguments,
		(limits, None),
		Some((component, state, context)),
		ExecutionOutput::Words,
		|machine| machine.finish_words(function_index),
	)
}

pub(crate) fn execute_component_descriptions(
	program: &Program<'_>,
	component: usize,
	function_index: usize,
	state: &mut [u8],
	limits: ExecutionLimits,
	context: NativeContext<'_>,
) -> Result<Vec<VmDescription>, ExecutionError> {
	validate_component_instance(program, component, function_index, state)?;
	execute_with_state(
		program,
		function_index,
		&[],
		(limits, None),
		Some((component, state, Some(context))),
		ExecutionOutput::Descriptions,
		|machine| machine.finish_descriptions(),
	)
}

pub(crate) fn execute_root_description(
	program: &Program<'_>,
	function_index: usize,
	limits: ExecutionLimits,
) -> Result<VmDescription, ExecutionError> {
	execute_with_state(
		program,
		function_index,
		&[],
		(limits, None),
		None,
		ExecutionOutput::RootDescription,
		|machine| {
			let [value] = machine.stack.as_slice() else {
				return Err("invalid root description");
			};
			machine.take_description(*value)
		},
	)
}

fn validate_component_instance(
	program: &Program<'_>,
	component: usize,
	function_index: usize,
	state: &[u8],
) -> Result<(), ExecutionError> {
	let failure = |message| ExecutionError {
		function_index,
		offset: 0,
		message,
	};
	let layout = program
		.component(component)
		.ok_or_else(|| failure("invalid component type"))?;
	if program
		.function(function_index)
		.and_then(|function| function.component())
		!= Some(component)
	{
		return Err(failure("invalid component method"));
	}
	if state.len() != layout.state_size()
		|| (0..layout.field_count()).any(|index| layout.read_field(state, index).is_err())
	{
		return Err(failure("invalid component state"));
	}
	Ok(())
}

fn require_scalar_return(
	program: &Program<'_>,
	function_index: usize,
) -> Result<(), ExecutionError> {
	if program
		.function(function_index)
		.is_some_and(|function| function.return_layout().len() > 1)
	{
		return Err(ExecutionError {
			function_index,
			offset: 0,
			message: "multi-word result requires word execution",
		});
	}

	Ok(())
}

fn execute_with_state<R>(
	program: &Program<'_>,
	function_index: usize,
	arguments: &[u64],
	(limits, temporary): (ExecutionLimits, Option<ObjectStore>),
	component: Option<(usize, &mut [u8], Option<NativeContext<'_>>)>,
	output: ExecutionOutput<'_>,
	finish: impl FnOnce(&mut Machine<'_, '_, '_, '_>) -> Result<R, &'static str>,
) -> Result<R, ExecutionError> {
	let list_output = output.list_layout();
	let (instance, context) = match component {
		Some((id, state, context)) => (Some((id, state)), context),
		None => (None, None),
	};
	let memory = program.resource_limits();
	let mut machine = Machine {
		program,
		limits,
		stack: Vec::new(),
		locals: Vec::new(),
		frames: Vec::new(),
		instance,
		context,
		temporary: temporary
			.unwrap_or_else(|| ObjectStore::new(memory.objects, memory.object_bytes)),
		describing: matches!(output, ExecutionOutput::Descriptions),
	};

	let start_error = |message| ExecutionError {
		function_index,
		offset: 0,
		message,
	};

	let function = program
		.function(function_index)
		.ok_or_else(|| start_error("invalid function index"))?;

	let layout = function.return_layout();
	if list_output.is_some() && layout.scalar_type() != Some(ScalarType::ListHandle) {
		return Err(start_error("function does not return a list"));
	}
	if list_output.is_none()
		&& !matches!(output, ExecutionOutput::Debug)
		&& layout.words().any(|kind| {
			matches!(
				kind,
				ScalarType::ListHandle
					| ScalarType::OptionalListHandle
					| ScalarType::StringHandle
					| ScalarType::OptionalStringHandle
			)
		}) {
		return Err(start_error("owned list result requires list execution"));
	}

	if arguments.len() != function.parameter_count() {
		return Err(start_error("invalid argument count"));
	}

	if arguments.len() > limits.stack_values {
		return Err(start_error("operand stack limit exceeded"));
	}

	machine
		.stack
		.try_reserve_exact(arguments.len())
		.map_err(|_| start_error("out of memory"))?;
	machine.stack.extend_from_slice(arguments);
	if let Err(error) = machine.enter(function_index, 0) {
		machine.objects().release_owner(TEMP_OWNER);
		return Err(start_error(error));
	}

	machine.run(function_index, finish)
}

impl Machine<'_, '_, '_, '_> {
	fn enter(&mut self, index: usize, caller_base: usize) -> Result<(), &'static str> {
		if self.frames.len() >= self.limits.call_depth {
			return Err("call depth limit exceeded");
		}

		let function = self
			.program
			.function(index)
			.ok_or("invalid function index")?;
		if function.component().is_some()
			&& function.component() != self.instance.as_ref().map(|(component, _)| *component)
		{
			return Err("component method requires matching instance");
		}
		let stack_base = self
			.stack
			.len()
			.checked_sub(function.parameter_count())
			.filter(|&base| base >= caller_base)
			.ok_or("not enough call arguments")?;
		if let Some(native) = function.native() {
			if self.describing && native.effects & 1 == 0 {
				return Err("child descriptions cannot call impure native functions");
			}
			let args = &self.stack[stack_base..];
			if args
				.iter()
				.zip(native.parameters)
				.any(|(&bits, &ty)| !ty.valid_bits(bits))
			{
				return Err("invalid native argument");
			}
			let output_count = native.return_layout.len();
			let output_base = self.stack.len();
			let end = output_base
				.checked_add(output_count)
				.filter(|&end| end <= self.limits.stack_values)
				.ok_or("operand stack limit exceeded")?;
			self.stack
				.try_reserve(output_count)
				.map_err(|_| "out of memory")?;
			self.stack.resize(end, 0);
			let (args, results) = self.stack.split_at_mut(output_base);
			match native.invoke {
				crate::NativeInvoke::Direct(invoke) => {
					let context = if native.contextual {
						Some(
							self.context
								.as_mut()
								.ok_or("native function requires an active component")?,
						)
					} else {
						None
					};
					invoke(context, &args[stack_base..], results)?;
				},
				crate::NativeInvoke::Value(_, _) => {
					let (store, borrowed) = self
						.context
						.as_mut()
						.map_or((&mut self.temporary, None), NativeContext::value_parts);
					crate::NativeValueContext::invoke(
						store,
						borrowed,
						native,
						&mut args[stack_base..],
						results,
					)?;
				},
				crate::NativeInvoke::Job(_) => {
					return Err("owned native bindings must be scheduled as jobs");
				},
			}
			if results
				.iter()
				.zip(native.return_layout)
				.any(|(&bits, &ty)| !ty.valid_bits(bits))
			{
				return Err("invalid native return value");
			}
			self.stack.copy_within(output_base..end, stack_base);
			self.stack.truncate(stack_base + output_count);
			return Ok(());
		}
		let local_base = self.locals.len();
		let local_end = local_base
			.checked_add(function.local_storage_size())
			.filter(|&end| end <= self.limits.local_bytes)
			.ok_or("local storage limit exceeded")?;

		for (i, &value) in self.stack[stack_base..].iter().enumerate() {
			if !function.slot_type(i).is_some_and(|ty| {
				ty.valid_bits(value)
					&& (ty != ScalarType::ComponentDescription || self.description_valid(value))
			}) {
				return Err("argument value is outside its type");
			}
		}

		self.locals
			.try_reserve(function.local_storage_size())
			.map_err(|_| "out of memory")?;
		self.frames.try_reserve(1).map_err(|_| "out of memory")?;
		self.locals.resize(local_end, 0);
		for (index, &value) in self.stack[stack_base..].iter().enumerate() {
			function.write_slot(&mut self.locals[local_base..], index, value)?;
		}
		self.stack.truncate(stack_base);

		self.frames.push(Frame {
			function: index,
			pc: 0,
			stack_base,
			local_base,
		});

		Ok(())
	}

	fn push(&mut self, value: u64) -> Result<(), &'static str> {
		if self.stack.len() >= self.limits.stack_values {
			return Err("operand stack limit exceeded");
		}

		self.stack.try_reserve(1).map_err(|_| "out of memory")?;
		self.stack.push(value);

		Ok(())
	}

	fn pop(&mut self, base: usize) -> Result<u64, &'static str> {
		if self.stack.len() <= base {
			return Err("operand stack underflow");
		}

		self.stack.pop().ok_or("operand stack underflow")
	}

	fn objects(&mut self) -> &mut ObjectStore {
		self.context
			.as_mut()
			.map_or(&mut self.temporary, NativeContext::objects)
	}

	fn object_owner(
		&self,
		handle: ObjectHandle,
		access: PayloadAccess,
	) -> Result<u64, &'static str> {
		self.context.as_ref().map_or(Ok(TEMP_OWNER), |context| {
			context.object_owner(handle, access)
		})
	}

	fn run<R>(
		mut self,
		function_index: usize,
		finish: impl FnOnce(&mut Self) -> Result<R, &'static str>,
	) -> Result<R, ExecutionError> {
		let result = self.run_loop().and_then(|_| {
			finish(&mut self).map_err(|message| ExecutionError {
				function_index,
				offset: 0,
				message,
			})
		});
		self.objects().release_owner(TEMP_OWNER);
		result
	}

	fn finish_debug(&mut self, function_index: usize) -> Result<String, &'static str> {
		if let Some(bytes) = self.program.debug_result_type(function_index) {
			let descriptor = crate::debug_result_type::DebugResultType::parse(bytes)?;
			let store = self
				.context
				.as_ref()
				.map_or(&self.temporary, NativeContext::objects_ref);

			return descriptor.format(&self.stack, store);
		}

		let result = self.finish_words(function_index)?.pop();
		crate::named_invocation::NamedInvocation::format_scalar(
			self.program,
			function_index,
			result,
		)
	}

	fn finish_words(&mut self, function_index: usize) -> Result<Vec<u64>, &'static str> {
		if self
			.program
			.function(function_index)
			.is_some_and(|function| {
				function.return_layout().scalar_type() == Some(ScalarType::ComponentDescription)
			}) {
			let [value] = self.stack.as_slice() else {
				return Err("invalid component description result");
			};
			let description = self.take_description(*value)?;
			self.stack[0] = description.component as u64 + 1;
		}
		Ok(core::mem::take(&mut self.stack))
	}

	fn description_valid(&self, value: u64) -> bool {
		if let Some(index) = self.program.component_description_index(value) {
			return self
				.program
				.component(index)
				.is_some_and(|component| component.configuration_count() == 0);
		}
		let store = self
			.context
			.as_ref()
			.map_or(&self.temporary, NativeContext::objects_ref);
		store
			.read(
				ObjectHandle::from_bits(value),
				TEMP_OWNER,
				DESCRIPTION_LAYOUT,
			)
			.is_ok_and(|bytes| self.description_parts(bytes).is_some())
	}

	/// Packed configuration and key, followed by connections and a checked footer.
	fn description_parts(&self, bytes: &[u8]) -> Option<(usize, Option<usize>, usize, usize)> {
		let footer = bytes.len().checked_sub(6)?;
		let count = u16::from_le_bytes(bytes[footer..footer + 2].try_into().ok()?) as usize;
		let key = u16::from_le_bytes(bytes[footer + 2..footer + 4].try_into().ok()?);
		let component = u16::from_le_bytes(bytes[footer + 4..].try_into().ok()?) as usize;
		let connections = footer.checked_sub(count.checked_mul(CONNECTION_BYTES)?)?;
		let layout = self.program.component(component)?;
		let configuration_size = layout.configuration_size();
		let configuration = bytes.get(..configuration_size)?;
		if configuration_size > connections || !layout.validate_configuration(configuration) {
			return None;
		}

		let mut key_bytes = &bytes[configuration_size..connections];
		let key = if key == u16::MAX {
			if (configuration_size == 0 && count == 0) || !key_bytes.is_empty() {
				return None;
			}
			None
		} else {
			let (_, words) = self.program.key_layout(key as usize)?;
			for &word in words {
				let width = word.storage_width();
				word.read_packed(key_bytes.get(..width)?).ok()?;
				key_bytes = &key_bytes[width..];
			}
			if !key_bytes.is_empty() {
				return None;
			}
			Some(key as usize)
		};

		for (index, record) in bytes[connections..footer]
			.as_chunks::<CONNECTION_BYTES>()
			.0
			.iter()
			.enumerate()
		{
			let connection = Self::decode_connection(record)?;
			if connection.event == crate::application::ComponentConnection::INITIALIZATION_FAILURE {
				if connection.handler.rank != 0
					|| connection.handler.access != PayloadAccess::Read
					|| !self
						.program
						.valid_initialization_callback(component, connection.handler.function)
					|| bytes[connections..connections + index * CONNECTION_BYTES]
						.as_chunks::<CONNECTION_BYTES>()
						.0
						.iter()
						.any(|prior| prior[..2] == record[..2])
				{
					return None;
				}
				continue;
			}

			let (_, layout) = self
				.program
				.event_layout(component, connection.event as usize)?;
			let target = self.program.function(connection.handler.function)?;
			if target.component().is_none()
				|| target.may_block()
				|| !target.return_layout().is_empty()
				|| target.parameter_count() != layout.len()
				|| !layout
					.iter()
					.enumerate()
					.all(|(index, &ty)| ScalarType::try_from(ty).ok() == target.slot_type(index))
				|| bytes[connections..connections + index * CONNECTION_BYTES]
					.as_chunks::<CONNECTION_BYTES>()
					.0
					.iter()
					.any(|prior| prior[..4] == record[..4] && prior[8..16] == record[8..16])
			{
				return None;
			}
		}

		Some((component, key, configuration_size, connections))
	}

	fn decode_connection(bytes: &[u8]) -> Option<crate::application::ComponentConnection> {
		Some(crate::application::ComponentConnection {
			event: u16::from_le_bytes(bytes.get(..2)?.try_into().ok()?),
			handler: crate::scheduler::Handler {
				function: u16::from_le_bytes(bytes.get(2..4)?.try_into().ok()?) as usize,
				rank: i32::from_le_bytes(bytes.get(4..8)?.try_into().ok()?),
				component: u64::from_le_bytes(bytes.get(8..16)?.try_into().ok()?),
				access: PayloadAccess::try_from(*bytes.get(16)?).ok()?,
			},
		})
	}

	fn release_description(&mut self, value: u64) -> Result<(), &'static str> {
		if !self.description_valid(value) {
			return Err("invalid component description");
		}
		if self.program.component_description_index(value).is_none() {
			self.objects()
				.release(
					ObjectHandle::from_bits(value),
					TEMP_OWNER,
					DESCRIPTION_LAYOUT,
				)
				.map_err(ObjectStoreError::message)?;
		}
		Ok(())
	}

	fn take_description(&mut self, value: u64) -> Result<VmDescription, &'static str> {
		if !self.description_valid(value) {
			return Err("invalid component description");
		}
		if let Some(component) = self.program.component_description_index(value) {
			return Ok(VmDescription {
				component,
				configuration: Vec::new(),
				key: None,
				connections: Vec::new(),
				failure_handler: None,
			});
		}
		let mut configuration = self
			.objects()
			.take(
				ObjectHandle::from_bits(value),
				TEMP_OWNER,
				DESCRIPTION_LAYOUT,
			)
			.map_err(ObjectStoreError::message)?;
		let (component, key_index, configuration_size, connections_offset) = self
			.description_parts(&configuration)
			.ok_or("invalid component description")?;
		let key = if let Some(index) = key_index {
			let (identity, words) = self.program.key_layout(index).ok_or("invalid key layout")?;
			let payload = &configuration[configuration_size..connections_offset];
			let mut key = Vec::new();
			key.try_reserve_exact(4 + identity.len() + words.len() + payload.len())
				.map_err(|_| "out of memory")?;
			key.extend_from_slice(&(identity.len() as u16).to_le_bytes());
			key.extend_from_slice(identity.as_bytes());
			key.extend_from_slice(&(words.len() as u16).to_le_bytes());
			key.extend(words.iter().map(|&word| word as u8));
			key.extend_from_slice(payload);
			Some(key)
		} else {
			None
		};
		let mut connections = Vec::new();
		let mut failure_handler = None;
		let records = &configuration[connections_offset..configuration.len() - 6];
		connections
			.try_reserve_exact(records.len() / CONNECTION_BYTES)
			.map_err(|_| "out of memory")?;
		for record in records.as_chunks::<CONNECTION_BYTES>().0 {
			let connection = Self::decode_connection(record).ok_or("invalid connection")?;
			if connection.event == crate::application::ComponentConnection::INITIALIZATION_FAILURE {
				failure_handler = Some(connection.handler);
			} else {
				connections.push(connection);
			}
		}

		if configuration_size == 0 {
			configuration = Vec::new();
		} else {
			configuration.truncate(configuration_size);
		}
		Ok(VmDescription {
			component,
			configuration,
			key,
			connections,
			failure_handler,
		})
	}

	fn finish_descriptions(&mut self) -> Result<Vec<VmDescription>, &'static str> {
		let handles = self.finish_list(&[ScalarType::ComponentDescription])?;
		let mut descriptions = Vec::new();
		descriptions
			.try_reserve_exact(handles.len())
			.map_err(|_| "out of memory")?;
		for handle in handles {
			descriptions.push(self.take_description(handle)?);
		}
		Ok(descriptions)
	}

	fn finish_list(&mut self, layout: &[ScalarType]) -> Result<Vec<u64>, &'static str> {
		let [bits] = self.stack.as_slice() else {
			return Err("invalid list result");
		};
		let handle = ObjectHandle::from_bits(*bits);
		let limit = self.limits.stack_values;
		let store = self.objects();
		let count = PackedList::len(store, handle, TEMP_OWNER, layout)
			.map_err(ObjectStoreError::message)?;
		let total = count
			.checked_mul(layout.len())
			.filter(|&words| words <= limit)
			.ok_or("list result limit exceeded")?;
		let mut words = Vec::new();
		words
			.try_reserve_exact(total)
			.map_err(|_| "out of memory")?;
		words.resize(total, 0);
		for (index, value) in words.chunks_exact_mut(layout.len()).enumerate() {
			PackedList::get(store, handle, TEMP_OWNER, layout, index, value)
				.map_err(ObjectStoreError::message)?;
		}

		Ok(words)
	}

	fn run_loop(&mut self) -> Result<(), ExecutionError> {
		while let Some(frame) = self.frames.last().copied() {
			let fault = |message| ExecutionError {
				function_index: frame.function,
				offset: frame.pc,
				message,
			};

			if self.limits.instructions == 0 {
				return Err(fault("instruction limit exceeded"));
			}

			self.limits.instructions -= 1;
			let code = self
				.program
				.function(frame.function)
				.expect("verified function index")
				.code();

			if frame.pc == code.len() {
				return Err(fault("execution fell through the function"));
			}

			let (instruction, next) = Instruction::decode(code, frame.pc).map_err(fault)?;
			self.frames.last_mut().expect("active frame").pc = next;
			self.step(frame, instruction).map_err(fault)?;
		}

		Ok(())
	}

	fn describe_owned(
		&mut self,
		frame: Frame,
		component_index: usize,
		key_index: Option<usize>,
	) -> Result<(), &'static str> {
		let component = self
			.program
			.component(component_index)
			.ok_or("invalid configured component")?;
		let key_words = if let Some(index) = key_index {
			self.program
				.key_layout(index)
				.ok_or("invalid key layout")?
				.1
		} else {
			&[]
		};
		let count = component.configuration_count() + key_words.len();
		let base = self
			.stack
			.len()
			.checked_sub(count)
			.filter(|base| *base >= frame.stack_base)
			.ok_or("operand stack underflow")?;
		let configuration_size = component.configuration_size();
		let key_size: usize = key_words.iter().map(|word| word.storage_width()).sum();
		let suffix = configuration_size + key_size;
		let store = self
			.context
			.as_mut()
			.map_or(&mut self.temporary, NativeContext::objects);
		let handle = store
			.allocate(TEMP_OWNER, DESCRIPTION_LAYOUT, suffix + 6)
			.map_err(ObjectStoreError::message)?;
		let bytes = store
			.write(handle, TEMP_OWNER, DESCRIPTION_LAYOUT)
			.map_err(ObjectStoreError::message)?;
		let (configuration, key_values) =
			self.stack[base..].split_at(component.configuration_count());
		for (field, &value) in configuration.iter().enumerate() {
			component.write_configuration(&mut bytes[..configuration_size], field, value)?;
		}
		let mut offset = configuration_size;
		for (&word, &value) in key_words.iter().zip(key_values) {
			let end = offset + word.storage_width();
			word.write_packed(&mut bytes[offset..end], value)?;
			offset = end;
		}
		bytes[suffix + 2..suffix + 4].copy_from_slice(
			&key_index
				.map_or(u16::MAX, |index| index as u16)
				.to_le_bytes(),
		);
		bytes[suffix + 4..].copy_from_slice(&(component_index as u16).to_le_bytes());
		self.stack.truncate(base);
		self.push(handle.bits())
	}

	fn connect_description(
		&mut self,
		frame: Frame,
		component: usize,
		event: usize,
		handler: usize,
		access: PayloadAccess,
	) -> Result<(), &'static str> {
		let rank = self.pop(frame.stack_base)?;
		if !ScalarType::I32.valid_bits(rank)
			|| (event
				== usize::from(crate::application::ComponentConnection::INITIALIZATION_FAILURE)
				&& rank != 0)
		{
			return Err("invalid event connection rank");
		}
		let value = self.pop(frame.stack_base)?;
		let owner = self
			.context
			.as_ref()
			.ok_or("event connection requires a component")?
			.component();

		let (handle, footer, count) =
			if let Some(index) = self.program.component_description_index(value) {
				if index != component || !self.description_valid(value) {
					return Err("invalid event connection receiver");
				}
				let handle = self
					.objects()
					.allocate(TEMP_OWNER, DESCRIPTION_LAYOUT, CONNECTION_BYTES + 6)
					.map_err(ObjectStoreError::message)?;
				let bytes = self
					.objects()
					.write(handle, TEMP_OWNER, DESCRIPTION_LAYOUT)
					.map_err(ObjectStoreError::message)?;
				bytes[CONNECTION_BYTES + 2..CONNECTION_BYTES + 4]
					.copy_from_slice(&u16::MAX.to_le_bytes());
				bytes[CONNECTION_BYTES + 4..CONNECTION_BYTES + 6]
					.copy_from_slice(&(component as u16).to_le_bytes());
				(handle, 0, 0u16)
			} else {
				let handle = ObjectHandle::from_bits(value);
				let store = self
					.context
					.as_ref()
					.map_or(&self.temporary, NativeContext::objects_ref);
				let bytes = store
					.read(handle, TEMP_OWNER, DESCRIPTION_LAYOUT)
					.map_err(ObjectStoreError::message)?;
				let (index, _, _, connections) = self
					.description_parts(bytes)
					.ok_or("invalid component description")?;
				let footer = bytes.len() - 6;
				let count = u16::from_le_bytes(
					bytes[footer..footer + 2]
						.try_into()
						.map_err(|_| "invalid event connections")?,
				);
				if index != component
					|| bytes[connections..footer]
						.as_chunks::<CONNECTION_BYTES>()
						.0
						.iter()
						.any(|record| {
							record[..2] == (event as u16).to_le_bytes()
								&& (event == usize::from(crate::application::ComponentConnection::INITIALIZATION_FAILURE)
									|| (record[2..4] == (handler as u16).to_le_bytes()
										&& record[8..16] == owner.to_le_bytes()))
						}) {
					return Err("invalid or duplicate event connection");
				}
				let size = bytes
					.len()
					.checked_add(CONNECTION_BYTES)
					.ok_or("event connection limit exceeded")?;
				self.objects()
					.resize(handle, TEMP_OWNER, DESCRIPTION_LAYOUT, size)
					.map_err(ObjectStoreError::message)?;
				self.objects()
					.write(handle, TEMP_OWNER, DESCRIPTION_LAYOUT)
					.map_err(ObjectStoreError::message)?
					.copy_within(footer..footer + 6, footer + CONNECTION_BYTES);
				(handle, footer, count)
			};

		let bytes = self
			.objects()
			.write(handle, TEMP_OWNER, DESCRIPTION_LAYOUT)
			.map_err(ObjectStoreError::message)?;
		let count = count
			.checked_add(1)
			.ok_or("event connection limit exceeded")?;
		bytes[footer..footer + 2].copy_from_slice(&(event as u16).to_le_bytes());
		bytes[footer + 2..footer + 4].copy_from_slice(&(handler as u16).to_le_bytes());
		bytes[footer + 4..footer + 8].copy_from_slice(&(rank as i32).to_le_bytes());
		bytes[footer + 8..footer + 16].copy_from_slice(&owner.to_le_bytes());
		bytes[footer + 16] = access as u8;
		bytes[footer + CONNECTION_BYTES..footer + CONNECTION_BYTES + 2]
			.copy_from_slice(&count.to_le_bytes());
		self.push(handle.bits())
	}

	fn step(&mut self, frame: Frame, instruction: Instruction) -> Result<(), &'static str> {
		let function = &self
			.program
			.function(frame.function)
			.expect("verified function index");

		match instruction {
			Instruction::PushConstant(_, bits) => self.push(bits)?,
			Instruction::StringNew { start, length } => {
				let text = core::str::from_utf8(&function.code()[start..start + length])
					.map_err(|_| "invalid UTF-8 string")?;
				let handle = PackedString::allocate(self.objects(), TEMP_OWNER, text)
					.map_err(ObjectStoreError::message)?;
				self.push(handle.bits())?;
			},
			Instruction::StringRelease => {
				let handle = ObjectHandle::from_bits(self.pop(frame.stack_base)?);
				let owner = self.object_owner(handle, PayloadAccess::Move)?;
				PackedString::release(self.objects(), handle, owner)
					.map_err(ObjectStoreError::message)?;
			},
			Instruction::StringClone => {
				let handle = ObjectHandle::from_bits(self.pop(frame.stack_base)?);
				let owner = self.object_owner(handle, PayloadAccess::Read)?;
				let copy = PackedString::clone_value(self.objects(), handle, owner, TEMP_OWNER)
					.map_err(ObjectStoreError::message)?;
				self.push(copy.bits())?;
			},
			Instruction::StringByteLength => {
				let handle = ObjectHandle::from_bits(self.pop(frame.stack_base)?);
				let owner = self.object_owner(handle, PayloadAccess::Read)?;
				let length = PackedString::byte_length(self.objects(), handle, owner)
					.map_err(ObjectStoreError::message)?;
				self.push(u64::from(
					u32::try_from(length).map_err(|_| "string length exceeded")?,
				))?;
			},
			Instruction::StringEqual(invert) => {
				let right = ObjectHandle::from_bits(self.pop(frame.stack_base)?);
				let left = ObjectHandle::from_bits(self.pop(frame.stack_base)?);
				let right_owner = self.object_owner(right, PayloadAccess::Read)?;
				let left_owner = self.object_owner(left, PayloadAccess::Read)?;
				let equal =
					PackedString::equals(self.objects(), left, left_owner, right, right_owner)
						.map_err(ObjectStoreError::message)?
						^ invert;
				self.push(u64::from(equal))?;
			},
			Instruction::ListNew(index) => {
				let program = self.program;
				let layout = program.list_layout(index).ok_or("invalid list layout")?;
				let handle = PackedList::allocate(self.objects(), TEMP_OWNER, layout)
					.map_err(ObjectStoreError::message)?;
				self.push(handle.bits())?;
			},
			Instruction::ListAppend(index) => {
				let layout = self
					.program
					.list_layout(index)
					.ok_or("invalid list layout")?;
				let base = self
					.stack
					.len()
					.checked_sub(layout.len() + 1)
					.filter(|&base| base >= frame.stack_base)
					.ok_or("operand stack underflow")?;
				let handle = ObjectHandle::from_bits(self.stack[base]);
				let owner = self.object_owner(handle, PayloadAccess::Mutable)?;
				let words = &self.stack[base + 1..];
				if layout.iter().zip(words).any(|(&kind, &value)| {
					kind == ScalarType::ComponentDescription && !self.description_valid(value)
				}) {
					return Err("invalid component description");
				}
				let store = self
					.context
					.as_mut()
					.map_or(&mut self.temporary, NativeContext::objects);
				PackedList::append(store, handle, owner, layout, words)
					.map_err(ObjectStoreError::message)?;
				self.stack.truncate(base);
			},
			Instruction::ListLength(index) => {
				let program = self.program;
				let layout = program.list_layout(index).ok_or("invalid list layout")?;
				let handle = ObjectHandle::from_bits(self.pop(frame.stack_base)?);
				let owner = self.object_owner(handle, PayloadAccess::Read)?;
				let count = PackedList::len(self.objects(), handle, owner, layout)
					.map_err(ObjectStoreError::message)?;
				self.push(u64::from(
					u32::try_from(count).map_err(|_| "list length exceeded")?,
				))?;
			},
			Instruction::ListGet(index) => {
				let layout = self
					.program
					.list_layout(index)
					.ok_or("invalid list layout")?;
				let item = u32::try_from(self.pop(frame.stack_base)?)
					.map_err(|_| "invalid list index")? as usize;
				let handle = ObjectHandle::from_bits(self.pop(frame.stack_base)?);
				let owner = self.object_owner(handle, PayloadAccess::Read)?;
				let start = self.stack.len();
				let end = start
					.checked_add(layout.len())
					.filter(|&end| end <= self.limits.stack_values)
					.ok_or("operand stack limit exceeded")?;
				self.stack
					.try_reserve(layout.len())
					.map_err(|_| "out of memory")?;
				self.stack.resize(end, 0);
				let store = self
					.context
					.as_mut()
					.map_or(&mut self.temporary, NativeContext::objects);
				PackedList::get(
					store,
					handle,
					owner,
					layout,
					item,
					&mut self.stack[start..end],
				)
				.map_err(ObjectStoreError::message)?;
			},
			Instruction::ListRelease(index) => {
				let program = self.program;
				let layout = program.list_layout(index).ok_or("invalid list layout")?;
				let handle = ObjectHandle::from_bits(self.pop(frame.stack_base)?);
				self.object_owner(handle, PayloadAccess::Move)?;
				if layout == [ScalarType::ComponentDescription] {
					let count = PackedList::len(self.objects(), handle, TEMP_OWNER, layout)
						.map_err(ObjectStoreError::message)?;
					for index in 0..count {
						let mut value = [0];
						PackedList::get(
							self.objects(),
							handle,
							TEMP_OWNER,
							layout,
							index,
							&mut value,
						)
						.map_err(ObjectStoreError::message)?;
						self.release_description(value[0])?;
					}
				}
				PackedList::release(self.objects(), handle, TEMP_OWNER, layout)
					.map_err(ObjectStoreError::message)?;
			},
			Instruction::ReleaseDescription => {
				let value = self.pop(frame.stack_base)?;
				self.release_description(value)?;
			},
			Instruction::TimerDeadline => {},
			Instruction::DescribeComponent(index) | Instruction::BindCallback(index) => {
				self.push(index as u64 + 1)?
			},
			Instruction::DescribeConfigured(index) => self.describe_owned(frame, index, None)?,
			Instruction::ScheduleJob {
				target,
				completions,
				count,
				owned,
				scheduled,
			} => {
				let binding = self
					.program
					.function(target)
					.and_then(|function| function.native())
					.ok_or("invalid native job")?;
				let base = self
					.stack
					.len()
					.checked_sub(binding.parameters.len() + 1 + count + usize::from(scheduled))
					.filter(|base| *base >= frame.stack_base)
					.ok_or("operand stack underflow")?;
				let context = self
					.context
					.as_mut()
					.ok_or("job scheduling requires component")?;
				let rank_index = base + binding.parameters.len();
				let width = if owned { 3 } else { 2 };
				let (request, ranks) = self.stack.split_at_mut(rank_index);
				let status = context.schedule_job(
					binding,
					&function.code()[completions..completions + count * width],
					(ranks[0] as i32, scheduled.then(|| ranks[1])),
					&mut request[base..],
					&ranks[1 + usize::from(scheduled)..],
					self.limits.stack_values,
				)?;
				let mut handles = 0;
				if owned {
					for (index, ty) in binding.parameters.iter().enumerate() {
						if ty.is_owned_handle_slot() {
							self.stack[base + handles] = self.stack[base + index];
							handles += 1;
						}
					}
				}
				self.stack.truncate(base + handles);
				self.push(u64::from(status))?;
			},
			Instruction::EmitEvent(event) | Instruction::EmitOwnedEvent(event) => {
				let component = function
					.component()
					.ok_or("event emission requires component")?;
				let (_, layout) = self
					.program
					.event_layout(component, event)
					.ok_or("invalid event payload")?;
				let base = self
					.stack
					.len()
					.checked_sub(layout.len())
					.filter(|base| *base >= frame.stack_base)
					.ok_or("operand stack underflow")?;
				let words = &self.stack[base..];
				for (&ty, &bits) in layout.iter().zip(words) {
					if !ScalarType::try_from(ty)?.valid_bits(bits) {
						return Err("invalid event payload");
					}
				}

				let context = self
					.context
					.as_mut()
					.ok_or("event emission requires component")?;
				let status = if matches!(instruction, Instruction::EmitOwnedEvent(_)) {
					let status =
						context.emit_owned_event(event as u16, layout, &mut self.stack[base..])?;
					let mut handles = 0;
					for (index, &raw) in layout.iter().enumerate() {
						if ScalarType::try_from(raw)?.is_owned_handle_slot() {
							self.stack[base + handles] = self.stack[base + index];
							handles += 1;
						}
					}

					self.stack.truncate(base + handles);
					status
				} else {
					let status = context.emit_event(event as u16, words)?;
					self.stack.truncate(base);
					status
				};
				self.push(u64::from(status))?;
			},
			Instruction::ConnectEvent {
				component,
				event,
				handler,
				access,
			} => self.connect_description(frame, component, event, handler, access)?,
			Instruction::DescribeKeyed { component, key } => {
				self.describe_owned(frame, component, Some(key))?
			},
			Instruction::ReadDescriptionConfiguration { component, field } => {
				let value = self.pop(frame.stack_base)?;
				let layout = self
					.program
					.component(component)
					.ok_or("invalid description component")?;
				let store = self
					.context
					.as_ref()
					.map_or(&self.temporary, NativeContext::objects_ref);
				let bytes = store
					.read(
						ObjectHandle::from_bits(value),
						TEMP_OWNER,
						DESCRIPTION_LAYOUT,
					)
					.map_err(ObjectStoreError::message)?;
				let (actual, _, configuration_size, _) = self
					.description_parts(bytes)
					.ok_or("invalid component description")?;
				if actual != component {
					return Err("description type mismatch");
				}
				let bits = layout.read_configuration(&bytes[..configuration_size], field)?;
				self.push(bits)?;
			},
			Instruction::LoadConfiguration(index) => {
				let component = function
					.component()
					.and_then(|id| self.program.component(id))
					.ok_or("configuration requires component")?;
				let configuration = self
					.context
					.as_ref()
					.ok_or("configuration requires live component")?
					.description();
				let value = component.read_configuration(configuration, index)?;
				self.push(value)?;
			},
			Instruction::EntryPoint
			| Instruction::DebugCallable
			| Instruction::ReleaseEntryPoint
			| Instruction::MayBlock
			| Instruction::Initialize
			| Instruction::ConfigurationChanged
			| Instruction::ChildDescriptions => {},
			Instruction::IndexedCopy {
				array,
				element,
				index,
				length,
				width,
				access,
			} => {
				function.indexed_copy(
					&mut self.locals[frame.local_base..],
					(array, length),
					(element, width),
					index,
					access,
				)?;
			},

			Instruction::CopyPacked {
				target,
				target_offset,
				source,
				source_offset,
				count,
			} => function.copy_packed(
				&mut self.locals[frame.local_base..],
				(target, target_offset),
				(source, source_offset),
				count,
			)?,
			Instruction::LoadLocal(index) => {
				self.push(function.read_slot(&self.locals[frame.local_base..], index)?)?
			},
			Instruction::StoreLocal(index) => {
				let value = self.pop(frame.stack_base)?;
				function.write_slot(&mut self.locals[frame.local_base..], index, value)?;
			},
			Instruction::LoadField(index) => {
				let (component, state) = self.instance.as_ref().ok_or("invalid component field")?;
				let layout = self
					.program
					.component(*component)
					.ok_or("invalid component type")?;
				let value = layout.read_field(state, index)?;
				self.push(value)?;
			},
			Instruction::StoreField(index) => {
				if self.describing {
					return Err("child descriptions cannot mutate component state");
				}
				let value = self.pop(frame.stack_base)?;
				let (component, state) = self.instance.as_mut().ok_or("invalid component field")?;
				let layout = self
					.program
					.component(*component)
					.ok_or("invalid component type")?;
				layout.write_field(state, index, value)?;
			},
			Instruction::Convert(from, to) => {
				let value = self.pop(frame.stack_base)?;
				self.push(from.convert(to, value)?)?;
			},

			Instruction::Binary(operator, ty) => {
				let right = self.pop(frame.stack_base)?;
				let left = self.pop(frame.stack_base)?;
				self.push(ty.eval(operator, left, right)?)?;
			},

			Instruction::Call(index) => self.enter(index, frame.stack_base)?,
			Instruction::Jump(target) => self.frames.last_mut().expect("active frame").pc = target,
			Instruction::BranchFalse(target) => match self.pop(frame.stack_base)? {
				0 => self.frames.last_mut().expect("active frame").pc = target,
				1 => {},
				_ => return Err("invalid branch condition"),
			},

			Instruction::Return | Instruction::ReturnVoid => {
				let layout = function.return_layout();
				let words = &self.stack[frame.stack_base..];
				if words.len() != layout.len()
					|| !words
						.iter()
						.zip(layout.words())
						.all(|(&bits, ty)| ty.valid_bits(bits))
				{
					return Err("invalid return value");
				}

				self.locals.truncate(frame.local_base);
				self.frames.pop();
			},
		}

		Ok(())
	}
}
