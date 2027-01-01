mod common;
use common::{answer, application};
use hotpotato_vm::{ExecutionLimits, Program, execute};

const IMAGE: [u8; 33] = [
	b'H', b'P', b'B', b'C', 2, 0, 1, 0, 1, 0, b'F', 8, 0, 0, 0, 0, 11, 0, 0, 0, 1, 8, 42, 0, 0, 0,
	0, 0, 0, 0, 9, 0, 0,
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
fn blocking_is_explicit_and_version_one_is_rejected() {
	let plain = &answer(42)[1..];
	let mut blocking = vec![17];
	blocking.extend_from_slice(plain);
	let image = application(&[("Plain", plain), ("Blocking", &blocking)]);
	let program = Program::load(&image).unwrap();
	assert!(!program.function(0).unwrap().may_block());
	assert!(program.function(1).unwrap().may_block());

	let mut old = image.clone();
	old[4] = 1;
	assert!(Program::load(&old).is_err());
}

#[test]
fn debug_layout_metadata_is_optional_and_validated() {
	let mut image = application(&[]);
	let program = Program::load(&image).unwrap();
	assert_eq!(program.component(0).unwrap().layout_identity(), None);
	image.extend_from_slice(b"LAYO");
	image.extend_from_slice(&[42; 32]);
	let program = Program::load(&image).unwrap();
	assert_eq!(
		program.component(0).unwrap().layout_identity(),
		Some(&[42; 32])
	);
	assert!(Program::load(&image[..image.len() - 1]).is_err());
}

#[test]
fn owns_image_without_copying() {
	let bytes = IMAGE.to_vec();
	let pointer = bytes.as_ptr();
	let program = Program::load_owned(bytes).unwrap();
	assert_eq!(program.image().as_ptr(), pointer);
	for _ in 0..100 {
		assert_eq!(
			execute(&program, 0, &[], ExecutionLimits::default()),
			Ok(Some(42))
		);
	}
	let function = program.function(0).unwrap();
	assert_eq!(function.code().as_ptr(), program.image()[20..].as_ptr());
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

	let mut duplicate = IMAGE[..31].to_vec();
	duplicate[6] = 2;
	duplicate.extend_from_slice(&IMAGE[8..31]);
	duplicate.extend_from_slice(&[0, 0]);
	assert!(Program::load(&duplicate).is_err());
}

#[test]
fn indexed_copy_validates_shape_type_and_access() {
	fn image(
		types: &[u8],
		array: u16,
		element: u16,
		index: u16,
		length: u16,
		width: u16,
		access: u8,
	) -> Vec<u8> {
		let mut code = vec![47];
		for value in [array, element, index, length, width] {
			code.extend_from_slice(&value.to_le_bytes());
		}
		code.push(access);
		code.extend_from_slice(&[2, element as u8, 0, 9]);
		let mut image = b"HPBC".to_vec();
		image.extend_from_slice(&[2, 0, 1, 0, 1, 0, b'F', 8, 0, 0]);
		image.extend_from_slice(&(types.len() as u16).to_le_bytes());
		image.extend_from_slice(types);
		image.extend_from_slice(&(code.len() as u32).to_le_bytes());
		image.extend_from_slice(&code);
		image.extend_from_slice(&[0, 0]);

		image
	}

	let valid = image(&[8, 8, 8, 8], 0, 2, 3, 2, 1, 0);
	let program = Program::load(&valid).unwrap();
	assert_eq!(
		execute(&program, 0, &[], ExecutionLimits::default()),
		Ok(Some(0))
	);

	for invalid in [
		image(&[8, 6, 8, 8], 0, 2, 3, 2, 1, 0),
		image(&[8, 8, 8, 6], 0, 2, 3, 2, 1, 0),
		image(&[8, 8, 8, 8], 0, 2, 3, 5, 1, 0),
		image(&[8, 8, 8, 8], 0, 2, 3, 2, 0, 0),
		image(&[8, 8, 8, 8], 0, 2, 3, 2, 1, 3),
		image(&[17, 17, 17, 8], 0, 2, 3, 2, 1, 0),
		image(&[17, 17, 17, 8], 0, 1, 3, 2, 1, 2),
	] {
		assert!(Program::load(&invalid).is_err());
	}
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

#[test]
fn deployed_image_replacement_is_atomic() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};

	let mut deployment = Deployment::default();
	assert!(deployment.handle(INVOKE, b"F".to_vec()).is_err());
	assert!(
		deployment
			.handle(UPLOAD, application(&[("F", &answer(42))]))
			.is_ok()
	);
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");
	assert!(deployment.handle(UPLOAD, b"invalid".to_vec()).is_err());
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");

	assert!(deployment.handle(UPLOAD, IMAGE.to_vec()).is_err());
	assert!(
		deployment
			.handle(UPLOAD, application(&[("F", &answer(9))]))
			.is_ok()
	);
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"9");
}

fn encoded_resource_limits() -> Vec<u8> {
	let limits = hotpotato_vm::application::ApplicationLimits::default();
	let mut encoded = vec![11, 65, 0];
	for (id, value) in [
		(1, limits.event_handlers),
		(2, limits.event_sources),
		(3, limits.event_subscriptions),
		(4, limits.native_jobs),
		(5, limits.timers),
		(6, limits.components),
		(7, limits.component_depth),
		(8, limits.objects),
		(9, limits.object_bytes),
		(10, limits.execution.instructions),
		(11, limits.execution.call_depth),
		(12, limits.execution.stack_values),
		(13, limits.execution.local_bytes),
	] {
		encoded.push(id);
		encoded.extend_from_slice(&(value as u32).to_le_bytes());
	}
	encoded
}

#[test]
fn runtime_exposes_boot_diagnostics() {
	use hotpotato_vm::deployment::{BootDiagnostics, Deployment, PING, ResetCause};

	let boot = BootDiagnostics {
		reason: ResetCause::Brownout,
		main_stack_bytes: 8192,
	};
	assert_eq!(boot.encode(), [7, 1, 0, 9, 8, 4, 0, 0, 32, 0, 0]);
	let response = Deployment::with_boot_diagnostics(boot)
		.handle(PING, Vec::new())
		.unwrap();
	assert!(
		response.ends_with(
			&[
				boot.encode().as_slice(),
				&[
					9, 1, 0, 5, 10, 19, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16,
					17, 18, 19
				],
				&encoded_resource_limits(),
			]
			.concat()
		)
	);
}

#[test]
fn checksummed_frames() {
	use hotpotato_vm::deployment::{FrameHeader, MAX_PAYLOAD, UPLOAD};

	let header = FrameHeader::new(UPLOAD, 42, b"123456789");
	let bytes = header.encode();
	assert_eq!(&bytes[9..13], &0xcbf43926u32.to_le_bytes());
	let decoded = FrameHeader::decode(&bytes).unwrap();
	assert_eq!(decoded.correlation_id, 42);
	assert!(decoded.verify(b"123456789"));
	assert!(!decoded.verify(b"123456788"));
	assert!(!decoded.verify(b"12345678"));
	let mut oversized = bytes;
	oversized[5..9].copy_from_slice(&((MAX_PAYLOAD + 1) as u32).to_le_bytes());
	assert!(FrameHeader::decode(&oversized).is_none());
}

#[test]
fn runtime_advertises_product_and_bytecode_versions() {
	use hotpotato_vm::deployment::{Deployment, PING};

	let response = Deployment::default().handle(PING, Vec::new()).unwrap();

	let version = hotpotato_vm::product_version().as_bytes();
	let len = u16::from_le_bytes(response[1..3].try_into().unwrap()) as usize;
	assert_eq!(response[0], 1);
	assert_eq!(len, version.len());
	assert_eq!(&response[3..3 + len], version);
	let remaining = &response[3 + len..];
	assert_eq!(&remaining[..3], &[2, 2, 0]);
	assert_eq!(
		&remaining[3..5],
		&hotpotato_vm::BYTECODE_VERSION.to_le_bytes()
	);
	assert_eq!(&remaining[5..9], &[3, 1, 0, 1]);
	assert_eq!(&remaining[9..12], &[4, 4, 0]);
	assert_eq!(&remaining[12..16], &(32 * 1024u32).to_le_bytes());
	assert_eq!(remaining[16], 5);
	let length = u16::from_le_bytes(remaining[17..19].try_into().unwrap()) as usize;
	assert_eq!(length, 0, "core has no scalar-only native bindings");

	let extended = &remaining[19 + length..];
	assert_eq!(extended[0], 6);
	let length = u16::from_le_bytes(extended[1..3].try_into().unwrap()) as usize;
	let value_bindings = &extended[3 + length..];
	assert_eq!(value_bindings[0], 12);
	let value_length = u16::from_le_bytes(value_bindings[1..3].try_into().unwrap()) as usize;
	let mut records = &value_bindings[3..3 + value_length];
	for (name, abi) in [
		(
			"Core.Bytes.Create",
			&[255, 3, 0, 6, 6, 16, 2, 0, 8, 6, 0, 0, 0, 0][..],
		),
		(
			"Core.Bytes.Fill",
			&[0, 4, 0, 15, 8, 8, 6, 4, 0, 3, 0, 0, 0][..],
		),
		(
			"Core.Bytes.SetMasked",
			&[0, 4, 0, 15, 8, 6, 6, 4, 0, 3, 0, 0, 0][..],
		),
		("Core.Bytes.StringByteAt", &[6, 2, 0, 17, 8, 6, 0, 2, 0][..]),
	] {
		let record_length = u16::from_le_bytes(records[..2].try_into().unwrap()) as usize;
		let record = &records[2..2 + record_length];
		let name_length = u16::from_le_bytes(record[..2].try_into().unwrap()) as usize;
		assert_eq!(&record[2..2 + name_length], name.as_bytes());
		assert_eq!(&record[2 + name_length..], abi);
		records = &records[2 + record_length..];
	}
	assert!(records.is_empty());
	assert_eq!(
		&value_bindings[3 + value_length..],
		&[
			&[
				9, 1, 0, 5, 10, 19, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17,
				18, 19
			][..],
			&encoded_resource_limits(),
		]
		.concat()
	);
	let record_length = u16::from_le_bytes(extended[3..5].try_into().unwrap()) as usize;
	let name_length = u16::from_le_bytes(extended[5..7].try_into().unwrap()) as usize;
	assert_eq!(&extended[7..7 + name_length], b"Core.Timers.Timer.Create");
	assert_eq!(
		&extended[7 + name_length..5 + record_length],
		&[255, 2, 0, 6, 9, 1, 0, 1, 0, 1]
	);
}

#[test]
fn rejects_invalid_operand_stacks_before_activation() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};

	fn image(code: &[u8]) -> Vec<u8> {
		application(&[("F", code)])
	}

	let mut deployment = Deployment::default();
	assert!(
		deployment
			.handle(UPLOAD, application(&[("F", &answer(42))]))
			.is_ok()
	);

	let malformed = [
		image(&[9]),                               // Missing return operand.
		image(&[1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 9]), // Wrong return type.
		image(&[1, 8, 42, 0, 0, 0, 0, 0, 0, 0]),   // Falls through.
		image(&[
			1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 8, 25, 0, 0, 0, 1, 8, 42, 0, 0, 0, 0, 0, 0, 0, 9,
		]), // Inconsistent branch join.
	];

	for invalid in malformed {
		assert!(Program::load(&invalid).is_err());
		assert!(deployment.handle(UPLOAD, invalid).is_err());
		assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");
	}
}

#[test]
fn component_methods_use_independent_persistent_state_and_validate_ownership() {
	use hotpotato_vm::execute_component;

	let code = [
		11, 0, 0, 1, 8, 1, 0, 0, 0, 0, 0, 0, 0, 5, 0, 8, 12, 0, 0, 11, 0, 0, 9,
	];
	let mut image = IMAGE[..20].to_vec();
	image[16..20].copy_from_slice(&(code.len() as u32).to_le_bytes());
	image.extend_from_slice(&code);
	// One component named C, one u32 field, one method (function 0).
	image.extend_from_slice(&[1, 0, 1, 0, b'C']);
	image.extend_from_slice(&[7; 32]);
	image.extend_from_slice(&[1, 0, 8, 0, 0, 0, 0, 1, 0, 0, 0]);

	let program = Program::load(&image).unwrap();
	assert_eq!(
		program
			.component(0)
			.expect("verified component index")
			.name(),
		"C"
	);
	let mut a = program
		.component(0)
		.expect("verified component index")
		.allocate_state()
		.unwrap();
	let mut b = program
		.component(0)
		.expect("verified component index")
		.allocate_state()
		.unwrap();
	assert_eq!(
		execute_component(&program, 0, 0, &mut a, &[], ExecutionLimits::default()),
		Ok(Some(1))
	);
	assert_eq!(
		execute_component(&program, 0, 0, &mut a, &[], ExecutionLimits::default()),
		Ok(Some(2))
	);
	assert_eq!(
		execute_component(&program, 0, 0, &mut b, &[], ExecutionLimits::default()),
		Ok(Some(1))
	);
	assert_eq!(a, 2u32.to_le_bytes());
	assert_eq!(b, 1u32.to_le_bytes());
	assert!(execute(&program, 0, &[], ExecutionLimits::default()).is_err());
	assert!(execute_component(&program, 1, 0, &mut a, &[], ExecutionLimits::default()).is_err());

	let mut invalid = image.clone();
	invalid[21] = 1; // Field index outside its layout.
	assert!(Program::load(&invalid).is_err());
	let mut invalid = image.clone();
	let field_type = invalid.len() - 9;
	invalid[field_type] = 1; // Boolean field has a different packed width.
	assert!(Program::load(&invalid).is_err());
	let mut invalid = image[..20 + code.len()].to_vec();
	invalid.extend_from_slice(&[0, 0]);
	assert!(Program::load(&invalid).is_err()); // Field opcodes in standalone function.
}

#[test]
fn device_service_commands_are_only_advertised_on_supporting_targets() {
	use hotpotato_vm::deployment::{
		Deployment, PING, RESTART, TIME_CONFIGURE, TIME_OFFSET, TIME_STATUS, WIFI_CONFIGURE,
		WIFI_FORGET, WIFI_STATUS,
	};

	let mut deployment = Deployment::default().with_target_commands(&[
		WIFI_CONFIGURE,
		WIFI_STATUS,
		WIFI_FORGET,
		TIME_CONFIGURE,
		TIME_STATUS,
		TIME_OFFSET,
	]);
	let response = deployment.handle(PING, vec![]).unwrap();
	let mut fields = response.as_slice();
	while !fields.is_empty() {
		let length = u16::from_le_bytes([fields[1], fields[2]]) as usize;
		if fields[0] == 9 {
			assert_eq!(
				&fields[3..3 + length],
				&[
					RESTART,
					WIFI_CONFIGURE,
					WIFI_STATUS,
					WIFI_FORGET,
					TIME_CONFIGURE,
					TIME_STATUS,
					TIME_OFFSET
				]
			);
			return;
		}
		fields = &fields[3 + length..];
	}
	panic!("missing optional command capability");
}
