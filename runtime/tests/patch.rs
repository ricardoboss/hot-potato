mod common;

use common::{answer, application};
use hotpotato_vm::deployment::{BASE_MISMATCH, Deployment, INVOKE, PATCH, UPLOAD};
use sha2::{Digest, Sha256};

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

fn copy(offset: usize, length: usize) -> [u8; 5] {
	let [a, b] = (offset as u16).to_le_bytes();
	let [c, d] = (length as u16).to_le_bytes();
	[0, a, b, c, d]
}

fn difference(base: &[u8], result: &[u8]) -> Vec<u8> {
	let prefix = base.iter().zip(result).take_while(|(a, b)| a == b).count();
	let suffix = base[prefix..]
		.iter()
		.rev()
		.zip(result[prefix..].iter().rev())
		.take_while(|(a, b)| a == b)
		.count();
	let mut operations = Vec::new();
	if prefix > 0 {
		operations.extend_from_slice(&copy(0, prefix));
	}
	if result.len() > prefix + suffix {
		operations.extend_from_slice(&literal(&result[prefix..result.len() - suffix]));
	}
	if suffix > 0 {
		operations.extend_from_slice(&copy(base.len() - suffix, suffix));
	}
	patch(base, result, &operations)
}

#[test]
fn patch_is_atomic_and_rejects_wrong_base_or_result() {
	let image = application(&[("F", &answer(42))]);
	let changed = application(&[("F", &answer(9))]);
	let mut deployment = Deployment::default();
	assert_eq!(
		deployment.handle(UPLOAD, image.clone()).unwrap(),
		Sha256::digest(&image).as_slice()
	);
	let delta = difference(&image, &changed);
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
	let invalid = patch(&image, b"invalid", &literal(b"invalid"));
	assert!(deployment.handle(PATCH, invalid).is_err());
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");
	assert_eq!(
		deployment.handle(PATCH, delta.clone()).unwrap(),
		Sha256::digest(&changed).as_slice()
	);
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"9");
	assert_eq!(
		deployment.handle(PATCH, delta).unwrap_err().status(),
		BASE_MISMATCH
	);
}

#[test]
fn patch_can_grow_and_shrink_image() {
	let image = application(&[("F", &answer(42))]);
	let grown = application(&[("F", &answer(42)), ("G", &answer(42))]);
	let mut deployment = Deployment::default();
	assert_eq!(
		deployment.handle(UPLOAD, image.clone()).unwrap(),
		Sha256::digest(&image).as_slice()
	);
	deployment
		.handle(PATCH, difference(&image, &grown))
		.unwrap();
	assert_eq!(deployment.handle(INVOKE, b"G".to_vec()).unwrap(), b"42");
	deployment
		.handle(PATCH, difference(&grown, &image))
		.unwrap();
	assert!(deployment.handle(INVOKE, b"G".to_vec()).is_err());
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");
}

fn limited(mut image: Vec<u8>, limits: &[(u8, u32)]) -> Vec<u8> {
	image.extend_from_slice(b"LIMT");
	image.push(limits.len() as u8);
	for &(id, value) in limits {
		image.push(id);
		image.extend_from_slice(&value.to_le_bytes());
	}

	image
}

#[test]
fn application_limit_changes_require_restart_and_validate_before_activation() {
	use hotpotato_vm::deployment::{RESTART, RESTART_REQUIRED};

	let original = application(&[("F", &answer(42))]);
	let changed = limited(application(&[("F", &answer(9))]), &[(5, 0), (10, 20)]);
	let mut deployment = Deployment::default();
	deployment.handle(UPLOAD, original.clone()).unwrap();
	assert_eq!(
		deployment
			.handle(UPLOAD, changed.clone())
			.unwrap_err()
			.status(),
		RESTART_REQUIRED
	);
	assert_eq!(
		deployment
			.handle(PATCH, difference(&original, &changed))
			.unwrap_err()
			.status(),
		RESTART_REQUIRED
	);
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");
	for limits in [&[(5, 17)][..], &[(5, 0), (5, 1)], &[(0, 1)], &[(10, 0)]] {
		assert!(
			deployment
				.handle(RESTART, limited(application(&[("F", &answer(9))]), limits))
				.is_err()
		);
	}
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"42");
	deployment.handle(RESTART, changed.clone()).unwrap();
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"9");
	let next = limited(application(&[("F", &answer(3))]), &[(10, 20), (5, 0)]);
	deployment
		.handle(PATCH, difference(&changed, &next))
		.unwrap();
	assert_eq!(deployment.handle(INVOKE, b"F".to_vec()).unwrap(), b"3");
}
