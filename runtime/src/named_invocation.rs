use crate::{ExecutionError, ExecutionLimits, Program, ScalarType, execute};
use alloc::{format, string::String, vec::Vec};

pub(crate) struct NamedInvocation {
	pub index: usize,
	pub arguments: Vec<u64>,
}

impl NamedInvocation {
	pub(crate) fn parse(program: &Program<'_>, request: &str) -> Result<Self, String> {
		let mut fields = request.split('\0');
		let name = fields.next().ok_or("missing function")?;
		let (index, function) = program
			.functions()
			.enumerate()
			.find(|(_, function)| function.name() == name)
			.ok_or("function not found")?;
		if function.return_layout().scalar_type().is_none() {
			return Err("multi-word results cannot be displayed by named invocation yet".into());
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
			) {
				return Err("component descriptions cannot be invocation arguments".into());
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

	pub(crate) fn format_result(
		&self,
		program: &Program<'_>,
		value: Option<u64>,
	) -> Result<String, String> {
		let function = &program
			.function(self.index)
			.expect("verified function index");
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
					return Err(
						"opaque runtime values are not available through named invocation".into(),
					);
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
	let result = execute(
		&program,
		invocation.index,
		&invocation.arguments,
		ExecutionLimits::default(),
	)
	.map_err(|error| format_fault(&program, error))?;
	invocation.format_result(&program, result)
}
