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

#[test]
fn packed_locals_preserve_width_and_signed_values() {
	let mut bytes = b"HPBC\x01\x00\x01\x00".to_vec();
	bytes.extend_from_slice(&[1, 0, b'F', 3, 4, 0, 4, 0, 6, 3, 1, 9]);
	bytes.extend_from_slice(&4u32.to_le_bytes());
	bytes.extend_from_slice(&[2, 1, 0, 9, 0, 0]);
	let program = Program::load_owned(bytes).unwrap();
	assert_eq!(program.function(0).unwrap().local_storage_size(), 12);
	let arguments = [255, (-42i64) as u64, 1, u64::MAX];
	assert_eq!(
		execute(
			&program,
			0,
			&arguments,
			ExecutionLimits {
				local_bytes: 12,
				..ExecutionLimits::default()
			}
		),
		Ok(Some((-42i64) as u64))
	);
	let error = execute(
		&program,
		0,
		&arguments,
		ExecutionLimits {
			local_bytes: 11,
			..ExecutionLimits::default()
		},
	)
	.unwrap_err();
	assert_eq!(error.message, "local storage limit exceeded");
}

#[test]
fn packed_component_state_rejects_bad_boolean_initializers() {
	let mut bytes = b"HPBC\x01\x00\x00\x00\x01\x00\x01\x00C".to_vec();
	bytes.extend_from_slice(&[0; 32]);
	bytes.extend_from_slice(&[3, 0, 6, 3, 1, 255, 0xd6, 0xff, 1, 0, 0]);
	let program = Program::load(&bytes).unwrap();
	let component = program.component(0).unwrap();
	assert_eq!(component.state_size(), 4);
	let state = component.allocate_state().unwrap();
	assert_eq!(component.read_field(&state, 0), Ok(255));
	assert_eq!(component.read_field(&state, 1), Ok((-42i64) as u64));
	assert_eq!(component.read_field(&state, 2), Ok(1));
	let index = bytes.len() - 3;
	bytes[index] = 2;
	assert!(Program::load(&bytes).is_err());
}

#[test]
fn copies_verified_inline_payload_ranges_without_boxing() {
	let mut bytes = b"HPBC\x01\x00\x01\x00".to_vec();
	let code = [
		1, 3, 0xd6, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 0xff, 3, 0, 0, 19, 1, 0, 2, 0, 0, 0, 0, 0,
		2, 0, 19, 2, 0, 0, 0, 1, 0, 2, 0, 2, 0, 2, 2, 0, 9,
	];
	function(&mut bytes, b"Copy", &[3], &[3, 9, 3], &code);
	bytes.extend_from_slice(&[0, 0]);
	let program = Program::load(&bytes).unwrap();
	assert_eq!(
		execute(&program, 0, &[], ExecutionLimits::default()),
		Ok(Some((-42i64) as u64))
	);
	let mut invalid = bytes.clone();
	// The first local's type byte follows the function name and header.
	invalid[19] = 10;
	assert!(Program::load(&invalid).is_err());
	let copy_offset = bytes.iter().position(|&b| b == 19).unwrap();
	invalid = bytes;
	invalid[copy_offset + 3] = 200;
	assert!(Program::load(&invalid).is_err());
}

#[test]
fn optional_owned_handles_cannot_be_forged_or_unpacked_as_integer_bytes() {
	let build = |code: &[u8], slots: &[u8], returns: &[u8]| {
		let mut bytes = b"HPBC\x01\x00\x01\x00".to_vec();
		function(&mut bytes, b"Handles", returns, slots, code);
		bytes.extend_from_slice(&[0, 0]);
		bytes
	};
	let valid = [
		1, 16, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 1, 8, 42, 0, 0, 0, 0, 0, 0, 0, 9,
	];
	let program = Program::load_owned(build(&valid, &[16], &[8])).unwrap();
	assert_eq!(
		execute(&program, 0, &[], ExecutionLimits::default()),
		Ok(Some(42))
	);

	let mut forged = valid;
	forged[6] = 1;
	assert!(Program::load_owned(build(&forged, &[16], &[8])).is_err());
	let copy = [19, 1, 0, 0, 0, 0, 0, 0, 0, 8, 0, 10];
	assert!(Program::load_owned(build(&copy, &[16, 9], &[0])).is_err());
	let bad_cast = [1, 9, 0, 0, 0, 0, 1, 0, 0, 0, 4, 9, 16, 3, 0, 0, 10];
	assert!(Program::load_owned(build(&bad_cast, &[16], &[0])).is_err());
	let empty_unwrap = [1, 16, 0, 0, 0, 0, 0, 0, 0, 0, 4, 16, 15, 3, 0, 0, 10];
	let program = Program::load_owned(build(&empty_unwrap, &[15], &[0])).unwrap();
	assert_eq!(
		execute(&program, 0, &[], ExecutionLimits::default())
			.unwrap_err()
			.message,
		"checked conversion failed"
	);
}

#[test]
fn string_bytecode_rejects_bad_utf8_forged_handles_and_cross_kind_casts() {
	let build = |code: &[u8], slots: &[u8], returns: &[u8]| {
		let mut bytes = b"HPBC\x01\x00\x01\x00".to_vec();
		function(&mut bytes, b"Text", returns, slots, code);
		bytes.extend_from_slice(&[0, 0]);
		bytes
	};
	let valid = [38, 2, 0, 0xc3, 0xa9, 41, 9];
	let program = Program::load_owned(build(&valid, &[], &[8])).unwrap();
	assert_eq!(
		execute(&program, 0, &[], ExecutionLimits::default()),
		Ok(Some(2))
	);
	let invalid_utf8 = [38, 2, 0, 0xff, 0xa9, 41, 9];
	assert_eq!(
		Program::load_owned(build(&invalid_utf8, &[], &[8])).unwrap_err(),
		"invalid UTF-8 string literal"
	);
	let forged = [1, 17, 0, 0, 0, 0, 1, 0, 0, 0, 39, 10];
	assert!(Program::load_owned(build(&forged, &[], &[0])).is_err());
	let cross_kind = [1, 16, 0, 0, 0, 0, 0, 0, 0, 0, 4, 16, 18, 3, 0, 0, 10];
	assert!(Program::load_owned(build(&cross_kind, &[18], &[0])).is_err());
	let raw = [19, 1, 0, 0, 0, 0, 0, 0, 0, 8, 0, 10];
	assert!(Program::load_owned(build(&raw, &[18, 9], &[0])).is_err());
}
