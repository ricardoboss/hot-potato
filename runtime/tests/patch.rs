use hotpotato_vm::deployment::{BASE_MISMATCH, Deployment, INVOKE, PATCH, UPLOAD};
use sha2::{Digest, Sha256};

const IMAGE: [u8; 33] = [
	b'H', b'P', b'B', b'C', 1, 0, 1, 0, 1, 0, b'F', 8, 0, 0, 0, 0, 11, 0, 0, 0, 1, 8, 42, 0, 0, 0,
	0, 0, 0, 0, 9, 0, 0,
];

fn patch(base: &[u8], result: &[u8], operations: &[u8]) -> Vec<u8> {
	let mut bytes = vec![1];
	bytes.extend_from_slice(&Sha256::digest(base));
	bytes.extend_from_slice(&Sha256::digest(result));
	bytes.extend_from_slice(&(result.len() as u16).to_le_bytes());
	bytes.extend_from_slice(operations);

	bytes
}

fn literal(bytes: &[u8]) -> Vec<u8> {
	let mut operation = vec![1];
	operation.extend_from_slice(&(bytes.len() as u16).to_le_bytes());
	operation.extend_from_slice(bytes);

	operation
}

#[test]
fn patch_is_atomic_and_rejects_wrong_base_or_result() {
	let mut deployment = Deployment::default();
	assert_eq!(
		deployment.handle(UPLOAD, IMAGE.to_vec()).unwrap(),
		Sha256::digest(IMAGE).as_slice()
	);
	let mut changed = IMAGE;
	changed[22] = 9;
	let delta = patch(
		&IMAGE,
		&changed,
		&[0, 0, 0, 22, 0, 1, 1, 0, 9, 0, 23, 0, 10, 0],
	);

	let mut wrong_base = delta.clone();
	wrong_base[1] ^= 1;
	assert_eq!(
		deployment.handle(PATCH, wrong_base).unwrap_err().status(),
		BASE_MISMATCH
	);
	let mut wrong_hash = delta.clone();
	wrong_hash[33] ^= 1;
	assert!(deployment.handle(PATCH, wrong_hash).is_err());
	let mut missing_bytes = delta.clone();
	missing_bytes.pop();
	assert!(deployment.handle(PATCH, missing_bytes).is_err());
	let mut invalid_copy = delta.clone();
	invalid_copy[68] = 255;
	assert!(deployment.handle(PATCH, invalid_copy).is_err());
	let invalid = patch(&IMAGE, b"invalid", &literal(b"invalid"));
	assert!(deployment.handle(PATCH, invalid).is_err());
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");

	assert_eq!(
		deployment.handle(PATCH, delta.clone()).unwrap(),
		Sha256::digest(changed).as_slice()
	);
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"9");
	assert_eq!(
		deployment.handle(PATCH, delta).unwrap_err().status(),
		BASE_MISMATCH
	);
}

#[test]
fn patch_can_grow_and_shrink_image() {
	let mut deployment = Deployment::default();
	assert_eq!(
		deployment.handle(UPLOAD, IMAGE.to_vec()).unwrap(),
		Sha256::digest(IMAGE).as_slice()
	);
	let mut grown = IMAGE.to_vec();
	grown[6] = 2;
	let mut second = IMAGE[8..31].to_vec();
	second[2] = b'G';
	grown.truncate(31);
	grown.extend_from_slice(&second);
	grown.extend_from_slice(&[0, 0]);
	let mut operations = vec![0, 0, 0, 6, 0, 1, 1, 0, 2, 0, 7, 0, 24, 0];
	operations.extend_from_slice(&literal(&second));
	operations.extend_from_slice(&[0, 31, 0, 2, 0]);
	deployment
		.handle(PATCH, patch(&IMAGE, &grown, &operations))
		.unwrap();
	assert_eq!(deployment.handle(INVOKE, b"G".to_vec()).unwrap(), b"42");

	let shrink = [0, 0, 0, 6, 0, 1, 1, 0, 1, 0, 7, 0, 24, 0, 0, 54, 0, 2, 0];
	deployment
		.handle(PATCH, patch(&grown, &IMAGE, &shrink))
		.unwrap();
	assert!(deployment.handle(INVOKE, b"G".to_vec()).is_err());
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");
}
