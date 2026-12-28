use hotpotato_vm::{ExecutionLimits, Program, ScalarType, execute, execute_words};

fn image(returns: &[u8], code: &[u8]) -> Vec<u8> {
	let mut bytes = b"HPBC\x01\x00\x02\x00".to_vec();
	function(&mut bytes, b"Pair", returns, &[], code);
	function(
		&mut bytes,
		b"Read",
		&[9],
		&[9, 1],
		&[6, 0, 0, 3, 1, 0, 3, 0, 0, 2, 0, 0, 9],
	);
	bytes.extend_from_slice(&[0, 0]);
	bytes
}

fn function(bytes: &mut Vec<u8>, name: &[u8], returns: &[u8], slots: &[u8], code: &[u8]) {
	bytes.extend_from_slice(&(name.len() as u16).to_le_bytes());
	bytes.extend_from_slice(name);
	bytes.extend_from_slice(returns);
	bytes.extend_from_slice(&[0, 0]);
	bytes.extend_from_slice(&(slots.len() as u16).to_le_bytes());
	bytes.extend_from_slice(slots);
	bytes.extend_from_slice(&(code.len() as u32).to_le_bytes());
	bytes.extend_from_slice(code);
}

const PAIR: [u8; 21] = [
	1, 9, 42, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 9,
];

#[test]
fn copies_inline_words_across_call_boundaries() {
	let program = Program::load_owned(image(&[255, 2, 0, 9, 1], &PAIR)).unwrap();
	let pair = program.function(0).unwrap();
	assert_eq!(
		pair.return_layout().words().collect::<Vec<_>>(),
		[ScalarType::U64, ScalarType::Bool]
	);
	assert_eq!(
		execute_words(&program, 0, &[], ExecutionLimits::default()).unwrap(),
		[42, 1]
	);
	assert_eq!(
		execute(&program, 1, &[], ExecutionLimits::default()),
		Ok(Some(42))
	);
	assert!(execute(&program, 0, &[], ExecutionLimits::default()).is_err());
}

#[test]
fn rejects_mismatched_and_invalid_return_layouts() {
	for returns in [
		&[255, 2, 0, 1, 9][..],
		&[255, 2, 0, 9, 0],
		&[255, 1, 0, 9],
		&[255, 3, 0, 9, 1, 9],
	] {
		assert!(Program::load_owned(image(returns, &PAIR)).is_err());
	}
	let mut bad = PAIR;
	bad[20] = 10;
	assert!(Program::load_owned(image(&[255, 2, 0, 9, 1], &bad)).is_err());
}
