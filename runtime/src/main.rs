use std::{env, fs, process::ExitCode};

use hotpotato_vm::invoke_local;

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
	let request = std::iter::once(name)
		.chain(arguments)
		.collect::<Vec<_>>()
		.join("\0");
	let result = invoke_local(&bytes, &request)?;
	if !result.is_empty() {
		println!("{result}");
	}

	Ok(())
}
