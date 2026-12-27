use hotpotato_vm::{ExecutionLimits, Program, execute};

const IMAGE: [u8; 31] = [
	b'H', b'P', b'B', b'C', 1, 0, 1, 0, 1, 0, b'F', 8, 0, 0, 0, 0, 11, 0, 0, 0, 1, 8, 42, 0, 0, 0,
	0, 0, 0, 0, 9,
];

#[test]
fn loads_and_executes() {
	let program = Program::load(&IMAGE).unwrap();

	assert_eq!(
		execute(&program, 0, &[], ExecutionLimits::default()),
		Ok(Some(42))
	);
}

#[test]
fn rejects_malformed_bytecode() {
	for end in 0..IMAGE.len() {
		assert!(Program::load(&IMAGE[..end]).is_err());
	}

	let mut corrupt = IMAGE;
	corrupt[20] = 255;
	assert!(Program::load(&corrupt).is_err());
	corrupt = IMAGE;
	corrupt[20..25].copy_from_slice(&[7, 1, 0, 0, 0]);
	assert!(Program::load(&corrupt).is_err());
}

#[test]
fn instruction_budget() {
	let program = Program::load(&IMAGE).unwrap();

	let limits = ExecutionLimits {
		instructions: 1,
		..ExecutionLimits::default()
	};

	assert_eq!(
		execute(&program, 0, &[], limits).unwrap_err().message,
		"instruction limit exceeded"
	);
}
