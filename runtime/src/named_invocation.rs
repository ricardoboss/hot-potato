use crate::{ExecutionError, ExecutionLimits, Program, ScalarType, vm::execute_debug};
use alloc::{format, string::String, vec::Vec};

pub(crate) struct NamedInvocation {
	pub index: usize,
	pub arguments: Vec<u64>,
}

impl NamedInvocation {
	pub(crate) fn parse(program: &Program<'_>, request: &str) -> Result<Self, String> {
		let mut fields = request.split('\0');
		let name = fields.next().ok_or("missing function")?;
		let mut matches = program.functions().enumerate().filter(|(_, function)| {
			let actual = function.name();
			actual == name
				|| (function.component().is_some()
					&& function.is_debug_callable()
					&& (actual.starts_with("$private:") || actual.starts_with("$internal:"))
					&& actual
						.rsplit_once(':')
						.is_some_and(|(_, source)| source == name))
		});
		let (index, function) = matches.next().ok_or("function not found")?;
		if matches.next().is_some() {
			return Err(format!("ambiguous function '{name}'"));
		}
		if program.debug_result_type(index).is_none()
			&& !function.return_layout().scalar_type().is_some_and(|ty| {
				ty.is_integer()
					|| matches!(
						ty,
						ScalarType::Bool | ScalarType::Void | ScalarType::ComponentDescription
					)
			}) {
			return Err("return type is not available for named invocation".into());
		}
		let mut arguments = Vec::new();
		arguments
			.try_reserve_exact(function.parameter_count())
			.map_err(|_| "out of memory")?;
		for (index, field) in fields.enumerate() {
			let ty = function
				.slot_type(index)
				.filter(|_| index < function.parameter_count())
				.ok_or("invalid argument count")?;
			if matches!(
				ty,
				ScalarType::ComponentDescription
					| ScalarType::TimerTick
					| ScalarType::TimerHandle
					| ScalarType::EventHandle
					| ScalarType::TimerCallback
			) || ty.is_owned_handle_slot()
			{
				return Err("opaque runtime values cannot be invocation arguments".into());
			}
			let value = if ty.is_signed() {
				field.parse::<i64>().map(|value| value as u64)
			} else {
				field.parse::<u64>()
			};
			arguments.push(value.map_err(|_| "invalid argument")?);
		}
		Ok(Self { index, arguments })
	}

	pub(crate) fn format_scalar(
		program: &Program<'_>,
		index: usize,
		value: Option<u64>,
	) -> Result<String, &'static str> {
		let function = &program.function(index).expect("verified function index");
		Ok(match value {
			None => String::new(),
			Some(bits) => match function
				.return_layout()
				.scalar_type()
				.ok_or("invalid scalar return")?
			{
				ScalarType::Bool => format!("{}", bits != 0),
				ScalarType::ComponentDescription => {
					let index = program
						.component_description_index(bits)
						.ok_or("invalid component description")?;
					program
						.component(index)
						.expect("verified component index")
						.name()
						.into()
				},
				ScalarType::TimerHandle
				| ScalarType::EventHandle
				| ScalarType::TimerCallback
				| ScalarType::TimerTick => {
					return Err("opaque runtime values are not available through named invocation");
				},
				ty if ty.is_signed() => format!("{}", bits as i64),
				_ => format!("{bits}"),
			},
		})
	}
}

pub(crate) fn format_fault(program: &Program<'_>, error: ExecutionError) -> String {
	let name = program
		.function(error.function_index)
		.expect("verified function index")
		.name();
	format!("{name} +{}: {}", error.offset, error.message)
}

/// Execute a named function in a local test or playground, without activating a device application.
pub fn invoke_local(image: &[u8], request: &str) -> Result<String, String> {
	let program = Program::load(image)?;
	let invocation = NamedInvocation::parse(&program, request)?;
	execute_debug(
		&program,
		invocation.index,
		&invocation.arguments,
		ExecutionLimits::default(),
		None,
	)
	.map_err(|error| format_fault(&program, error))?
	.map_err(String::from)
}
