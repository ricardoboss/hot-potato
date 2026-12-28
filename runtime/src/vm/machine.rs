use alloc::vec::Vec;

use crate::{NativeContext, Program, ScalarType, instruction::Instruction};

use super::{ExecutionError, ExecutionLimits, frame::Frame};

struct Machine<'a, 'image, 'state, 'services> {
	program: &'a Program<'image>,
	limits: ExecutionLimits,
	stack: Vec<u64>,
	locals: Vec<u8>,
	frames: Vec<Frame>,
	instance: Option<(usize, &'state mut [u8])>,
	context: Option<NativeContext<'services>>,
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
	execute_with_state(program, function_index, arguments, limits, None, None)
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
	execute_with_state(
		program,
		function_index,
		arguments,
		limits,
		Some((component, state)),
		context,
	)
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

fn execute_with_state(
	program: &Program<'_>,
	function_index: usize,
	arguments: &[u64],
	limits: ExecutionLimits,
	instance: Option<(usize, &mut [u8])>,
	context: Option<NativeContext<'_>>,
) -> Result<Vec<u64>, ExecutionError> {
	let mut machine = Machine {
		program,
		limits,
		stack: Vec::new(),
		locals: Vec::new(),
		frames: Vec::new(),
		instance,
		context,
	};

	let start_error = |message| ExecutionError {
		function_index,
		offset: 0,
		message,
	};

	let function = program
		.function(function_index)
		.ok_or_else(|| start_error("invalid function index"))?;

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
	machine.enter(function_index, 0).map_err(start_error)?;

	machine.run()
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
			let args = &self.stack[stack_base..];
			if args
				.iter()
				.zip(native.parameters)
				.any(|(&bits, &ty)| !ty.valid_bits(bits))
			{
				return Err("invalid native argument");
			}
			let context = if native.contextual {
				Some(
					self.context
						.as_mut()
						.ok_or("native function requires an active component")?,
				)
			} else {
				None
			};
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
			(native.invoke)(context, &args[stack_base..], results)?;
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
					&& (ty != ScalarType::ComponentDescription
						|| self.program.component_description_index(value).is_some())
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

	fn run(mut self) -> Result<Vec<u64>, ExecutionError> {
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

		Ok(self.stack)
	}

	fn step(&mut self, frame: Frame, instruction: Instruction) -> Result<(), &'static str> {
		let function = &self
			.program
			.function(frame.function)
			.expect("verified function index");

		match instruction {
			Instruction::PushConstant(_, bits) => self.push(bits)?,
			Instruction::TimerDeadline => {},
			Instruction::DescribeComponent(index) | Instruction::BindCallback(index) => {
				self.push(index as u64 + 1)?
			},
			Instruction::EntryPoint
			| Instruction::DebugCallable
			| Instruction::ReleaseEntryPoint
			| Instruction::NonBlocking
			| Instruction::Initialize => {},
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
