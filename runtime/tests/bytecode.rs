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

#[test]
fn deployed_image_replacement_is_atomic() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};

	let mut deployment = Deployment::default();
	assert!(deployment.handle(INVOKE, b"F".to_vec()).is_err());
	assert!(deployment.handle(UPLOAD, IMAGE.to_vec()).is_ok());
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");
	assert!(deployment.handle(UPLOAD, b"invalid".to_vec()).is_err());
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");

	let mut second = IMAGE;
	second[22] = 9;
	assert!(deployment.handle(UPLOAD, second.to_vec()).is_ok());
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"9");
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
	assert_eq!(&remaining[12..], &(32 * 1024u32).to_le_bytes());
}

#[test]
fn rejects_invalid_operand_stacks_before_activation() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};

	fn image(code: &[u8]) -> Vec<u8> {
		let mut image = IMAGE[..20].to_vec();
		image[16..20].copy_from_slice(&(code.len() as u32).to_le_bytes());
		image.extend_from_slice(code);
		image
	}

	let mut deployment = Deployment::default();
	assert!(deployment.handle(UPLOAD, IMAGE.to_vec()).is_ok());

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
