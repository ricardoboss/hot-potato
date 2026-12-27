use hotpotato_vm::{ExecutionLimits, Program, execute};

const IMAGE: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/Fibonacci.hpbc"));

fn main() {
	esp_idf_sys::link_patches();

	let program = Program::load(IMAGE).expect("Invalid test image");
	let (index, _) = program
		.functions()
		.iter()
		.enumerate()
		.find(|(_, function)| function.name() == "Fibonacci")
		.expect("Fibonacci not found");
	let value =
		execute(&program, index, &[10], ExecutionLimits::default()).expect("Fibonacci failed");
	assert_eq!(value, Some(55));
	println!("Fibonacci(10) = 55");
}
