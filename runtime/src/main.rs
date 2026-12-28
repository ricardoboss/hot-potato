use std::{env, fs, process::ExitCode};

use hotpotato_vm::{ExecutionLimits, Program, ScalarType, execute};

fn main() -> ExitCode {
	match run() {
		Ok(()) => ExitCode::SUCCESS,

		Err(error) => {
			eprintln!("{error}");

			ExitCode::FAILURE
		},
	}
}

fn run() -> Result<(), String> {
	let mut arguments = env::args().skip(1);
	let file = arguments
		.next()
		.ok_or("Usage: hotpotato-vm <image.hpbc> <function> [arguments...]")?;
	if file == "--version" {
		println!("{}", hotpotato_vm::product_version());

		return Ok(());
	}

	let name = arguments.next().ok_or("Function name is required")?;
	let bytes = fs::read(file).map_err(|error| error.to_string())?;
	let image = Program::load(&bytes)?;
	let (index, function) = image
		.functions()
		.enumerate()
		.find(|(_, candidate)| candidate.name() == name)
		.ok_or("Function not found")?;

	let values = arguments
		.enumerate()
		.map(|(index, argument)| {
			let ty = function
				.slot_type(index)
				.filter(|_| index < function.parameter_count())
				.ok_or("invalid argument count")?;

			if matches!(ty, ScalarType::ComponentDescription | ScalarType::TimerTick) {
				return Err("component descriptions cannot be invocation arguments".to_string());
			}
			let value = if ty.is_signed() {
				argument.parse::<i64>().map(|value| value as u64)
			} else {
				argument.parse::<u64>()
			};

			value.map_err(|_| format!("Invalid argument: {argument}"))
		})
		.collect::<Result<Vec<_>, _>>()?;

	let result = execute(&image, index, &values, ExecutionLimits::default()).map_err(|error| {
		let name = image
			.function(error.function_index)
			.map_or("<unknown>", |function| function.name());

		format!("{name} +{}: {}", error.offset, error.message)
	})?;

	if let Some(bits) = result {
		match function
			.return_layout()
			.scalar_type()
			.ok_or("invalid scalar return")?
		{
			ScalarType::Bool => println!("{}", bits != 0),
			ScalarType::ComponentDescription => {
				let index = image
					.component_description_index(bits)
					.ok_or("invalid component description")?;
				println!(
					"{}",
					image
						.component(index)
						.expect("verified component index")
						.name()
				);
			},
			ty if ty.is_signed() => println!("{}", bits as i64),
			_ => println!("{bits}"),
		}
	}

	Ok(())
}
