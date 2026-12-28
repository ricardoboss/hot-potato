use hotpotato_vm::{ExecutionLimits, Program, ScalarType, execute_list, execute_words};

fn image(code: &[u8], result: &[u8], layouts: &[&[u8]]) -> Vec<u8> {
	let mut image = Vec::from(b"HPBC".as_slice());
	image.extend_from_slice(&1u16.to_le_bytes());
	image.extend_from_slice(&1u16.to_le_bytes());
	image.extend_from_slice(&1u16.to_le_bytes());
	image.push(b'F');
	match result {
		[scalar] => image.push(*scalar),
		words => {
			image.push(255);
			image.extend_from_slice(&(words.len() as u16).to_le_bytes());
			image.extend_from_slice(words);
		},
	}
	image.extend_from_slice(&0u16.to_le_bytes());
	image.extend_from_slice(&1u16.to_le_bytes());
	image.push(15);
	image.extend_from_slice(&(code.len() as u32).to_le_bytes());
	image.extend_from_slice(code);
	image.extend_from_slice(&0u16.to_le_bytes());
	image.extend_from_slice(b"LIST");
	image.extend_from_slice(&(layouts.len() as u16).to_le_bytes());
	for layout in layouts {
		image.extend_from_slice(&(layout.len() as u16).to_le_bytes());
		image.extend_from_slice(layout);
	}

	image
}

fn constant(code: &mut Vec<u8>, ty: u8, bits: u64) {
	code.extend_from_slice(&[1, ty]);
	code.extend_from_slice(&bits.to_le_bytes());
}

fn append(code: &mut Vec<u8>, first: u64, second: u64) {
	code.extend_from_slice(&[2, 0, 0]);
	constant(code, 6, first);
	constant(code, 7, second);
	code.extend_from_slice(&[23, 0, 0]);
}

#[test]
fn list_operations_execute_packed_values() {
	let mut code = vec![22, 0, 0, 3, 0, 0];
	append(&mut code, 1, 200);
	append(&mut code, 2, 300);
	code.extend_from_slice(&[2, 0, 0]);
	constant(&mut code, 8, 1);
	code.extend_from_slice(&[25, 0, 0, 9]);
	let bytes = image(&code, &[6, 7], &[&[6, 7]]);
	let program = Program::load(&bytes).unwrap();
	assert_eq!(
		execute_words(&program, 0, &[], ExecutionLimits::default()).unwrap(),
		[2, 300]
	);
}

#[test]
fn list_output_is_extracted_and_handles_cannot_escape() {
	let mut code = vec![22, 0, 0, 3, 0, 0];
	append(&mut code, 1, 200);
	append(&mut code, 2, 300);
	code.extend_from_slice(&[2, 0, 0, 9]);
	let bytes = image(&code, &[15], &[&[6, 7]]);
	let program = Program::load(&bytes).unwrap();
	assert!(execute_words(&program, 0, &[], ExecutionLimits::default()).is_err());
	assert_eq!(
		execute_list(
			&program,
			0,
			&[],
			ExecutionLimits::default(),
			&[ScalarType::U8, ScalarType::U16]
		)
		.unwrap(),
		[1, 200, 2, 300]
	);
}

#[test]
fn rejects_forged_and_expired_handles_and_wrong_layouts() {
	let code = [22, 1, 0, 9];
	let bytes = image(&code, &[15], &[&[6, 7]]);
	assert!(Program::load(&bytes).is_err());
	let mut forged = Vec::new();
	constant(&mut forged, 15, 1u64 << 32);
	forged.push(9);
	let bytes = image(&forged, &[15], &[&[6, 7]]);
	assert!(Program::load(&bytes).is_err());

	let expired = [22, 0, 0, 3, 0, 0, 2, 0, 0, 26, 0, 0, 2, 0, 0, 24, 0, 0, 9];
	let bytes = image(&expired, &[8], &[&[6, 7]]);
	let program = Program::load(&bytes).unwrap();
	assert_eq!(
		execute_words(&program, 0, &[], ExecutionLimits::default())
			.unwrap_err()
			.message,
		"invalid object handle"
	);

	let wrong = [22, 0, 0, 24, 1, 0, 9];
	let bytes = image(&wrong, &[8], &[&[6, 7], &[2, 3]]);
	let program = Program::load(&bytes).unwrap();
	assert_eq!(
		execute_words(&program, 0, &[], ExecutionLimits::default())
			.unwrap_err()
			.message,
		"invalid object layout"
	);
}
