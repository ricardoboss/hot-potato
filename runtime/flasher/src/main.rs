mod board;
mod firmware;
mod progress;
mod warnings;

use anyhow::{Result, bail};
use std::path::Path;

fn main() -> std::process::ExitCode {
	match run() {
		Ok(()) => std::process::ExitCode::SUCCESS,
		Err(error) => {
			eprintln!("Error: {error:#}");

			std::process::ExitCode::FAILURE
		},
	}
}

fn run() -> Result<()> {
	let arguments: Vec<_> = std::env::args().skip(1).collect();

	match arguments.as_slice() {
		[command] if command == "--version" => {
			println!(
				"{}",
				option_env!("HOT_POTATO_BUILD_VERSION")
					.unwrap_or(include_str!("../../../VERSION"))
					.trim()
			);

			Ok(())
		},
		[command] if command == "list" => board::list(),
		[command, output] if command == "partition-table" => {
			firmware::write_partition_table(Path::new(output))
		},
		[command, directory] if command == "validate" => {
			firmware::validate_bundle(Path::new(directory))
		},
		[command, port, directory] if command == "flash" => {
			firmware::flash(port, Path::new(directory))
		},
		[] => {
			print_help();

			Ok(())
		},
		[command] if command == "--help" || command == "-h" => {
			print_help();

			Ok(())
		},
		_ => bail!("Usage: hotpotato-flasher list | flash PORT FIRMWARE_DIR"),
	}
}

fn print_help() {
	println!("Usage: hotpotato-flasher list | flash PORT FIRMWARE_DIR");
	println!("list: List USB serial devices without opening their ports.");
	println!("flash: Install the classic ESP32 runtime on the selected port.");
}
